using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace SlimmerLauncher;

public enum Outcome { None, Won, Lost, Guaranteed, Featured }

public sealed record BannerDefinition(string Code, string Name, int HardPity, int SoftPity, double AveragePity, string FateAsset)
{
    public bool HasFeatured => Code is "301" or "302";
}

/// <summary>One pull with everything that only makes sense in context: its number, pity and 50/50 result.</summary>
public sealed class PullRow(WishItem item, BannerDefinition banner, int number, int pity, bool atLeast, Outcome outcome)
{
    public WishItem Item => item;
    public BannerDefinition Banner => banner;
    public string Name => item.Name;
    public int Rank => item.RankType;
    public IconSlot Icon { get; } = WishIconService.Slot(item.Name, item.ItemType);
    public string Stars { get; } = new('★', item.RankType);
    public IBrush RankBrush => Rarity.Text(item.RankType);
    public string BannerName => banner.Name;
    public int Number => number;
    public int Pity => pity;
    /// <summary>The log starts mid-count, so the real pity may be higher.</summary>
    public bool AtLeast => atLeast;
    public string PityText => item.RankType < 4 ? "" : atLeast ? $"{pity}+" : $"{pity}";
    public string Time => item.Time.Length >= 16 ? item.Time[..16] : item.Time;
    public Outcome Outcome => outcome;
    public string OutcomeText => outcome switch
    {
        Outcome.Won => banner.Code == "302" ? "Won 75/25" : "Won 50/50",
        Outcome.Lost => banner.Code == "302" ? "Lost 75/25" : "Lost 50/50",
        Outcome.Guaranteed => "Guaranteed", Outcome.Featured => "Featured", _ => ""
    };
    public IBrush OutcomeBrush => outcome == Outcome.Lost ? Rarity.Bad : outcome == Outcome.Won ? Rarity.Good : Rarity.Neutral;
    public IBrush PityBrush => item.RankType == 5
        ? pity < banner.SoftPity * 0.6 ? Rarity.Good : pity < banner.SoftPity ? Rarity.Text(5) : Rarity.Bad : Rarity.Text(item.RankType);
    public IBrush PityFill => pity < banner.SoftPity * 0.6 ? Rarity.GoodFill : pity < banner.SoftPity ? Rarity.MidFill : Rarity.BadFill;
    public double ColumnHeight => 16 + 104.0 * Math.Min(pity, banner.HardPity) / banner.HardPity;
    public string ShortDate => DateTime.TryParse(item.Time, System.Globalization.CultureInfo.InvariantCulture, out var d) ? d.ToString("d MMM yy", System.Globalization.CultureInfo.InvariantCulture) : "";
    public string Tip => $"{item.Name}\n{(atLeast ? "At least " : "")}{pity} pulls\n{(OutcomeText.Length > 0 ? OutcomeText + "\n" : "")}{Time}";
}

public static class Rarity
{
    // Bright for fills and dark mode, deep for text in light mode.
    public static readonly IBrush GoodFill = Brush.Parse("#7CE8B8"), MidFill = Brush.Parse("#FFD479"), BadFill = Brush.Parse("#FF8FA3");
    private static readonly IBrush Four = Brush.Parse("#C9A6FF"), Three = Brush.Parse("#9CC3EE"), Soft = Brush.Parse("#C9BEDA");
    private static readonly IBrush DeepFive = Brush.Parse("#96610C"), DeepFour = Brush.Parse("#7443B8"), DeepThree = Brush.Parse("#2F6296"),
        DeepGood = Brush.Parse("#17744A"), DeepBad = Brush.Parse("#B32545"), DeepSoft = Brush.Parse("#6D5B78");
    private static bool Light => Sky.IsLightMode;
    public static IBrush Good => Light ? DeepGood : GoodFill;
    public static IBrush Bad => Light ? DeepBad : BadFill;
    public static IBrush Neutral => Light ? DeepSoft : Soft;
    public static IBrush Text(int rank) => rank == 5 ? Light ? DeepFive : MidFill : rank == 4 ? Light ? DeepFour : Four : Light ? DeepThree : Three;
}

public sealed class BannerStats
{
    public required BannerDefinition Definition { get; init; }
    public required IReadOnlyList<PullRow> Pulls { get; init; } // oldest first
    public int FivePity { get; init; }
    public int FourPity { get; init; }
    public bool PityAtLeast { get; init; }
    public bool? NextGuaranteed { get; init; }

    public string Name => Definition.Name;
    public IReadOnlyList<PullRow> Fives => _fives ??= Pulls.Where(p => p.Rank == 5).ToList();
    public IReadOnlyList<PullRow> Fours => _fours ??= Pulls.Where(p => p.Rank == 4).ToList();
    private IReadOnlyList<PullRow>? _fives, _fours;

    public string PityText => PityAtLeast && FivePity > 0 ? $"{FivePity}+" : $"{FivePity}";
    public string CapText => $"/ {Definition.HardPity}";
    public double Progress => Math.Min(100.0 * FivePity / Definition.HardPity, 100);
    public string NextText => NextGuaranteed switch
    {
        true => "Next 5★ is guaranteed featured",
        false => Definition.Code == "302" ? "Next 5★ is a 75/25" : "Next 5★ is a 50/50",
        null => Definition.HasFeatured ? "No 5★ recorded yet" : "No featured item"
    };
    public string TotalText => $"{Pulls.Count:N0} pulls";
    public int Won => Pulls.Count(p => p.Outcome == Outcome.Won);
    public int Lost => Pulls.Count(p => p.Outcome == Outcome.Lost);
    /// <summary>Leaves out counts that started before the log did; they would make the player look luckier than they were.</summary>
    public double? AverageFive => Average(Fives);
    public double? AverageFour => Average(Fours);
    private static double? Average(IReadOnlyList<PullRow> rows) => rows.Where(r => !r.AtLeast).Select(r => (double?)r.Pity).Average();

    private Bitmap? _fate;
    public Bitmap? FateIcon => _fate ??= LoadFate();
    private Bitmap? LoadFate()
    {
        try { return new Bitmap(AssetLoader.Open(new Uri($"avares://SlimmerLauncher/Assets/{Definition.FateAsset}.png"))); }
        catch { return null; }
    }
}

public sealed record CollectionEntry(string Name, string ItemType, int Rank, int Count, string First, string Latest)
{
    public IconSlot Icon { get; } = WishIconService.Slot(Name, ItemType);
    public string CountText => $"×{Count}";
    public string Tip => $"{Name}\n{Count} {(Count == 1 ? "copy" : "copies")} pulled\nFirst {First[..Math.Min(10, First.Length)]}, latest {Latest[..Math.Min(10, Latest.Length)]}";
}

public static class WishAnalysis
{
    // Average pity: community estimate from 9.45M wishes (1.6052 % and 1.8779 % including pity).
    public static readonly IReadOnlyList<BannerDefinition> Banners =
    [
        new("301", "Character Event", 90, 74, 62.3, "fate_intertwined"),
        new("302", "Weapon Event", 80, 63, 53.3, "fate_intertwined"),
        new("200", "Standard", 90, 74, 62.3, "fate_acquaint"),
        new("500", "Chronicled / Lightrace", 90, 74, 62.3, "fate_intertwined"),
        new("100", "Beginners' Wish", 90, 74, 62.3, "fate_acquaint")
    ];

    // Everything a lost 50/50 can give. Extend this when HoYoverse adds a character to the standard wish.
    private static readonly HashSet<string> StandardFives = new(StringComparer.OrdinalIgnoreCase)
    {
        "Dehya", "Diluc", "Jean", "Keqing", "Mona", "Qiqi", "Tighnari", "Yumemizuki Mizuki",
        "Amos' Bow", "Aquila Favonia", "Lost Prayer to the Sacred Winds", "Primordial Jade Winged-Spear", "Skyward Atlas",
        "Skyward Blade", "Skyward Harp", "Skyward Pride", "Skyward Spine", "Wolf's Gravestone"
    };
    // Standard characters whose first banner did feature them.
    private static readonly Dictionary<string, (string From, string To)> FeaturedOnce = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Keqing"] = ("2021-02-17", "2021-03-03"), ["Tighnari"] = ("2022-08-24", "2022-09-10"),
        ["Dehya"] = ("2023-03-01", "2023-03-22"), ["Yumemizuki Mizuki"] = ("2025-02-12", "2025-03-05")
    };

    public static string BannerCode(string gachaType) => gachaType == "400" ? "301" : gachaType;

    public static IReadOnlyList<string> Accounts(WishDatabase db) =>
        db.Items.GroupBy(i => i.Uid).OrderByDescending(g => g.Max(i => i.Time), StringComparer.Ordinal).Select(g => g.Key).ToList();

    public static IReadOnlyList<BannerStats> Analyze(IEnumerable<WishItem> items)
    {
        var all = items.ToList();
        // Beginners' pulls come first on every account, so having them means nothing older is missing.
        bool complete = all.Any(i => i.GachaType == "100");
        var by = all.ToLookup(i => BannerCode(i.GachaType));
        return Banners.Select(b => Analyze(b, by[b.Code], complete)).ToList();
    }

    private static BannerStats Analyze(BannerDefinition def, IEnumerable<WishItem> items, bool complete)
    {
        var rows = new List<PullRow>();
        int five = 0, four = 0;
        bool fiveKnown = complete, fourKnown = complete;
        bool? guaranteed = def.HasFeatured && complete ? false : null;
        // Pulls of one 10-pull share a timestamp; IDs grow, but compare by length first because they are strings.
        foreach (var i in items.OrderBy(i => i.Time, StringComparer.Ordinal).ThenBy(i => i.Id.Length).ThenBy(i => i.Id, StringComparer.Ordinal))
        {
            five++; four++;
            int pity = i.RankType == 5 ? five : i.RankType == 4 ? four : 0;
            bool atLeast = i.RankType == 5 ? !fiveKnown : i.RankType == 4 && !fourKnown;
            var outcome = Outcome.None;
            if (i.RankType == 5)
            {
                if (def.HasFeatured && IsOffBanner(i, def) is { } lost)
                {
                    outcome = lost ? Outcome.Lost : guaranteed switch { true => Outcome.Guaranteed, false => Outcome.Won, null => Outcome.Featured };
                    guaranteed = lost;
                }
                else if (def.HasFeatured) guaranteed = null;
                five = 0; fiveKnown = true;
            }
            else if (i.RankType == 4) { four = 0; fourKnown = true; }
            rows.Add(new PullRow(i, def, rows.Count + 1, pity, atLeast, outcome));
        }
        return new BannerStats { Definition = def, Pulls = rows, FivePity = five, FourPity = four, PityAtLeast = !fiveKnown, NextGuaranteed = guaranteed };
    }

    /// <summary>Null when it can't be told: standard weapons were sometimes featured in the early years.</summary>
    private static bool? IsOffBanner(WishItem i, BannerDefinition def)
    {
        if (!StandardFives.Contains(i.Name)) return false;
        if (def.Code == "302") return string.CompareOrdinal(i.Time, "2024") < 0 ? null : true;
        return !(FeaturedOnce.TryGetValue(i.Name, out var w) && string.CompareOrdinal(i.Time, w.From) >= 0 && string.CompareOrdinal(i.Time, w.To) < 0);
    }

    public static IReadOnlyList<CollectionEntry> Collection(IEnumerable<WishItem> items) => items
        .GroupBy(i => (i.Name, i.ItemType))
        .Select(g => new CollectionEntry(g.Key.Name, g.Key.ItemType, g.First().RankType, g.Count(), g.Min(i => i.Time)!, g.Max(i => i.Time)!))
        .OrderByDescending(e => e.Rank).ThenBy(e => e.ItemType, StringComparer.Ordinal).ThenByDescending(e => e.Count).ThenBy(e => e.Name, StringComparer.Ordinal).ToList();

    /// <summary>Pulls per month, including months without any, so gaps show as gaps.</summary>
    public static IReadOnlyList<MonthlyPullPoint> Monthly(IEnumerable<WishItem> items)
    {
        var by = items.Where(i => i.Time.Length >= 7).GroupBy(i => i.Time[..7]).ToDictionary(g => g.Key, g => (Pulls: g.Count(), Fives: g.Count(x => x.RankType == 5)));
        if (by.Count == 0) return [];
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        var points = new List<MonthlyPullPoint>();
        var last = DateTime.ParseExact(by.Keys.Max(StringComparer.Ordinal)!, "yyyy-MM", inv);
        for (var m = DateTime.ParseExact(by.Keys.Min(StringComparer.Ordinal)!, "yyyy-MM", inv); m <= last; m = m.AddMonths(1))
        {
            string key = m.ToString("yyyy-MM", inv);
            var v = by.GetValueOrDefault(key);
            points.Add(new(key, v.Pulls, v.Fives));
        }
        return points;
    }
}

/// <summary>Exact odds of reaching a featured 5★, from the published rules and the community's soft pity model.</summary>
public static class WishPlanner
{
    public static double Rate(bool weapon, int pull) => weapon
        ? pull >= 77 ? 1 : pull <= 62 ? 0.007 : 0.007 + (pull - 62) * 0.07
        : pull >= 90 ? 1 : pull <= 73 ? 0.006 : 0.006 + (pull - 73) * 0.06;

    /// <summary>result[n] = chance of having the wanted copies after n pulls.</summary>
    public static double[] Chances(bool weapon, int pity, bool guaranteed, int copies)
    {
        // Character: 55 % including Capturing Radiance. Weapon: 75 % featured, half of that the charted one, then one Fate Point.
        double win = weapon ? 0.375 : 0.55;
        int cap = weapon ? 77 : 90;
        double[] First(int from)
        {
            var p = new double[cap + 1];
            double alive = 1;
            for (int n = 1; n <= cap && alive > 0; n++) { double r = Rate(weapon, Math.Min(from + n, cap)); p[n] = alive * r; alive *= 1 - r; }
            return p;
        }
        var fresh = First(0);
        double[] Copy(double[] start, bool sure)
        {
            if (sure) return start;
            var twice = Convolve(start, fresh);
            for (int i = 0; i < twice.Length; i++) twice[i] = (1 - win) * twice[i] + (i < start.Length ? win * start[i] : 0);
            return twice;
        }
        var total = Copy(First(Math.Clamp(pity, 0, cap - 1)), guaranteed);
        for (int i = 1; i < copies; i++) total = Convolve(total, Copy(fresh, false));
        for (int i = 1; i < total.Length; i++) total[i] += total[i - 1];
        return total;
    }

    private static double[] Convolve(double[] a, double[] b)
    {
        var r = new double[a.Length + b.Length - 1];
        for (int i = 0; i < a.Length; i++)
            if (a[i] > 0) for (int j = 0; j < b.Length; j++) r[i + j] += a[i] * b[j];
        return r;
    }

    /// <summary>The most it can take, from the published hard pity rather than the soft pity model.</summary>
    public static int Worst(bool weapon, int pity, bool guaranteed, int copies)
    {
        int cap = weapon ? 80 : 90;
        return cap - pity + (guaranteed ? 0 : cap) + (copies - 1) * 2 * cap;
    }

    public static int PullsFor(double[] chances, double chance)
    {
        int n = Array.FindIndex(chances, c => c >= chance - 1e-9);
        return n < 0 ? chances.Length - 1 : n;
    }
}
