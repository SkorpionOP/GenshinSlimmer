using System.ComponentModel;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

namespace SlimmerLauncher;

/// <summary>The one shared portrait of a character or weapon. Every row that shows it updates when it arrives.</summary>
public sealed class IconSlot(string name, string itemType)
{
    public string Name => name;
    public string ItemType => itemType;
    public Bitmap? Image { get; private set; }
    internal bool Requested;
    public event Action? Changed;
    internal void Set(Bitmap image) { Image = image; Changed?.Invoke(); }
}

/// <summary>Portraits from the Genshin Impact Wiki, cached on disk so they also work offline.</summary>
public static partial class WishIconService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };
    private static readonly Dictionary<string, IconSlot> Slots = new(StringComparer.OrdinalIgnoreCase); // UI thread only
    private static string CacheDir => Path.Combine(AppData.Dir, "icons");

    static WishIconService() => Http.DefaultRequestHeaders.UserAgent.ParseAdd("SlimmerLauncher/1.2");

    [GeneratedRegex(@"[^a-zA-Z0-9_]")]
    private static partial Regex UnsafeChars();

    public static IconSlot Slot(string name, string itemType)
    {
        string key = $"{itemType}:{name}";
        if (!Slots.TryGetValue(key, out var slot)) Slots[key] = slot = new IconSlot(name, itemType);
        return slot;
    }

    private static string FileFor(IconSlot s) => Path.Combine(CacheDir, UnsafeChars().Replace($"{s.ItemType}_{s.Name.Trim().Replace(' ', '_')}", "_") + ".png");
    private static string TitleFor(IconSlot s) => s.ItemType.Equals("Weapon", StringComparison.OrdinalIgnoreCase) ? $"File:Weapon {s.Name}.png" : $"File:{s.Name} Icon.png";

    /// <summary>Fills the slots from disk, then downloads the missing ones. Failed ones are retried on the next call.</summary>
    public static async Task LoadAsync(IEnumerable<IconSlot> slots)
    {
        var wanted = slots.Distinct().Where(s => s.Image == null && !s.Requested).ToList();
        if (wanted.Count == 0) return;
        foreach (var s in wanted) s.Requested = true;
        try
        {
            var missing = await Task.Run(() => wanted.Where(s => !ShowFromDisk(s)).ToList());
            if (missing.Count == 0 || !AppData.AllowBackgroundWork) return;
            Directory.CreateDirectory(CacheDir);
            foreach (var chunk in missing.Chunk(25))
            {
                var urls = await FindUrlsAsync(chunk);
                await Parallel.ForEachAsync(urls, new ParallelOptions { MaxDegreeOfParallelism = 4 }, async (u, ct) =>
                {
                    try
                    {
                        byte[] bytes = await Http.GetByteArrayAsync(u.Url, ct);
                        if (bytes.Length < 8 || bytes[0] != 0x89 || bytes[1] != 0x50) return; // only PNG
                        string file = FileFor(u.Slot);
                        await File.WriteAllBytesAsync(file + ".tmp", bytes, ct);
                        File.Move(file + ".tmp", file, true);
                        ShowFromDisk(u.Slot);
                    }
                    catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException) { }
                });
            }
        }
        catch (Exception ex) { App.Logger.Info($"Could not load portraits: {ex.Message}"); }
        finally { foreach (var s in wanted) s.Requested = false; }
    }

    private static bool ShowFromDisk(IconSlot s)
    {
        string file = FileFor(s);
        if (!File.Exists(file)) return false;
        try
        {
            using var fs = File.OpenRead(file);
            var bmp = Bitmap.DecodeToWidth(fs, 128);
            Dispatcher.UIThread.Post(() => s.Set(bmp));
            return true;
        }
        catch { return false; }
    }

    private static async Task<List<(IconSlot Slot, string Url)>> FindUrlsAsync(IconSlot[] chunk)
    {
        string titles = string.Join("|", chunk.Select(TitleFor));
        using var doc = JsonDocument.Parse(await Http.GetStringAsync(
            $"https://genshin-impact.fandom.com/api.php?action=query&titles={Uri.EscapeDataString(titles)}&prop=imageinfo&iiprop=url&iiurlwidth=128&format=json"));
        var found = new List<(IconSlot, string)>();
        if (!doc.RootElement.TryGetProperty("query", out var q) || !q.TryGetProperty("pages", out var pages)) return found;
        var byTitle = chunk.ToDictionary(TitleFor, StringComparer.OrdinalIgnoreCase);
        foreach (var page in pages.EnumerateObject())
        {
            if (!page.Value.TryGetProperty("imageinfo", out var info) || info.GetArrayLength() == 0
                || !byTitle.TryGetValue(WishTrackerService.Text(page.Value, "title"), out var slot)) continue;
            string url = WishTrackerService.Text(info[0], "thumburl") is { Length: > 0 } t ? t : WishTrackerService.Text(info[0], "url");
            // Without format=original the CDN answers with WebP.
            if (url.Length > 0) found.Add((slot, url + (url.Contains('?') ? "&" : "?") + "format=original"));
        }
        return found;
    }
}
