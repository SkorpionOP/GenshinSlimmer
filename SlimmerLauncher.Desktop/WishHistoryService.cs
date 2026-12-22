using System.Text;
using System.Text.RegularExpressions;

namespace SlimmerLauncher;

public sealed record WishUrlResult(bool Success, string? Url, string? CacheVersion, DateTime? CacheUpdated, string Message);

/// <summary>
/// Reads Genshin Impact's Chromium web cache (data_2) to extract the latest wish history URL
/// for paimon.moe and similar tools. Works identically on Windows and macOS (Yaagl) with no PowerShell.
/// </summary>
public static partial class WishHistoryService
{
    [GeneratedRegex(@"https://[^\x00-\x20""'<>\\]+?(?:getGachaLog|gacha_info/api/getGachaLog|hk4e_api/event/gacha_info/api/getGachaLog|log\b)[^\x00-\x20""'<>\\]*", RegexOptions.IgnoreCase)]
    private static partial Regex GachaUrlRegex();

    [GeneratedRegex(@"https://(?:public-operation-hk4e-sg|public-operation-hk4e|hk4e-api-os|hk4e-api|gs\.hoyoverse\.com|webstatic-sea\.hoyoverse\.com)[^\x00-\x20""'<>\\]*log[^\x00-\x20""'<>\\]*", RegexOptions.IgnoreCase)]
    private static partial Regex FallbackUrlRegex();

    public static (string? Path, string? Version, DateTime? Updated) FindLatestCacheFile(string gamePath)
    {
        if (string.IsNullOrWhiteSpace(gamePath)) return (null, null, null);
        string root = Path.Combine(gamePath, "GenshinImpact_Data", "webCaches");
        if (!Directory.Exists(root)) return (null, null, null);

        var candidates = new List<(string File, string VerName, Version? Parsed, DateTime Updated)>();
        foreach (var dir in Directory.EnumerateDirectories(root))
        {
            string data2 = Path.Combine(dir, "Cache", "Cache_Data", "data_2");
            if (!File.Exists(data2)) continue;
            string name = Path.GetFileName(dir);
            Version.TryParse(name, out var parsed);
            candidates.Add((data2, name, parsed, File.GetLastWriteTime(data2)));
        }

        if (candidates.Count == 0) return (null, null, null);
        var best = candidates
            .OrderByDescending(c => c.Parsed ?? new Version(0, 0))
            .ThenByDescending(c => c.Updated)
            .First();
        return (best.File, best.VerName, best.Updated);
    }

    public static WishUrlResult ExtractUrl(string gamePath)
    {
        var (cacheFile, version, updated) = FindLatestCacheFile(gamePath);
        if (cacheFile == null)
            return new WishUrlResult(false, null, null, null,
                "No web cache found yet. Open Wish History inside Genshin Impact first, then try again.");

        try
        {
            // Copy/read with permissive sharing so this succeeds even while Genshin Impact is running.
            byte[] bytes;
            using (var fs = new FileStream(cacheFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var ms = new MemoryStream())
            {
                fs.CopyTo(ms);
                bytes = ms.ToArray();
            }

            string text = Encoding.Latin1.GetString(bytes);
            string? url = GachaUrlRegex().Matches(text).LastOrDefault()?.Value
                ?? FallbackUrlRegex().Matches(text).LastOrDefault()?.Value;

            if (string.IsNullOrWhiteSpace(url))
                return new WishUrlResult(false, null, version, updated,
                    $"Found cache {version}, but no wish URL inside it. Open Wish History in-game (flip to page 2 if needed) and click Copy again.");

            // Trim any trailing Chromium cache marker characters.
            url = url.TrimEnd('\0', ' ', '\t', '\r', '\n', ')', ']', '}', ',');
            if (!url.Contains("authkey=", StringComparison.OrdinalIgnoreCase))
                return new WishUrlResult(false, null, version, updated,
                    $"Found cache {version}, but the wish auth link was incomplete or expired. Open Wish History in-game and try again.");

            return new WishUrlResult(true, url, version, updated,
                $"Ready! Extracted from cache {version} (updated {updated:MMM d, HH:mm}).");
        }
        catch (Exception ex)
        {
            return new WishUrlResult(false, null, version, updated, $"Couldn't read web cache: {ex.Message}");
        }
    }
}
