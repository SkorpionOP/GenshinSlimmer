using System.Collections.Concurrent;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

namespace SlimmerLauncher;

/// <summary>
/// Fetches and locally caches 5★ character and weapon portrait icons from the Genshin Impact Wiki API
/// in a single batched request. Cached icons load instantaneously offline on every future launch.
/// </summary>
public static partial class WishIconService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };
    private static readonly ConcurrentDictionary<string, Bitmap?> MemoryCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly string CacheDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SlimmerLauncher", "icons");

    static WishIconService() => Http.DefaultRequestHeaders.UserAgent.ParseAdd("SlimmerLauncher/1.2");

    [GeneratedRegex(@"[^a-zA-Z0-9_]")]
    private static partial Regex SafeFileRegex();

    private static string WikiTitle(string name, string itemType)
    {
        string clean = name.Trim().Replace(' ', '_');
        return string.Equals(itemType, "Weapon", StringComparison.OrdinalIgnoreCase)
            ? $"File:Weapon_{clean}.png"
            : $"File:{clean}_Icon.png";
    }

    private static string LocalPath(string name, string itemType)
    {
        string safe = SafeFileRegex().Replace($"{itemType}_{name.Trim().Replace(' ', '_')}", "_");
        return Path.Combine(CacheDir, safe + ".png");
    }

    /// <summary>Returns a cached Bitmap immediately if available, or null if it needs fetching.</summary>
    public static Bitmap? TryGetCached(string name, string itemType)
    {
        string key = $"{itemType}:{name}";
        if (MemoryCache.TryGetValue(key, out var existing)) return existing;

        string path = LocalPath(name, itemType);
        if (!File.Exists(path)) return null;
        try
        {
            var bmp = new Bitmap(path);
            MemoryCache[key] = bmp;
            return bmp;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Populates missing icons for a list of 5★ pulls in background batches.</summary>
    public static async Task LoadIconsAsync(IReadOnlyList<FiveStarPull> pulls)
    {
        var missing = new List<(FiveStarPull Pull, string Title, string Key, string FilePath)>();
        foreach (var p in pulls)
        {
            if (p.Icon != null) continue;
            var cached = TryGetCached(p.Name, p.ItemType);
            if (cached != null)
            {
                Dispatcher.UIThread.Post(() => p.Icon = cached);
                continue;
            }
            string key = $"{p.ItemType}:{p.Name}";
            if (missing.Any(m => m.Key.Equals(key, StringComparison.OrdinalIgnoreCase))) continue;
            missing.Add((p, WikiTitle(p.Name, p.ItemType), key, LocalPath(p.Name, p.ItemType)));
        }

        if (missing.Count == 0) return;
        Directory.CreateDirectory(CacheDir);

        // Batch up to 25 titles per MediaWiki API request.
        foreach (var chunk in missing.Chunk(25))
        {
            try
            {
                string titles = string.Join("|", chunk.Select(c => c.Title));
                string api = $"https://genshin-impact.fandom.com/api.php?action=query&titles={Uri.EscapeDataString(titles)}&prop=imageinfo&iiprop=url&iiurlwidth=96&format=json";
                using var doc = JsonDocument.Parse(await Http.GetStringAsync(api));
                if (!doc.RootElement.TryGetProperty("query", out var query) ||
                    !query.TryGetProperty("pages", out var pages))
                    continue;

                // Map normalized title -> original request entry
                var lookup = chunk.ToDictionary(c => c.Title.Replace('_', ' '), c => c, StringComparer.OrdinalIgnoreCase);
                foreach (var pageProp in pages.EnumerateObject())
                {
                    var page = pageProp.Value;
                    if (!page.TryGetProperty("title", out var titleEl) ||
                        !page.TryGetProperty("imageinfo", out var infoArr) ||
                        infoArr.GetArrayLength() == 0)
                        continue;

                    string title = titleEl.GetString() ?? "";
                    if (!lookup.TryGetValue(title, out var target)) continue;

                    var info = infoArr[0];
                    // Prefer original PNG bytes (?format=original avoids WebP mismatch in Skia across platforms).
                    string? url = info.TryGetProperty("url", out var urlEl) ? urlEl.GetString() : null;
                    if (string.IsNullOrEmpty(url)) continue;
                    string pngUrl = url.Contains("format=") ? url : $"{url}{(url.Contains('?') ? "&" : "?")}format=original";

                    try
                    {
                        byte[] bytes = await Http.GetByteArrayAsync(pngUrl);
                        if (bytes.Length < 8 || bytes[0] != 0x89 || bytes[1] != 0x50) continue; // verify PNG signature
                        await File.WriteAllBytesAsync(target.FilePath, bytes);
                        var bmp = new Bitmap(target.FilePath);
                        MemoryCache[target.Key] = bmp;

                        // Apply to ALL pulls sharing the same character/weapon name.
                        var matching = pulls.Where(p => p.Name.Equals(target.Pull.Name, StringComparison.OrdinalIgnoreCase) &&
                                                        p.ItemType.Equals(target.Pull.ItemType, StringComparison.OrdinalIgnoreCase)).ToList();
                        Dispatcher.UIThread.Post(() =>
                        {
                            foreach (var m in matching) m.Icon = bmp;
                        });
                    }
                    catch { }
                }
            }
            catch { }
        }
    }
}
