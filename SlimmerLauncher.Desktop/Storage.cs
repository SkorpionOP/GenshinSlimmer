using System.ComponentModel;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Media;
using SlimmerLauncher.Models;
using SlimmerLauncher.Services;

namespace SlimmerLauncher;

/// <summary>One removable category, presented for the storage strip and the "Free up space" list.</summary>
public sealed class SpaceRow(RegionCategoryRow row) : INotifyPropertyChanged
{
    // Luminous elemental accents that pop crisply inside translucent Liquid Glass cards.
    private static readonly Dictionary<string, string> Colours = new()
    {
        ["Mondstadt"] = "#6FDCC0", ["Liyue"] = "#F6C56B", ["Inazuma"] = "#C1A2FA", ["Sumeru"] = "#A3DB6B",
        ["Fontaine"] = "#6CB8FF", ["Natlan"] = "#FF9273", ["NodKrai"] = "#DCE2F8", ["Snezhnaya72"] = "#A7E6F5",
        ["Snezhnaya73"] = "#7CC9EE", ["Misc"] = "#9FAEE0", ["UGC"] = "#F0A8D4", ["Boy"] = "#F2D285", ["Girl"] = "#F7B2C8"
    };

    public RegionCategoryDefinition Definition => row.Definition;
    public IReadOnlyList<string> Files => row.MatchedFiles;
    public string Name { get; } = IdOf(row) switch
    {
        "Snezhnaya72" => "Snezhnaya 7.0 to 7.2",
        "Snezhnaya73" => "Snezhnaya 7.3",
        "Misc" => "Past events and extras",
        "UGC" => "Miliastra Wonderland audio",
        "Boy" => "Aether's cutscenes",
        "Girl" => "Lumine's cutscenes",
        _ => Regex.Replace(row.Name, @"^\w+\.\s*", "")
    };
    public string Detail { get; } = IdOf(row) switch
    {
        "Mondstadt" => "Prologue, Venti, Stormterror",
        "Snezhnaya72" => "Untick if you haven't finished the 7.2 story",
        "Snezhnaya73" => "Finish the 7.3 Archon Quest first",
        "Misc" => "Battle Pass, reunions, seasonal events",
        "UGC" => "Audio cache for player-made levels",
        "Boy" => "Safe to remove when you play Lumine",
        "Girl" => "Safe to remove when you play Aether",
        _ => row.Subtitle
    };
    private static string IdOf(RegionCategoryRow r) => r.Definition.Id;

    private Geometry? _glyph;
    private IBrush? _wash;
    public IBrush Brush { get; } = Avalonia.Media.Brush.Parse(Colours.GetValueOrDefault(row.Definition.Id, "#8C9ACB"));
    public IBrush DetailBrush { get; } = Avalonia.Media.Brush.Parse(row.Definition.IsWarning ? "#FFD479" : "#E6DFF0");
    public long Bytes => row.ActiveBytes;
    // Parsed lazily on the UI thread because StreamGeometry is an AvaloniaObject.
    public Geometry Glyph => _glyph ??= Geometry.Parse(Glyphs.GetValueOrDefault(row.Definition.Id, "M12,2 L22,12 L12,22 L2,12 Z"));
    public IBrush Wash => _wash ??= MakeWash(Color.Parse(Colours.GetValueOrDefault(row.Definition.Id, "#8C9ACB")));

    private static IBrush MakeWash(Color c) => new LinearGradientBrush
    {
        StartPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(0.1, 1, RelativeUnit.Relative),
        GradientStops = { new GradientStop(Color.FromArgb(42, c.R, c.G, c.B), 0), new GradientStop(Color.FromArgb(16, c.R, c.G, c.B), 0.65), new GradientStop(Color.FromArgb(6, c.R, c.G, c.B), 1) }
    };

    // Own drawings of what each nation stands for, on a 24 by 24 grid.
    private static readonly Dictionary<string, string> Glyphs = new()
    {
        ["Mondstadt"] = "M2,9 H14 A3.2,3.2 0 1 0 10.8,5.8 H12.6 A1.4,1.4 0 1 1 14,7.2 H2 Z M2,12 H19 A3,3 0 1 1 16,15 H17.8 A1.2,1.2 0 1 0 19,13.8 H2 Z M2,16.5 H10 A2.8,2.8 0 1 1 7.2,19.3 H9 A1,1 0 1 0 10,18.3 H2 Z",
        ["Liyue"] = "M12,2 L21,7 V17 L12,22 L3,17 V7 Z M12,6 L6.5,9 V15 L12,18 L17.5,15 V9 Z",
        ["Inazuma"] = "M14,1 L4,14 H11 L9,23 L20,9 H13 Z",
        ["Sumeru"] = "M21,3 C10,3 3,8 3,15 C3,17 4,19 5,20 C8,14 12,11 16,9 C12,12 8,16 6.5,21 C15,23 21,16 21,3 Z",
        ["Fontaine"] = "M12,1.5 C15.5,7 19,11 19,15 A7,7 0 0 1 5,15 C5,11 8.5,7 12,1.5 Z",
        ["Natlan"] = "M13,1 C14,6 19,9 19,15 A7,7 0 0 1 5,15 C5,11 8,9 8,6 C10,7 11,9 11,11 C13,8 13.5,5 13,1 Z",
        ["NodKrai"] = "M15,2 A10.2,10.2 0 1 0 22,16 A8.6,8.6 0 0 1 15,2 Z",
        ["Snezhnaya72"] = "M11,1 H13 V9.6 L20,5.5 L21,7.2 L14,11.3 V12.7 L21,16.8 L20,18.5 L13,14.4 V23 H11 V14.4 L4,18.5 L3,16.8 L10,12.7 V11.3 L3,7.2 L4,5.5 L11,9.6 Z",
        ["Snezhnaya73"] = "M12,1 L14.4,9.6 L23,12 L14.4,14.4 L12,23 L9.6,14.4 L1,12 L9.6,9.6 Z",
        ["Misc"] = "M12,2 L15,8.6 L22,9.4 L16.8,14.2 L18.2,21.2 L12,17.7 L5.8,21.2 L7.2,14.2 L2,9.4 L9,8.6 Z",
        ["UGC"] = "M9,3 L21,1 V16 A3.5,3 0 1 1 19,13.4 V6 L11,7.4 V19 A3.5,3 0 1 1 9,16.4 Z"
    };
    public bool CanRemove => row.MatchedFiles.Count > 0;
    public string Status => row.MatchedFiles.Count == 0 ? "Not installed"
        : row.ActiveBytes == 0 ? "Removed"
        : SlimmerEngine.FormatBytes(row.ActiveBytes);
    public IReadOnlyList<Share> Bar { get; set; } = [];

    public bool IsSelected
    {
        get => row.IsSelected && CanRemove;
        set
        {
            if (row.IsSelected == value) return;
            row.IsSelected = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}

/// <summary>Result of one scan. A file that matches several categories counts once, for the first of them.</summary>
public sealed record StorageScan(IReadOnlyList<SpaceRow> Rows, IReadOnlyList<Share> Shares, long ActiveBytes, int RemovedFiles)
{
    public static StorageScan Run(string gamePath, IReadOnlyDictionary<string, bool>? selection)
    {
        var rows = SlimmerEngine.ScanCategories(gamePath, selection).Select(r => new SpaceRow(r)).ToList();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var owned = new List<(SpaceRow Row, long Bytes)>();
        int removed = 0;
        foreach (var row in rows)
        {
            long bytes = 0;
            foreach (var f in row.Files.Where(seen.Add))
            {
                long size = SizeOf(f);
                if (size == 0) removed++;
                bytes += size;
            }
            owned.Add((row, bytes));
        }
        long total = owned.Sum(o => o.Bytes);
        long largest = Math.Max(rows.Max(r => r.Bytes), 1);
        foreach (var r in rows) r.Bar = [new Share((double)r.Bytes / largest, r.Brush)];
        var shares = owned.Where(o => o.Bytes > 0)
            .Select(o => new Share((double)o.Bytes / total, o.Row.Brush, o.Row.Name, o.Bytes)).ToList();
        return new StorageScan(rows, shares, total, removed);
    }

    public static long SizeOf(string f)
    {
        var info = new FileInfo(f);
        return info.Exists ? info.Length : 0;
    }
}
