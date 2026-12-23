using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SlimmerLauncher;

public sealed record GiftCode(string Code, string Rewards, string Found, bool Redeemed)
{
    public string Detail => $"{Rewards}. Found {Found}";
    public double Fade => Redeemed ? 0.5 : 1;
    public string MarkText => Redeemed ? "Mark as unused" : "Mark as used";
    public string RedeemUrl => $"https://genshin.hoyoverse.com/en/gift?code={Uri.EscapeDataString(Code)}";
}

/// <summary>Active redemption codes, as listed by the Genshin Impact Wiki.</summary>
public static partial class CodeService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };
    static CodeService() => Http.DefaultRequestHeaders.UserAgent.ParseAdd("SlimmerLauncher/1.2");

    [GeneratedRegex(@"<!--.*?-->", RegexOptions.Singleline)] private static partial Regex Comments();
    [GeneratedRegex(@"<ref.*?(?:</ref>|/>)", RegexOptions.Singleline)] private static partial Regex References();
    [GeneratedRegex(@"\{\{Code Row\s*\|(.*?)\}\}", RegexOptions.Singleline)] private static partial Regex Rows();
    [GeneratedRegex(@"^[A-Za-z0-9]{4,30}$")] private static partial Regex ValidCode();

    public static async Task<List<GiftCode>> FetchAsync()
    {
        using var doc = JsonDocument.Parse(await Http.GetStringAsync(
            "https://genshin-impact.fandom.com/api.php?action=parse&page=Promotional_Code&prop=wikitext&format=json"));
        return Parse(doc.RootElement.GetProperty("parse").GetProperty("wikitext").GetProperty("*").GetString()!, DateTime.UtcNow);
    }

    internal static List<GiftCode> Parse(string wikitext, DateTime utcNow)
    {
        string text = References().Replace(Comments().Replace(wikitext, ""), "");
        var codes = new List<GiftCode>();
        foreach (Match m in Rows().Matches(text))
        {
            if (m.Groups[1].Value.Contains("notacode=yes")) continue;
            var f = m.Groups[1].Value.Split('|').Select(p => p.Trim()).Where(p => !Regex.IsMatch(p, @"^\w+\s*=")).ToArray();
            if (f.Length < 4 || f[1] == "CN") continue;
            if (f.Length > 4 && DateTime.TryParse(f[4], System.Globalization.CultureInfo.InvariantCulture, out var end) && end < utcNow) continue;
            // Codes joined by ; are alternatives: only one of the group can be used.
            string code = f[0].Split(';')[0].Trim();
            if (ValidCode().IsMatch(code)) codes.Add(new(code, string.Join(", ", f[2].Split(';').Select(r => r.Trim().Replace("*", " ×"))), f[3], false));
        }
        return codes;
    }
}
