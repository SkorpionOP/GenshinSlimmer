using System.Net.Http;
using System.Text.Json;

namespace SlimmerLauncher;

public sealed record WishItem
{
    public string Id { get; init; } = "";
    /// <summary>Account the pull belongs to. Empty on records saved before accounts were tracked.</summary>
    public string Uid { get; set; } = "";
    public string GachaType { get; init; } = "";
    public string Name { get; init; } = "";
    public string ItemType { get; init; } = ""; // Character / Weapon
    public int RankType { get; init; } // 3 / 4 / 5
    public string Time { get; init; } = "";
}

public sealed class WishDatabase
{
    public DateTime? LastSynced { get; set; }
    /// <summary>Set after an import: the next sync reads the whole log instead of stopping at the first known pull.</summary>
    public bool NeedsFullCheck { get; set; }
    public List<WishItem> Items { get; set; } = [];
}

public sealed record WishSyncResult(int Added, string? Uid = null, string? Error = null, bool Expired = false);

/// <summary>
/// Reads the wish log from HoYoverse and keeps it locally. HoYoverse only serves the last year; saved pulls stay forever.
/// A sync is all or nothing: pages arrive newest first, so saving half of them would leave a hole that later syncs skip.
/// </summary>
public static class WishTrackerService
{
    // 301 also returns "Character Event Wish-2" (400). Lightrace Wish shares its counter with Chronicled Wish (500).
    private static readonly (string Code, string Name)[] Logs =
        [("301", "Character Event"), ("302", "Weapon Event"), ("200", "Standard"), ("500", "Chronicled"), ("100", "Beginners")];
    private static readonly string[] TrustedHosts = [".hoyoverse.com", ".mihoyo.com"];

    internal static HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };
    internal static TimeSpan PageDelay = TimeSpan.FromMilliseconds(300), RetryDelay = TimeSpan.FromSeconds(2);

    public const string FileName = "wishes.json";

    public static WishDatabase Load(out string? problem) => AppData.Load<WishDatabase>(FileName, out problem);
    public static void Save(WishDatabase db) => AppData.Save(FileName, db);

    /// <summary>Tries each link, newest first, until one hasn't expired.</summary>
    public static async Task<WishSyncResult> SyncAsync(IReadOnlyList<string> urls, WishDatabase db, IProgress<string>? progress, CancellationToken ct)
    {
        var result = new WishSyncResult(0, Error: "No wish link found.");
        foreach (string url in urls)
        {
            result = await SyncAsync(url, db, progress, ct);
            if (!result.Expired) return result;
        }
        return result;
    }

    public static async Task<WishSyncResult> SyncAsync(string authUrl, WishDatabase db, IProgress<string>? progress, CancellationToken ct)
    {
        if (!Uri.TryCreate(authUrl, UriKind.Absolute, out var uri) || uri.Scheme != "https"
            || !TrustedHosts.Any(h => uri.Host.EndsWith(h, StringComparison.OrdinalIgnoreCase)))
            return new(0, Error: "That isn't a HoYoverse wish history link.");
        var query = ParseQuery(uri.Query);
        if (!query.ContainsKey("authkey"))
            return new(0, Error: "The link has no authkey. Open Wish History in the game and try again.");

        bool china = query.GetValueOrDefault("game_biz") == "hk4e_cn";
        string api = uri.AbsolutePath.EndsWith("/getGachaLog", StringComparison.OrdinalIgnoreCase)
            ? $"https://{uri.Host}{uri.AbsolutePath}"
            : china ? "https://public-operation-hk4e.mihoyo.com/gacha_info/api/getGachaLog"
            : "https://public-operation-hk4e-sg.hoyoverse.com/gacha_info/api/getGachaLog";
        foreach (string k in new[] { "win_mode", "no_joypad_close", "use_cookie_token" }) query.Remove(k);
        query["lang"] = "en"; // names must not depend on the game's language: icons and the 50/50 check use them
        query["size"] = "20";

        var saved = new Dictionary<string, WishItem>(StringComparer.Ordinal);
        foreach (var i in db.Items) saved[i.Id] = i;
        var added = new Dictionary<string, WishItem>(StringComparer.Ordinal);
        string? uid = null;
        bool ownsUnlabelled = false;

        foreach (var (code, name) in Logs)
        {
            query["gacha_type"] = query["init_type"] = code;
            string endId = "0";
            for (int page = 1; ; page++)
            {
                progress?.Report($"Reading {name}, page {page}" + (added.Count > 0 ? $" ({added.Count:N0} new)" : ""));
                query["page"] = page.ToString();
                query["end_id"] = endId;
                using var doc = await GetPageAsync($"{api}?{string.Join("&", query.Select(kv => $"{Uri.EscapeDataString(kv.Key)}={Uri.EscapeDataString(kv.Value)}"))}", ct);
                var root = doc.RootElement;
                int code2 = root.GetProperty("retcode").GetInt32();
                if (code2 is -100 or -101)
                    return new(0, Error: "The wish link has expired. Open Wish History in the game, then sync again.", Expired: true);
                if (code2 != 0)
                    return new(0, Error: $"HoYoverse refused the request: {Text(root, "message")} ({code2}). Nothing was changed.");
                // An unexpected shape must fail loudly: treating it as "end of log" would report a complete sync.
                var list = root.GetProperty("data").GetProperty("list").EnumerateArray().ToList();

                bool reachedKnown = false;
                foreach (var e in list)
                {
                    string id = Text(e, "id");
                    if (id.Length == 0) throw new InvalidDataException("HoYoverse sent a pull without an ID.");
                    uid ??= Text(e, "uid") is { Length: > 0 } u ? u : null;
                    if (saved.TryGetValue(id, out var old))
                    {
                        reachedKnown = true;
                        ownsUnlabelled |= old.Uid.Length == 0;
                        if (db.NeedsFullCheck) continue;
                        break;
                    }
                    added[id] = new WishItem
                    {
                        Id = id, Uid = Text(e, "uid"), GachaType = Text(e, "gacha_type") is { Length: > 0 } g ? g : code,
                        Name = Text(e, "name"), ItemType = NormalType(Text(e, "item_type")),
                        RankType = int.Parse(Text(e, "rank_type")), Time = Text(e, "time")
                    };
                }
                if ((reachedKnown && !db.NeedsFullCheck) || list.Count < 20) break;
                string next = Text(list[^1], "id");
                if (next == endId) break;
                endId = next;
                await Task.Delay(PageDelay, ct);
            }
            await Task.Delay(PageDelay, ct);
        }

        // Records saved by older versions carry no account. An overlap with this log proves whose they are.
        var next2 = new WishDatabase { LastSynced = DateTime.Now, Items = [.. db.Items, .. added.Values] };
        if (uid != null && ownsUnlabelled)
            next2.Items = next2.Items.Select(i => i.Uid.Length == 0 ? i with { Uid = uid } : i).ToList();
        Save(next2); // only a history that reached the disk counts as synced
        (db.Items, db.LastSynced, db.NeedsFullCheck) = (next2.Items, next2.LastSynced, false);
        return new(added.Count, uid);
    }

    private static async Task<JsonDocument> GetPageAsync(string url, CancellationToken ct)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                using var resp = await Http.GetAsync(url, ct);
                resp.EnsureSuccessStatusCode();
                var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
                if (doc.RootElement.GetProperty("retcode").GetInt32() != -110 || attempt >= 5) return doc; // -110: visiting too often
                doc.Dispose();
            }
            catch (Exception ex) when (attempt < 4 && !ct.IsCancellationRequested && ex is HttpRequestException or TaskCanceledException or JsonException)
            {
                App.Logger.Info($"Wish log page failed, trying again: {ex.Message}");
            }
            await Task.Delay(RetryDelay * attempt, ct);
        }
    }

    internal static string Text(JsonElement e, string name) => !e.TryGetProperty(name, out var v) ? ""
        : v.ValueKind == JsonValueKind.String ? v.GetString()! : v.ValueKind == JsonValueKind.Number ? v.GetRawText() : "";

    internal static string NormalType(string t) => t is "角色" ? "Character" : t is "武器" ? "Weapon" : t;

    private static Dictionary<string, string> ParseQuery(string query)
    {
        var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var part in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
            if (part.IndexOf('=') is > 0 and var at) dict[Uri.UnescapeDataString(part[..at])] = Uri.UnescapeDataString(part[(at + 1)..]);
        return dict;
    }
}
