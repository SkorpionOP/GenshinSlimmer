using System.ComponentModel;
using System.Text.RegularExpressions;
using Avalonia.Media;
using SlimmerLauncher.Models;
using SlimmerLauncher.Services;

namespace SlimmerLauncher;

/// <summary>One removable category, presented for the storage strip and the "Free up space" list.</summary>
public sealed class SpaceRow(RegionCategoryRow row) : INotifyPropertyChanged
{
    // Each nation in the colour of its element.
    private static readonly Dictionary<string, string> Colours = new()
    {
        ["Mondstadt"] = "#6FDCC0", ["Liyue"] = "#EFB65C", ["Inazuma"] = "#B796F5", ["Sumeru"] = "#9BCF62",
        ["Fontaine"] = "#5FA8F2", ["Natlan"] = "#F2805F", ["NodKrai"] = "#D5DAF0", ["Snezhnaya72"] = "#A7E6F5",
        ["Snezhnaya73"] = "#74BFE3", ["Misc"] = "#8C9ACB", ["UGC"] = "#E19CC6", ["Boy"] = "#E3C77C", ["Girl"] = "#EFA6BC"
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

    public IBrush Brush { get; } = Avalonia.Media.Brush.Parse(Colours.GetValueOrDefault(row.Definition.Id, "#8C9ACB"));
    public IBrush DetailBrush { get; } = Avalonia.Media.Brush.Parse(row.Definition.IsWarning ? "#F3D78E" : "#D3C5D9");
    public long Bytes => row.ActiveBytes;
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
