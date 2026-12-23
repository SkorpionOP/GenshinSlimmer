using System.Text;
using System.Text.Json;

namespace SlimmerLauncher;

/// <summary>Moves history in and out: UIGF (the JSON format wish trackers share) and CSV for spreadsheets.</summary>
public static class WishExchange
{
    public static string ToUigf(WishDatabase db) => JsonSerializer.Serialize(new
    {
        info = new { export_timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds(), export_app = "SlimmerLauncher", export_app_version = Program.Version, version = "v4.0" },
        hk4e = db.Items.GroupBy(i => i.Uid).Select(g => new
        {
            uid = g.Key, timezone = TimeZoneOf(g.Key), lang = "en-us",
            list = g.OrderBy(i => i.Time, StringComparer.Ordinal).ThenBy(i => i.Id, StringComparer.Ordinal).Select(i => new
            {
                uigf_gacha_type = WishAnalysis.BannerCode(i.GachaType), gacha_type = i.GachaType, item_id = "", count = "1",
                time = i.Time, name = i.Name, item_type = i.ItemType, rank_type = i.RankType.ToString(), id = i.Id
            })
        })
    }, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });

    public static string ToCsv(IEnumerable<BannerStats> stats)
    {
        static string Q(string s) => s.IndexOfAny([',', '"', '\n']) >= 0 ? $"\"{s.Replace("\"", "\"\"")}\"" : s;
        var sb = new StringBuilder("Time,Banner,Pull,Name,Type,Rarity,Pity,Result\r\n");
        foreach (var p in stats.SelectMany(s => s.Pulls).OrderBy(p => p.Item.Time, StringComparer.Ordinal))
            sb.Append($"{p.Item.Time},{Q(p.BannerName)},{p.Number},{Q(p.Name)},{p.Item.ItemType},{p.Rank},{p.PityText},{p.OutcomeText}\r\n");
        return sb.ToString();
    }

    /// <summary>Reads UIGF v2 to v4. Returns every valid pull; throws if the file isn't UIGF.</summary>
    public static List<WishItem> FromUigf(string json)
    {
        JsonDocument doc;
        try { doc = JsonDocument.Parse(json); }
        catch (JsonException) { throw new InvalidDataException("This file isn't valid JSON."); }
        using var owned = doc;
        var root = doc.RootElement;
        var items = new List<WishItem>();
        if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("hk4e", out var accounts) && accounts.ValueKind == JsonValueKind.Array)
            foreach (var a in accounts.EnumerateArray()) Read(a, WishTrackerService.Text(a, "uid"));
        else if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("list", out _))
            Read(root, root.TryGetProperty("info", out var info) ? WishTrackerService.Text(info, "uid") : "");
        else throw new InvalidDataException("This isn't a UIGF wish history file.");
        return items;

        void Read(JsonElement owner, string uid)
        {
            foreach (var e in owner.GetProperty("list").EnumerateArray())
            {
                string T(string n) => WishTrackerService.Text(e, n);
                // Without an ID, time, name and rarity a pull can't be de-duplicated or counted.
                if (T("id").Length == 0 || T("name").Length == 0 || !int.TryParse(T("rank_type"), out int rank) || rank is < 3 or > 5
                    || !DateTime.TryParse(T("time"), System.Globalization.CultureInfo.InvariantCulture, out var time)) continue;
                items.Add(new WishItem
                {
                    Id = T("id"), Uid = uid, GachaType = T("gacha_type") is { Length: > 0 } g ? g : T("uigf_gacha_type"), Name = T("name"),
                    ItemType = WishTrackerService.NormalType(T("item_type")), RankType = rank, Time = time.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture)
                });
            }
        }
    }

    public static int Merge(WishDatabase db, IEnumerable<WishItem> incoming)
    {
        var known = db.Items.Select(i => i.Id).ToHashSet(StringComparer.Ordinal);
        var fresh = new List<WishItem>();
        string? owner = null;
        var unlabelled = db.Items.Where(i => i.Uid.Length == 0).Select(i => i.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var i in incoming)
        {
            if (unlabelled.Contains(i.Id) && i.Uid.Length > 0) owner = i.Uid;
            if (known.Add(i.Id)) fresh.Add(i);
        }
        var merged = db.Items.Select(i => owner != null && i.Uid.Length == 0 ? i with { Uid = owner } : i).Concat(fresh).ToList();
        var next = new WishDatabase { Items = merged, LastSynced = db.LastSynced, NeedsFullCheck = db.NeedsFullCheck || fresh.Count > 0 };
        WishTrackerService.Save(next);
        (db.Items, db.NeedsFullCheck) = (next.Items, next.NeedsFullCheck);
        return fresh.Count;
    }

    private static int TimeZoneOf(string uid) => Servers.FromUid(uid)?.Offset ?? 8;
}

public sealed record GameServer(string Name, int Offset)
{
    public override string ToString() => Name;
}

public static class Servers
{
    public static readonly IReadOnlyList<GameServer> All = [new("Asia", 8), new("Europe", 1), new("America", -5), new("TW, HK, MO", 8)];

    /// <summary>The digit in front of the last eight tells the server.</summary>
    public static GameServer? FromUid(string uid) => uid.Length < 9 ? null : uid[^9] switch { '8' => All[0], '7' => All[1], '6' => All[2], '9' => All[3], _ => null };

    public static (TimeSpan Day, TimeSpan Week, TimeSpan Month) UntilReset(GameServer s, DateTime utcNow)
    {
        var now = utcNow.AddHours(s.Offset - 4); // days start at 04:00 server time
        var day = now.Date.AddDays(1);
        int toMonday = ((int)DayOfWeek.Monday - (int)now.DayOfWeek + 7) % 7;
        var week = now.Date.AddDays(toMonday == 0 ? 7 : toMonday);
        var month = new DateTime(now.Year, now.Month, 1).AddMonths(1);
        return (day - now, week - now, month - now);
    }
}
