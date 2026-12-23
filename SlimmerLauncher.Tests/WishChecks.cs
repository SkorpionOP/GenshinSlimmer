using System.Net;
using System.Text.Json;
using SlimmerLauncher;

/// <summary>Offline checks of the wish history: a fake HoYoverse server, damaged files, imports and the maths.</summary>
static class WishChecks
{
    private sealed class FakeServer : HttpMessageHandler
    {
        public Dictionary<string, List<WishItem>> Logs = [];
        public string Uid = "800000001";
        public Func<int, Dictionary<string, string>, string?>? Intercept;
        public int Requests;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
        {
            Requests++;
            var q = r.RequestUri!.Query.TrimStart('?').Split('&').Select(p => p.Split('=')).ToDictionary(p => p[0], p => Uri.UnescapeDataString(p[1]));
            string body = Intercept?.Invoke(Requests, q) ?? Page(q);
            if (body == "500") return Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError));
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) });
        }

        private string Page(Dictionary<string, string> q)
        {
            var log = Logs.GetValueOrDefault(q["gacha_type"]) ?? [];
            var list = log.OrderByDescending(i => long.Parse(i.Id)).Where(i => q["end_id"] == "0" || long.Parse(i.Id) < long.Parse(q["end_id"])).Take(20);
            return JsonSerializer.Serialize(new { retcode = 0, message = "OK", data = new { list = list.Select(i => new {
                uid = Uid, gacha_type = i.GachaType, id = i.Id, name = i.Name, item_type = i.ItemType, rank_type = i.RankType.ToString(), time = i.Time }) } });
        }
    }

    private static WishItem Pull(long id, int rank = 3, string name = "Slingshot", string type = "301", string? time = null, string uid = "") => new()
    { Id = id.ToString(), Uid = uid, RankType = rank, Name = name, GachaType = type, ItemType = name is "Slingshot" or "Skyward Atlas" ? "Weapon" : "Character", Time = time ?? new DateTime(2026, 1, 1).AddMinutes(id % 100000).ToString("yyyy-MM-dd HH:mm:ss") };

    private const string Url = "https://public-operation-hk4e-sg.hoyoverse.com/gacha_info/api/getGachaLog?authkey=abc&lang=zh-cn&win_mode=x";

    public static async Task RunAsync(Action<bool, string> check)
    {
        string dir = Path.Combine(Path.GetTempPath(), "slimmer-wish-" + Guid.NewGuid().ToString("N")[..8]);
        string old = AppData.Dir;
        AppData.Dir = dir;
        AppData.AllowBackgroundWork = false;
        (WishTrackerService.PageDelay, WishTrackerService.RetryDelay) = (TimeSpan.Zero, TimeSpan.Zero);
        try { await Sync(check); Storage(check, dir); Analysis(check); Exchange(check); Planner(check); Misc(check); }
        finally { AppData.Dir = old; if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }

    private static async Task Sync(Action<bool, string> check)
    {
        var server = new FakeServer { Logs = { ["301"] = Enumerable.Range(1, 65).Select(n => Pull(1000 + n)).ToList(), ["302"] = [Pull(5000, type: "302")] } };
        WishTrackerService.Http = new HttpClient(server);
        Task<WishSyncResult> Go(WishDatabase d, string url = Url, CancellationToken ct = default) => WishTrackerService.SyncAsync(url, d, null, ct);

        var db = new WishDatabase();
        string? lang = null;
        server.Intercept = (_, q) => { lang = q["lang"]; return null; };
        var r = await Go(db);
        check(r is { Added: 66, Error: null, Uid: "800000001" } && db.Items.Count == 66 && lang == "en", "first sync reads every page, in English");
        r = await Go(db);
        check(r.Added == 0 && db.Items.Count == 66, "syncing again adds nothing twice");
        server.Logs["301"].AddRange(Enumerable.Range(66, 25).Select(n => Pull(1000 + n)));
        r = await Go(db);
        check(r.Added == 25 && db.Items.Select(i => i.Id).Distinct().Count() == 91, "only the new pulls are added");

        server.Logs["301"].AddRange(Enumerable.Range(91, 45).Select(n => Pull(1000 + n)));
        int start = server.Requests;
        server.Intercept = (n, _) => n >= start + 2 ? "500" : null;
        bool threw = false;
        try { await Go(db); } catch (HttpRequestException) { threw = true; }
        check(threw && db.Items.Count == 91 && WishTrackerService.Load(out _).Items.Count == 91, "a connection lost halfway saves nothing");
        server.Intercept = null;
        check((await Go(db)).Added == 45 && db.Items.Count == 136, "the next sync leaves no gap");

        start = server.Requests;
        server.Intercept = (n, _) => n == start + 1 ? "{\"retcode\":-110,\"message\":\"visit too frequently\"}" : n == start + 2 ? "500" : null;
        check((await Go(db)).Error == null, "rate limits and hiccups are retried");
        server.Intercept = (_, _) => "{\"retcode\":0,\"message\":\"OK\",\"data\":null}";
        threw = false;
        try { await Go(db); } catch (Exception ex) when (ex is not OperationCanceledException) { threw = true; }
        check(threw, "an unexpected answer is not taken for a finished sync");
        server.Intercept = (_, q) => q["authkey"] == "old" ? "{\"retcode\":-101,\"message\":\"authkey timeout\"}" : null;
        r = await WishTrackerService.SyncAsync([Url.Replace("abc", "old"), Url], db, null, default);
        check(r.Error == null && (await Go(db, Url.Replace("abc", "old"))).Expired, "an expired link falls through to the next one");
        server.Intercept = null;
        check((await Go(db, "https://evil.example/getGachaLog?authkey=abc")).Error != null && (await Go(db, "https://evilhoyoverse.com/getGachaLog?authkey=abc")).Error != null, "links to other sites are refused");
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        threw = false;
        try { await Go(db, ct: cts.Token); } catch (OperationCanceledException) { threw = true; }
        check(threw && db.Items.Count == 136, "cancelling changes nothing");

        // Records from older versions have no account.
        var legacy = new WishDatabase { Items = Enumerable.Range(1, 30).Select(n => Pull(1000 + n)).ToList() };
        await Go(legacy);
        check(legacy.Items.Count == 136 && legacy.Items.All(i => i.Uid == "800000001"), "older records are matched to their account");
        server.Uid = "700000002";
        server.Logs = new() { ["301"] = [Pull(900001), Pull(900002)] };
        r = await Go(legacy);
        check(r.Added == 2 && WishAnalysis.Accounts(legacy).Count == 2, "a second account is kept apart");
    }

    private static void Storage(Action<bool, string> check, string dir)
    {
        string file = Path.Combine(dir, WishTrackerService.FileName);
        WishTrackerService.Save(new WishDatabase { Items = [Pull(1)] });
        WishTrackerService.Save(new WishDatabase { Items = [Pull(1), Pull(2)] });
        File.WriteAllText(file, "{ \"Items\": [ {\"Id\": \"1");
        var db = WishTrackerService.Load(out var problem);
        check(db.Items.Count == 1 && problem != null && Directory.GetFiles(dir, "*.damaged-*").Length == 1, "a damaged file falls back to the backup and is set aside");
        WishTrackerService.Save(db);
        check(WishTrackerService.Load(out problem).Items.Count == 1 && problem == null && File.ReadAllText(file + ".bak").Contains("\"Id\": \"1\""), "saving after that keeps the good backup");
    }

    private static BannerStats Stats(IEnumerable<WishItem> items, string code = "301") => WishAnalysis.Analyze(items).First(b => b.Definition.Code == code);

    private static void Analysis(Action<bool, string> check)
    {
        var items = Enumerable.Range(1, 40).Select(n => Pull(n)).ToList();
        items[9] = Pull(10, 5, "Varka");
        items[14] = Pull(15, 4, "Diona", "400");
        items[19] = Pull(20, 5, "Dehya", "400");
        items[29] = Pull(30, 5, "Odette");
        items[34] = Pull(35, 5, "Vesna");
        var s = Stats(items);
        check(s.Fives.Select(f => f.Pity).SequenceEqual([10, 10, 10, 5]) && s.FivePity == 5 && s.FourPity == 25 && s.Pulls.Count == 40, "pity is shared by both character banners");
        check(s.Fives.Select(f => f.Outcome).SequenceEqual([Outcome.Featured, Outcome.Lost, Outcome.Guaranteed, Outcome.Won]) && s.NextGuaranteed == false, "50/50 results follow from the order");
        check(s.Fives[0].AtLeast && !s.Fives[1].AtLeast && Math.Abs(s.AverageFive!.Value - 25 / 3.0) < 1e-9, "the first, possibly cut off count stays out of the average");
        check(!Stats(items.Append(Pull(0, type: "100"))).Fives[0].AtLeast, "a log that reaches the beginners' banner is complete");
        check(Stats([Pull(1, 5, "Dehya", time: "2023-03-02 10:00:00")]).Fives[0].Outcome == Outcome.Featured, "Dehya's own banner isn't a lost 50/50");
        var same = new[] { Pull(1000000000000000010, 3, time: "2026-01-01 00:00:00"), Pull(1000000000000000009, 5, "Varka", time: "2026-01-01 00:00:00") };
        check(Stats(same).FivePity == 1, "pulls of one 10-pull are ordered by ID");
        check(WishAnalysis.Monthly([Pull(1, time: "2025-12-01 00:00:00"), Pull(2, time: "2026-02-01 00:00:00")]).Select(m => m.Pulls).SequenceEqual([1, 0, 1]), "months without pulls show as zero");
        check(WishAnalysis.Collection(items).First(e => e.Name == "Slingshot").Count == 35, "collection counts copies");
    }

    private static void Exchange(Action<bool, string> check)
    {
        var db = new WishDatabase { Items = [Pull(1, uid: "800000001"), Pull(2, 5, "Varka", uid: "800000001"), Pull(3, uid: "700000002")] };
        var back = WishExchange.FromUigf(WishExchange.ToUigf(db));
        check(back.OrderBy(i => i.Id).SequenceEqual(db.Items), "UIGF export and import give the same history");
        var target = new WishDatabase { Items = [Pull(2, 5, "Varka")] };
        check(WishExchange.Merge(target, back) == 2 && target.Items.Count == 3 && target.NeedsFullCheck && target.Items[0].Uid == "800000001", "importing adds only what is missing");
        var v3 = WishExchange.FromUigf("{\"info\":{\"uid\":\"800000001\",\"uigf_version\":\"v3.0\"},\"list\":[{\"id\":\"7\",\"name\":\"Varka\",\"rank_type\":\"5\",\"gacha_type\":\"301\",\"item_type\":\"Character\",\"time\":\"2025-01-01 00:00:00\"},{\"id\":\"\",\"name\":\"x\",\"rank_type\":\"3\"}]}");
        check(v3.Count == 1 && v3[0].Uid == "800000001", "UIGF v3 works and unusable rows are skipped");
        int refused = 0;
        foreach (var bad in new[] { "nope", "[]", "{\"a\":1}" }) try { WishExchange.FromUigf(bad); } catch (InvalidDataException) { refused++; }
        check(refused == 3, "other files are refused");
        check(WishExchange.ToCsv(WishAnalysis.Analyze(db.Items)).Split("\r\n").Length == 5, "CSV has one line per pull");
    }

    private static void Planner(Action<bool, string> check)
    {
        static double Mean(double[] cdf) => cdf.Sum(c => 1 - c);
        double five = Mean(WishPlanner.Chances(false, 0, true, 1)), weapon = Mean(WishPlanner.Chances(true, 0, true, 1));
        check(Math.Abs(five - 1 / 0.016052) < 0.05 && Math.Abs(weapon - 1 / 0.018779) < 0.1, $"soft pity model matches the measured averages ({five:F2}, {weapon:F2})");
        var c = WishPlanner.Chances(false, 0, false, 1);
        check(WishPlanner.Worst(false, 0, false, 1) == 180 && WishPlanner.Worst(true, 0, false, 1) == 160 && Math.Abs(Mean(c) - 1.45 * five) < 0.01, "character: 180 at worst, 55% on the first try");
        check(WishPlanner.Worst(false, 80, true, 1) == 10 && WishPlanner.Chances(false, 80, true, 1)[10] > 1 - 1e-9 && WishPlanner.Worst(false, 0, false, 7) == 1260, "pity and copies are counted");
        // Independent check by simulation.
        var rng = new Random(7);
        int hits = 0, runs = 200_000;
        for (int i = 0; i < runs; i++)
        {
            int pity = 20; bool sure = false;
            for (int n = 0; n < 100; n++)
            {
                pity++;
                if (rng.NextDouble() >= WishPlanner.Rate(false, pity)) continue;
                if (sure || rng.NextDouble() < 0.55) { hits++; break; }
                (pity, sure) = (0, true);
            }
        }
        check(Math.Abs((double)hits / runs - WishPlanner.Chances(false, 20, false, 1)[100]) < 0.005, "planner agrees with 200,000 simulated players");
    }

    private static void Misc(Action<bool, string> check)
    {
        string L(string key, long t) => $"https://gs.hoyoverse.com/genshin/event/e20190909gacha-v3/index.html?authkey={key}&timestamp={t}&lang=en#/log\0\0";
        check(WishHistoryService.FindLinks("junk\0" + L("new", 200) + L("old", 100)).Select(u => u.Contains("=new")).SequenceEqual([true, false]), "the newest link wins, wherever it sits in the cache");

        var (day, week, month) = Servers.UntilReset(Servers.All[0], new DateTime(2026, 12, 23, 19, 0, 0)); // Thursday 03:00 in Asia
        check(day == TimeSpan.FromHours(1) && week == TimeSpan.FromHours(97) && month.Days == 8, "resets happen at 04:00 server time");
        check(Servers.FromUid("1812345678")?.Name == "Asia" && Servers.FromUid("612345678")?.Name == "America" && Servers.FromUid("") == null, "server read from the UID");
        var s = new CompanionState { Resin = 100, ResinAt = new DateTime(2026, 1, 1) };
        check(SlimmerLauncher.Views.TodayView.ResinNow(s, new DateTime(2026, 1, 1, 1, 0, 0)) == 107 && SlimmerLauncher.Views.TodayView.ResinNow(s, new DateTime(2026, 1, 5)) == 200, "resin refills one per 8 minutes up to 200");

        var codes = CodeService.Parse("""
            {{Code Row/Header}}<!-- {{Code Row|TEMPLATE1|G|x|2026-01-01|unknown}} -->
            {{Code Row<!--
                -->|TsaritsasCallToArms|G<!--
                -->|Primogem*40;Hero's Wit*3<!--
                -->|2026-12-16|unknown<!--
                -->|ref=<ref>X: [https://x.com/a|b]</ref><!--
            -->}}
            {{Code Row|GS73A;GS73B|G|Mora*1|2026-12-09|unknown}}
            {{Code Row|YuanShen|CN|Primogem*50|2020-11-10|indef}}
            {{Code Row|EXPIRED1|G|Mora*1|2026-01-01|2026-02-01}}
            """, new DateTime(2026, 12, 23));
        check(codes.Select(x => x.Code).SequenceEqual(["TsaritsasCallToArms", "GS73A"]) && codes[0].Rewards == "Primogem ×40, Hero's Wit ×3", "active codes are read from the wiki page");
    }
}
