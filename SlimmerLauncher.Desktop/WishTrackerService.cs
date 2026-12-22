using System.ComponentModel;
using System.Net.Http;
using System.Text.Json;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace SlimmerLauncher;

public sealed record WishItem
{
    public string Id { get; init; } = "";
    public string GachaType { get; init; } = "";
    public string Name { get; init; } = "";
    public string ItemType { get; init; } = ""; // Character / Weapon
    public int RankType { get; init; } // 3 / 4 / 5
    public string Time { get; init; } = "";
}

public sealed class FiveStarPull(string name, int pity, string time, string bannerName, string itemType, int softPity) : INotifyPropertyChanged
{
    private static readonly IBrush EarlyBg = Brush.Parse("#384EE6A8");
    private static readonly IBrush EarlyBorder = Brush.Parse("#777CE8B8");
    private static readonly IBrush EarlyFg = Brush.Parse("#9AF2CB");
    private static readonly IBrush MidBg = Brush.Parse("#38FFD479");
    private static readonly IBrush MidBorder = Brush.Parse("#77FFD479");
    private static readonly IBrush MidFg = Brush.Parse("#FFE19E");
    private static readonly IBrush LateBg = Brush.Parse("#40FF5A7A");
    private static readonly IBrush LateBorder = Brush.Parse("#77FF8FA6");
    private static readonly IBrush LateFg = Brush.Parse("#FFB0C2");

    private Bitmap? _icon = WishIconService.TryGetCached(name, itemType);

    public string Name { get; } = name;
    public int Pity { get; } = pity;
    public string Time { get; } = time;
    public string BannerName { get; } = bannerName;
    public string ItemType { get; } = itemType;
    public int SoftPity { get; } = softPity;

    public Bitmap? Icon
    {
        get => _icon;
        set
        {
            if (ReferenceEquals(_icon, value)) return;
            _icon = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Icon)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasIcon)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(NeedsPlaceholder)));
        }
    }

    public bool HasIcon => _icon != null;
    public bool NeedsPlaceholder => _icon == null;

    public IBrush PillBackground => Pity <= 35 ? EarlyBg : Pity < SoftPity ? MidBg : LateBg;
    public IBrush PillBorder => Pity <= 35 ? EarlyBorder : Pity < SoftPity ? MidBorder : LateBorder;
    public IBrush PityForeground => Pity <= 35 ? EarlyFg : Pity < SoftPity ? MidFg : LateFg;
    public string Tooltip => $"{Name} • Pity {Pity} • {Time}";

    public event PropertyChangedEventHandler? PropertyChanged;
}

public sealed record BannerDefinition(string Code, string Name, int HardPity, int SoftPity, bool IsIntertwined);

public sealed class BannerStats
{
    private static readonly IBrush IntertwinedTint = Brush.Parse("#38FF7596");
    private static readonly IBrush IntertwinedBorder = Brush.Parse("#66FFB0C4");
    private static readonly IBrush AcquaintTint = Brush.Parse("#386CB8FF");
    private static readonly IBrush AcquaintBorder = Brush.Parse("#66A8D6FF");
    private static readonly IBrush PityHigh = Brush.Parse("#FF7590");
    private static readonly IBrush PityMid = Brush.Parse("#FFB870");
    private static readonly IBrush PityLow = Brush.Parse("#FFD479");

    private static Bitmap? _intertwinedIcon;
    private static Bitmap? _acquaintIcon;
    private static bool _iconsLoaded;

    private static void EnsureIcons()
    {
        if (_iconsLoaded) return;
        _iconsLoaded = true;
        try { _intertwinedIcon = new Bitmap(AssetLoader.Open(new Uri("avares://SlimmerLauncher/Assets/fate_intertwined.png"))); } catch { }
        try { _acquaintIcon = new Bitmap(AssetLoader.Open(new Uri("avares://SlimmerLauncher/Assets/fate_acquaint.png"))); } catch { }
    }

    public required BannerDefinition Definition { get; init; }
    public int TotalPulls { get; init; }
    public long Primogems => TotalPulls * 160L;
    public int FiveStarPity { get; init; }
    public int FourStarPity { get; init; }
    public int FiveStarCount { get; init; }
    public int FourStarCount { get; init; }
    public int FourStarCharacters { get; init; }
    public int FourStarWeapons { get; init; }
    public double FiveStarPercent => TotalPulls > 0 ? 100.0 * FiveStarCount / TotalPulls : 0;
    public double FourStarPercent => TotalPulls > 0 ? 100.0 * FourStarCount / TotalPulls : 0;
    public double FiveStarAvgPity { get; init; }
    public double FourStarAvgPity { get; init; }
    public IReadOnlyList<FiveStarPull> FiveStars { get; init; } = [];

    public string Name => Definition.Name;
    public int HardPity => Definition.HardPity;
    public string TotalText => $"{TotalPulls:N0}";
    public string PrimoText => $"{Primogems:N0}";
    public string FivePityText => $"{FiveStarPity}";
    public string FivePityCap => $"Guaranteed at {Definition.HardPity}";
    public string FourPityText => $"{FourStarPity}";
    public double FiveProgress => Definition.HardPity > 0 ? Math.Clamp(100.0 * FiveStarPity / Definition.HardPity, 0, 100) : 0;
    public double FourProgress => Math.Clamp(100.0 * FourStarPity / 10.0, 0, 100);
    public string FiveRateText => $"{FiveStarPercent:F2}%";
    public string FourRateText => $"{FourStarPercent:F2}%";
    public string FiveAvgText => FiveStarCount > 0 ? $"{FiveStarAvgPity:F1}" : "—";
    public string FourAvgText => FourStarCount > 0 ? $"{FourStarAvgPity:F1}" : "—";
    public IBrush FivePityBrush => FiveStarPity >= Definition.SoftPity ? PityHigh : FiveStarPity >= Definition.SoftPity - 12 ? PityMid : PityLow;
    public IBrush FateTint => Definition.IsIntertwined ? IntertwinedTint : AcquaintTint;
    public IBrush FateBorder => Definition.IsIntertwined ? IntertwinedBorder : AcquaintBorder;
    public Bitmap? FateIcon
    {
        get
        {
            EnsureIcons();
            return Definition.IsIntertwined ? _intertwinedIcon : _acquaintIcon;
        }
    }
}

public sealed class WishDatabase
{
    public DateTime? LastSynced { get; set; }
    public List<WishItem> Items { get; set; } = [];
}

/// <summary>
/// Cross-platform wish history fetcher &amp; local pity tracker (no external site required).
/// Persists pulls locally so history survives HoYoverse's 6-month retention &amp; 24h authkey expiry.
/// </summary>
public static class WishTrackerService
{
    public static readonly IReadOnlyList<BannerDefinition> Banners =
    [
        new("301", "Character Event", 90, 74, true),
        new("302", "Weapon Event", 80, 63, true),
        new("200", "Standard", 90, 74, false),
        new("500", "Chronicled Wish", 90, 74, true),
        new("100", "Beginners' Wish", 90, 74, false)
    ];

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };

    public static string StoragePath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SlimmerLauncher", "wishes.json");

    public static WishDatabase Load()
    {
        try
        {
            if (!File.Exists(StoragePath)) return new WishDatabase();
            return JsonSerializer.Deserialize<WishDatabase>(File.ReadAllText(StoragePath)) ?? new WishDatabase();
        }
        catch
        {
            return new WishDatabase();
        }
    }

    public static void Save(WishDatabase db)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(StoragePath)!);
            File.WriteAllText(StoragePath, JsonSerializer.Serialize(db, JsonOpts));
        }
        catch { }
    }

    public static IReadOnlyList<MonthlyPullPoint> ComputeMonthlySeries(WishDatabase db)
    {
        return db.Items
            .Where(i => i.Time.Length >= 7)
            .GroupBy(i => i.Time[..7])
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => new MonthlyPullPoint(g.Key, g.Count(), g.Count(x => x.RankType == 5)))
            .ToList();
    }

    public static IReadOnlyList<BannerStats> ComputeAllStats(WishDatabase db)
    {
        // Map banner 400 (Character Event 2) into 301 just like paimon.moe does.
        var byBanner = db.Items
            .GroupBy(i => i.GachaType == "400" ? "301" : i.GachaType)
            .ToDictionary(g => g.Key, g => g.OrderBy(x => x.Time).ThenBy(x => x.Id, StringComparer.Ordinal).ToList());

        return Banners.Select(def => ComputeBanner(def, byBanner.GetValueOrDefault(def.Code) ?? [])).ToList();
    }

    private static BannerStats ComputeBanner(BannerDefinition def, List<WishItem> orderedAsc)
    {
        int fivePity = 0, fourPity = 0;
        int fiveCount = 0, fourCount = 0, fourChars = 0, fourWeapons = 0;
        var fivePulls = new List<FiveStarPull>();
        var fivePities = new List<int>();
        var fourPities = new List<int>();

        foreach (var item in orderedAsc)
        {
            fivePity++;
            fourPity++;

            if (item.RankType == 5)
            {
                fiveCount++;
                fivePities.Add(fivePity);
                fivePulls.Add(new FiveStarPull(item.Name, fivePity, item.Time, def.Name, item.ItemType, def.SoftPity));
                fivePity = 0;
            }
            else if (item.RankType == 4)
            {
                fourCount++;
                fourPities.Add(fourPity);
                if (string.Equals(item.ItemType, "Character", StringComparison.OrdinalIgnoreCase)) fourChars++;
                else fourWeapons++;
                fourPity = 0;
            }
        }

        // Most recent 5★ first looks nicest in the history chip wall.
        fivePulls.Reverse();

        return new BannerStats
        {
            Definition = def,
            TotalPulls = orderedAsc.Count,
            FiveStarPity = fivePity,
            FourStarPity = fourPity,
            FiveStarCount = fiveCount,
            FourStarCount = fourCount,
            FourStarCharacters = fourChars,
            FourStarWeapons = fourWeapons,
            FiveStarAvgPity = fivePities.Count > 0 ? fivePities.Average() : 0,
            FourStarAvgPity = fourPities.Count > 0 ? fourPities.Average() : 0,
            FiveStars = fivePulls
        };
    }

    public static async Task<(WishDatabase Db, int Added, string? Error)> SyncAsync(
        string authUrl, WishDatabase existing, IProgress<string>? progress, CancellationToken ct)
    {
        if (!Uri.TryCreate(authUrl, UriKind.Absolute, out var uri))
            return (existing, 0, "The wish URL wasn't valid.");

        // Keep original host & query params (authkey, game_biz, lang, region, etc.), only replace pagination keys.
        var query = ParseQuery(uri.Query);
        if (!query.ContainsKey("authkey"))
            return (existing, 0, "The wish URL is missing an authkey. Open Wish History in-game and try again.");

        var knownIds = existing.Items.Select(i => i.Id).ToHashSet(StringComparer.Ordinal);
        var added = new List<WishItem>();

        foreach (var banner in Banners)
        {
            string endId = "0";
            for (int page = 1; page <= 200; page++)
            {
                ct.ThrowIfCancellationRequested();
                progress?.Report($"Syncing {banner.Name} (page {page})...");

                var q = new Dictionary<string, string>(query, StringComparer.OrdinalIgnoreCase)
                {
                    ["gacha_type"] = banner.Code,
                    ["init_type"] = banner.Code,
                    ["page"] = page.ToString(),
                    ["size"] = "20",
                    ["end_id"] = endId
                };

                string apiBase;
                if (uri.AbsolutePath.Contains("gacha_info/api/getGachaLog", StringComparison.OrdinalIgnoreCase))
                    apiBase = $"{uri.Scheme}://{uri.Host}{uri.AbsolutePath}";
                else if (query.TryGetValue("game_biz", out var biz) && biz.Equals("hk4e_cn", StringComparison.OrdinalIgnoreCase))
                    apiBase = "https://public-operation-hk4e.mihoyo.com/gacha_info/api/getGachaLog";
                else
                    apiBase = "https://public-operation-hk4e-sg.hoyoverse.com/gacha_info/api/getGachaLog";

                // Remove webview-only keys that aren't needed by the API endpoint.
                q.Remove("win_mode");
                q.Remove("no_joypad_close");
                q.Remove("use_cookie_token");

                string requestUrl = $"{apiBase}?{string.Join("&", q.Select(kv => $"{Uri.EscapeDataString(kv.Key)}={Uri.EscapeDataString(kv.Value)}"))}";

                using var resp = await Http.GetAsync(requestUrl, ct);
                resp.EnsureSuccessStatusCode();
                using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));

                int retcode = doc.RootElement.GetProperty("retcode").GetInt32();
                if (retcode == -101)
                    return (existing, 0, "Your wish link expired. Open Wish History inside Genshin Impact and click Sync again.");
                if (retcode != 0)
                {
                    string msg = doc.RootElement.TryGetProperty("message", out var m) ? m.GetString() ?? "" : $"retcode {retcode}";
                    return (existing, 0, $"HoYoverse API returned an error: {msg}");
                }

                if (!doc.RootElement.TryGetProperty("data", out var dataEl) ||
                    !dataEl.TryGetProperty("list", out var listEl) ||
                    listEl.ValueKind != JsonValueKind.Array)
                    break;

                var list = listEl.EnumerateArray().ToList();
                if (list.Count == 0) break;

                bool hitKnown = false;
                foreach (var entry in list)
                {
                    string id = entry.GetProperty("id").GetString() ?? "";
                    if (string.IsNullOrEmpty(id)) continue;
                    if (knownIds.Contains(id)) { hitKnown = true; break; }

                    int rank = int.TryParse(entry.GetProperty("rank_type").GetString(), out var r) ? r : 3;
                    string gachaType = entry.TryGetProperty("gacha_type", out var gt) ? gt.GetString() ?? banner.Code : banner.Code;
                    added.Add(new WishItem
                    {
                        Id = id,
                        GachaType = gachaType,
                        Name = entry.GetProperty("name").GetString() ?? "Unknown",
                        ItemType = entry.GetProperty("item_type").GetString() ?? "",
                        RankType = rank,
                        Time = entry.GetProperty("time").GetString() ?? ""
                    });
                    knownIds.Add(id);
                }

                if (hitKnown || list.Count < 20) break;
                endId = list[^1].GetProperty("id").GetString() ?? "0";
                await Task.Delay(260, ct); // polite delay to avoid rate limits
            }
        }

        if (added.Count > 0 || existing.LastSynced == null)
        {
            existing.Items.AddRange(added);
            existing.LastSynced = DateTime.Now;
            Save(existing);
        }
        return (existing, added.Count, null);
    }

    private static Dictionary<string, string> ParseQuery(string query)
    {
        var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var part in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            int idx = part.IndexOf('=');
            if (idx <= 0) continue;
            dict[Uri.UnescapeDataString(part[..idx])] = Uri.UnescapeDataString(part[(idx + 1)..]);
        }
        return dict;
    }
}
