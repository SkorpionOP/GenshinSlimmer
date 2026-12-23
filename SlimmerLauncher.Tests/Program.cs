using Avalonia.Interactivity;
using Avalonia.VisualTree;
using SlimmerLauncher.Views;
// Self-contained checks for the shared engine on a throw-away fake install.
//   dotnet run                       offline checks
//   dotnet run -- --wishes           only the wish history checks
//   dotnet run -- --wish-shots <dir> <data>  renders the Wishes and Today pages from a COPY of an app data folder
//   dotnet run -- --live             also runs a real (tiny) update against HoYoverse's CDN
//   dotnet run -- --shots <dir>      also renders every page to PNG (writes SlimmerLauncher's settings file!)
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using SlimmerLauncher;
using SlimmerLauncher.Models;
using SlimmerLauncher.Services;

int failures = 0;
void Check(bool ok, string what)
{
    Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}");
    if (!ok) failures++;
}

// Wish checks need no game install, so they can run by themselves.
int wishShots = Array.IndexOf(args, "--wish-shots");
await WishChecks.RunAsync(Check);
int liveWishes = Array.IndexOf(args, "--live-wishes");
if (liveWishes >= 0) await LiveWishes(args[liveWishes + 1], args[liveWishes + 2]);
if (args.Contains("--wishes") || liveWishes >= 0 || wishShots >= 0)
{
    if (wishShots >= 0) WishScreenshots(args[wishShots + 1], args[wishShots + 2]);
    return failures == 0 ? 0 : 1;
}

const string RealMd5 = "0123456789abcdef0123456789abcdef";
string tmp = Path.Combine(Path.GetTempPath(), "slimmer-test-" + Guid.NewGuid().ToString("N")[..8]);
string game = Path.Combine(tmp, "Genshin Impact game"); // the space is deliberate
string data = Path.Combine(game, "GenshinImpact_Data");
string persist = Path.Combine(data, "Persistent");
string video = Path.Combine(data, "StreamingAssets", "VideoAssets", "StandaloneWindows64");
string support = Path.Combine(tmp, "Application Support");
string yaagl = Path.Combine(support, "Yaagl OS");
string reg = Path.Combine(yaagl, "wineprefix", "user.reg");

void Put(string path, string text)
{
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    File.WriteAllText(path, text);
}
string Entry(string remote, int size = 5) => $"{{\"remoteName\": \"{remote}\", \"md5\": \"{RealMd5}\", \"hash\": \"0011223344556677\", \"fileSize\": {size}}}";

void CreateInstall(string version)
{
    if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
    Put(Path.Combine(game, "GenshinImpact.exe"), "exe");
    Put(Path.Combine(game, "config.ini"), $"[General]\r\nchannel=1\r\ngame_version={version}\r\n");
    Put(Path.Combine(video, "Cs_102_Mengde.usm"), "movie");
    Put(Path.Combine(video, "Cs_AQ7033_Boy.usm"), "movie");
    Put(Path.Combine(video, "._Cs_102_Mengde.usm"), "");
    string[] files = ["StandaloneWindows64/Cs_102_Mengde.usm", "StandaloneWindows64/Cs_AQ7033_Boy.usm", "blocks/00/1.blk"];
    string manifest = string.Join("\n", files.Select(f => Entry(f))) + "\n";
    Put(Path.Combine(data, "StreamingAssets", "res_versions_streaming"), manifest);
    Put(Path.Combine(persist, "res_versions_persist"), manifest);
    Put(Path.Combine(persist, "res_revision"), "100");
    Put(Path.Combine(persist, "VideoAssets", "stuck.tmp"), "partial");
    Put(Path.Combine(persist, "ScriptVersion"), version);
    Put(Path.Combine(game, "pkg_version"), Entry("GenshinImpact_Data/StreamingAssets/VideoAssets/StandaloneWindows64/Cs_102_Mengde.usm") + "\n");

    Put(Path.Combine(yaagl, ".storage", "game_install_dir.neustorage"), game);
    Put(Path.Combine(yaagl, "sidecar", "hpatchz", "hpatchz"), "");
    Put(Path.Combine(yaagl, "wineprefix", "drive_c", "users", "me", "AppData", "LocalLow", "miHoYo", "Genshin Impact", "info.txt"), "x");
    File.WriteAllText(reg,
        "WINE REGISTRY Version 2\n\n[Software\\\\miHoYo\\\\Genshin Impact] 1700000000\n#time=1\n\"A\"=\"[x]\"\n\"ResourceRevision_h3026549052\"=dword:00000064\n\n" +
        "[Software\\\\Other] 1\n\"ResourceRevision_h3026549052\"=dword:00000064\n\"n\"=\"\u00e9\"\n", Encoding.Latin1);
}

// On Windows the engine also writes the real game's ResourceRevision registry value: put it back afterwards.
const string RegKey = @"HKEY_CURRENT_USER\Software\miHoYo\Genshin Impact", RegValue = "ResourceRevision_h3026549052";
object? savedRevision = OperatingSystem.IsWindows() ? Microsoft.Win32.Registry.GetValue(RegKey, RegValue, null) : null;

try
{
    YaaglService.SupportRoot = support;
    CreateInstall("7.2.0");
    string movie = Path.Combine(video, "Cs_102_Mengde.usm");

    Check(GamePaths.Native(@"A\B/C", '/') == "A/B/C" && GamePaths.Native("A/B", '\\') == @"A\B", "path separators convert both ways");

    // --- Yaagl integration ---
    Check(YaaglService.FindGamePath() == game, "game folder found through Yaagl");
    Check(YaaglService.DataDirFor(game + "/") == yaagl, "Yaagl data folder matched to the game");
    Check(YaaglService.FindInfoTxt(game) != null && YaaglService.FindHPatchZ(game) != null, "info.txt and hpatchz located");
    Check(!YaaglService.HasPendingPatch(game), "no pending patch by default");
    Put(Path.Combine(yaagl, ".storage", "patched.neustorage"), "1");
    Check(YaaglService.HasPendingPatch(game), "pending Yaagl patch detected");
    File.Delete(Path.Combine(yaagl, ".storage", "patched.neustorage"));

    Check(YaaglService.SetResourceRevision(game, 255), "wine registry updated");
    string r = File.ReadAllText(reg, Encoding.Latin1);
    Check(r.Split("dword:000000ff").Length == 2 && r.Split("dword:00000064").Length == 2 && r.Contains("\"n\"=\"\u00e9\""), "only the game's own registry value changed");

    // --- Stub + re-download protection ---
    var status = GameLocatorService.InspectInstall(game);
    Check(status is { IsValid: true, GameVersion: "7.2.0", LocalResRevision: "100" }, "install inspected");
    var rows = SlimmerEngine.ScanCategories(game);
    var mondstadt = rows.First(x => x.Definition.Id == "Mondstadt");
    Check(mondstadt.MatchedFiles.SequenceEqual([movie]), "scan finds the cutscene and ignores ._ metadata");
    Check(rows.First(x => x.Definition.Id == "Boy").FileCount == 0, "gender preset leaves 7.3 quest cutscenes alone");

    File.SetAttributes(movie, FileAttributes.ReadOnly);
    var (n, _) = SlimmerEngine.StubFiles(mondstadt.MatchedFiles);
    Check(n == 1 && new FileInfo(movie).Length == 0, "read-only cutscene stubbed to 0 KB");

    Check(SlimmerEngine.SyncManifests(game) == 1, "stub registered in the game manifest");
    string[] lines = File.ReadAllLines(Path.Combine(persist, "res_versions_persist"));
    Check(lines[0].Contains(GameLocatorService.EmptyMd5) && lines[0].Contains("\"fileSize\": 0"), "manifest expects a 0 KB file, so the game won't re-download it");
    Check(lines[1].Contains(RealMd5) && lines[2].Contains(RealMd5), "other manifest entries untouched");
    Check(!Directory.Exists(Path.Combine(persist, "VideoAssets")), "stuck download queue cleared");
    Check(SlimmerEngine.SyncManifests(game) == 1 && new FileInfo(movie).Length == 0, "sync is repeatable");
    Check(SlimmerEngine.SyncPkgVersion(game) == 1 && File.ReadAllText(Path.Combine(game, "pkg_version")).Contains(GameLocatorService.EmptyMd5), "pkg_version synced");

    DispatchRevisionService.ApplyResourceRevision(game, "R200");
    Check(File.ReadAllText(Path.Combine(persist, "res_revision")) == "200" && File.ReadAllText(Path.Combine(persist, "res_revision_eternal")) == "200", "revision applied");

    Check(SlimmerEngine.RestoreManifestEntries(game, ["Cs_102_Mengde.usm"]) == 1 && File.ReadAllLines(Path.Combine(persist, "res_versions_persist"))[0].Contains(RealMd5), "restore brings the original manifest entry back");
    Check(SlimmerEngine.RestorePkgVersion(game, ["Cs_102_Mengde.usm"]) == 1, "restore brings the original pkg_version entry back");

    Check(!Directory.EnumerateFileSystemEntries(tmp, "*", SearchOption.AllDirectories).Any(p => Path.GetRelativePath(tmp, p).Contains('\\') && Path.DirectorySeparatorChar == '/'), "no file names containing backslashes");

    if (args.Contains("--live")) await LiveUpdate();
    if (args.Contains("--patch")) await LivePatch();
    int shots = Array.IndexOf(args, "--shots");
    if (shots >= 0) Screenshots(args[shots + 1], Array.IndexOf(args, "--inspect") is >= 0 and var at ? args[at + 1] : null);
}
finally
{
    if (OperatingSystem.IsWindows() && savedRevision != null)
        Microsoft.Win32.Registry.SetValue(RegKey, RegValue, savedRevision, Microsoft.Win32.RegistryValueKind.DWord);
    try { Directory.Delete(tmp, true); } catch { }
}

Console.WriteLine(failures == 0 ? "\nAll checks passed." : $"\n{failures} check(s) FAILED.");
return failures == 0 ? 0 : 1;

// Plans a real update on the fake install, then downloads and applies only its smallest files.
async Task LiveUpdate()
{
    var sw = Stopwatch.StartNew();
    var (main, _) = await SophonUpdaterService.FetchGameBranchesAsync();
    string from = main.DiffTags.First();
    CreateInstall(from);
    string movie = Path.Combine(video, "Cs_102_Mengde.usm");
    File.WriteAllBytes(movie, []);
    var install = GameLocatorService.InspectInstall(game);
    var plan = await SophonUpdaterService.BuildUpdatePlanAsync(install, main, GenderSkipMode.KeepAll, true);
    Check(plan.UpdateAvailable && plan.SupportsDeltaPatch && plan.Operations.Count > 0, $"live plan {from} -> {main.Tag}: {plan.Operations.Count} operations");
    Check(plan.Operations.Any(o => o.OperationKind == "SkipStub" && o.RelativePath.Contains("BeyondUGC")), "live plan skips missing BeyondUGC files");

    var few = plan.Operations.Where(o => o.OperationKind == "DownloadOver" && o.TargetSize is > 0 and < 2_000_000 && o.RelativePath.Count(c => c == '/') >= 2)
        .OrderBy(o => o.TargetSize).Take(4).ToList();
    var small = new UpdatePlan { CurrentVersion = from, TargetVersion = main.Tag, UpdateAvailable = true, SupportsDeltaPatch = true, Operations = few, TotalDownloadBytes = few.Sum(o => Math.Max(o.PatchLength, 1)) };
    await SophonUpdaterService.ExecuteUpdatePlanAsync(install, small, new Progress<UpdateProgressReport>(), s => Console.WriteLine("      " + s), default);

    Check(few.Count > 0 && few.All(o => new FileInfo(Path.Combine(game, GamePaths.Native(o.RelativePath))) is { Exists: true } f && f.Length == o.TargetSize), $"{few.Count} real files downloaded, MD5-verified and placed");
    Check(GameLocatorService.InspectInstall(game).GameVersion == main.Tag, "config.ini moved to the new version");
    Check(new FileInfo(movie).Length == 0 && File.ReadAllText(Path.Combine(persist, "res_versions_persist")).Contains(GameLocatorService.EmptyMd5), "stub survived the update and stays protected");
    Console.WriteLine($"      live update took {sw.Elapsed.TotalSeconds:F0}s");
}

// Rebuilds a few genuine files of the previous version, then patches them for real: cancel first, then resume.
async Task LivePatch()
{
    bool fullPatch = Environment.GetEnvironmentVariable("CI") != null; // the 450 MB game executable is only patched in CI
    var sw = Stopwatch.StartNew();
    var (main, _) = await SophonUpdaterService.FetchGameBranchesAsync();
    string from = main.DiffTags.First();
    CreateInstall(from);
    using var http = new HttpClient();
    using var build = JsonDocument.Parse(await http.GetStringAsync("https://sg-public-api.hoyoverse.com/downloader/sophon_chunk/api/getBuild" +
        $"?branch={main.Branch}&package_id={main.PackageId}&password={main.Password}&plat_app=ddxf5qt290cg&tag={from}"));
    var entry = build.RootElement.GetProperty("data").GetProperty("manifests").EnumerateArray().First(m => m.GetProperty("matching_field").GetString() == "game");
    string Prefix(string kind) => entry.GetProperty(kind).GetProperty("url_prefix").GetString()!.TrimEnd('/');
    var old = ProtoWire.ParseSophonManifestProto(ProtoWire.DecompressZstd(await http.GetByteArrayAsync(
        $"{Prefix("manifest_download")}/{entry.GetProperty("manifest").GetProperty("id").GetString()}"))).ToDictionary(a => a.Name);

    var install = GameLocatorService.InspectInstall(game);
    var changed = (await SophonUpdaterService.BuildUpdatePlanAsync(install, main, GenderSkipMode.KeepAll, true)).Operations
        .Where(o => o.OperationKind == "DownloadOver" && old.ContainsKey(o.RelativePath) && !o.RelativePath.EndsWith("pkg_version")).OrderBy(o => o.TargetSize).ToList();
    var pick = changed.Where(o => o.TargetSize > 20_000).Take(6)
        .Concat(changed.Where(o => o.TargetSize is > 3_000_000 and < 30_000_000).Take(2))
        .Concat(changed.Where(o => fullPatch && o.RelativePath == "GenshinImpact.exe")).DistinctBy(o => o.RelativePath).ToList();
    foreach (var op in pick)
    {
        string path = Path.Combine(game, GamePaths.Native(op.RelativePath));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await using var fs = File.Create(path);
        foreach (var c in old[op.RelativePath].Chunks.OrderBy(c => c.Offset))
        {
            fs.Position = c.Offset;
            await fs.WriteAsync(ProtoWire.DecompressZstd(await http.GetByteArrayAsync($"{Prefix("chunk_download")}/{c.ChunkName}")));
        }
    }

    var plan = await SophonUpdaterService.BuildUpdatePlanAsync(install, main, GenderSkipMode.KeepAll, true);
    var patches = plan.Operations.Where(o => o.OperationKind == "Patch").ToList();
    Check(patches.Count >= 5, $"{patches.Count} genuine {from} files ready to patch ({SlimmerEngine.FormatBytes(patches.Sum(o => o.TargetSize))}, {SlimmerEngine.FormatBytes(patches.Sum(o => o.PatchLength))} of patches)");
    string obsolete = plan.UnusedFilesToDelete.First();
    Put(Path.Combine(game, GamePaths.Native(obsolete)), "old");
    UpdatePlan PlanFor(List<UpdateAssetOperation> operations) => new()
    {
        CurrentVersion = from, TargetVersion = main.Tag, UpdateAvailable = true, SupportsDeltaPatch = true, Operations = operations,
        UnusedFilesToDelete = plan.UnusedFilesToDelete, TotalDownloadBytes = operations.Sum(o => o.PatchLength)
    };
    var small = PlanFor(patches);

    var log = new System.Collections.Concurrent.ConcurrentQueue<string>();
    using var cts = new CancellationTokenSource();
    bool cancelled = false;
    try { await SophonUpdaterService.ExecuteUpdatePlanAsync(install, small, new CancelAfterFirstFile(cts), log.Enqueue, cts.Token); }
    catch (OperationCanceledException) { cancelled = true; }
    Check(cancelled && GameLocatorService.InspectInstall(game).GameVersion == from && patches.All(o => new FileInfo(Path.Combine(game, GamePaths.Native(o.RelativePath))).Length == o.OriginalLength),
        "cancelled update leaves the game untouched");
    int kept = Directory.GetFiles(Path.Combine(game, "_slimmer_staging"), "staged_*").Length;
    Check(kept > 0, $"{kept} finished files kept for resuming");

    // Pretend the app died halfway through applying: obsolete files gone, one new file already in place.
    File.Delete(Path.Combine(game, GamePaths.Native(obsolete)));
    var (stagedFile, movedOp) = Directory.GetFiles(Path.Combine(game, "_slimmer_staging"), "staged_*")
        .Select(f => (f, patches.First(o => Path.GetFileName(f).Contains(o.TargetMd5, StringComparison.OrdinalIgnoreCase)))).First();
    File.Move(stagedFile, Path.Combine(game, GamePaths.Native(movedOp.RelativePath)), true);
    var again = await SophonUpdaterService.BuildUpdatePlanAsync(install, main, GenderSkipMode.KeepAll, true);
    var paths = patches.Select(o => o.RelativePath).ToHashSet();
    var left = again.Operations.Where(o => paths.Contains(o.RelativePath)).ToList();
    Check(left.Count < patches.Count && left.All(o => o.RelativePath != movedOp.RelativePath), "after a crash while applying, finished files are recognised");
    small = PlanFor(left);
    Put(Path.Combine(game, GamePaths.Native(obsolete)), "old");
    string removed = Path.Combine(video, "Cs_102_Mengde.usm");
    File.WriteAllBytes(removed, []);

    // Pressing Cancel while files are being swapped must not leave removed files unprotected.
    using var late = new CancellationTokenSource();
    await SophonUpdaterService.ExecuteUpdatePlanAsync(install, small, new CancelWhenApplying(late), log.Enqueue, late.Token);
    Check(late.IsCancellationRequested && GameLocatorService.InspectInstall(game).GameVersion == main.Tag && SlimmerEngine.GetStubbedFileMap(game).FileNames.Count > 0
        && File.ReadLines(Path.Combine(persist, "res_versions_persist")).Any(l => l.Contains("Cs_102_Mengde") && l.Contains("\"fileSize\": 0")),
        "a late cancel still finishes the update and protects removed files");
    foreach (var l in log) Console.WriteLine("      " + l);
    Check(patches.All(o => Convert.ToHexString(System.Security.Cryptography.MD5.HashData(File.ReadAllBytes(Path.Combine(game, GamePaths.Native(o.RelativePath))))).Equals(o.TargetMd5, StringComparison.OrdinalIgnoreCase)),
        $"resumed update: every patched file matches HoYoverse's {main.Tag} MD5");
    Check(!log.Any(l => l.Contains("fallback") || l.Contains("full Sophon chunks")), "binary patching worked without falling back to full downloads");
    if (fullPatch) Check(patches.Any(o => o.RelativePath == "GenshinImpact.exe"), "GenshinImpact.exe patched (this is how Yaagl recognises the new version)");
    Check(!File.Exists(Path.Combine(game, GamePaths.Native(obsolete))) && !Directory.Exists(Path.Combine(game, "_slimmer_staging")), "obsolete file and staging folder removed");
    Console.WriteLine($"      live patch took {sw.Elapsed.TotalSeconds:F0}s");
}

// Removes the newest pulls from a COPY of a real history and syncs: exactly those pulls must come back.
async Task LiveWishes(string dataDir, string gameDir)
{
    AppData.Dir = dataDir;
    WishTrackerService.Http = new HttpClient();
    (WishTrackerService.PageDelay, WishTrackerService.RetryDelay) = (TimeSpan.FromMilliseconds(300), TimeSpan.FromSeconds(2));
    var before = WishTrackerService.Load(out _).Items;
    var cut = before.OrderByDescending(i => i.Time, StringComparer.Ordinal).ThenByDescending(i => i.Id, StringComparer.Ordinal).Take(30).Select(i => i.Id).ToHashSet();
    var db = new WishDatabase { Items = before.Where(i => !cut.Contains(i.Id)).ToList() };
    var link = WishHistoryService.ExtractUrl(gameDir);
    Console.WriteLine($"      {link.Candidates.Count} link(s) in the cache, last written {link.CacheUpdated}");
    var r = await WishTrackerService.SyncAsync(link.Candidates, db, null, default);
    if (r.Expired) { Console.WriteLine("SKIP  the wish link has expired"); return; }
    Check(r.Error == null, $"live sync: {r.Error ?? $"{r.Added} added"}");
    Check(cut.All(id => db.Items.Any(i => i.Id == id)) && db.Items.Select(i => i.Id).Distinct().Count() == db.Items.Count, "every removed pull came back, none twice");
    Check(db.Items.All(i => i.Uid.Length > 0) && WishAnalysis.Accounts(db).Count == 1, "older records were matched to the account");
    Console.WriteLine($"      {db.Items.Count - before.Count} pulls are newer than the saved history");
}

void WishScreenshots(string dir, string dataDir)
{
    Directory.CreateDirectory(dir);
    AppData.Dir = dataDir;
    AppBuilder.Configure<App>().UseSkia().WithInterFont()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false }).SetupWithoutStarting();
    AppData.AllowBackgroundWork = args.Contains("--online"); // portraits and codes; automatic sync stays off
    CompanionState.Current.AutoSync = false;
    var w = new MainWindow();
    void Shoot(string name, int ms = 500)
    {
        var until = Stopwatch.StartNew();
        while (until.ElapsedMilliseconds < ms) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); Thread.Sleep(15); }
        using var frame = w.CaptureRenderedFrame();
        frame?.Save(Path.Combine(dir, name + ".png"));
        Check(frame != null, $"{name} rendered");
    }
    T Find<T>(string name) where T : Control => w.GetVisualDescendants().OfType<T>().First(c => c.Name == name);
    w.Show();
    w.ShowPage(3); Shoot("w1-overview", args.Contains("--online") ? 6000 : 900);
    var tabs = Find<ListBox>("Tabs");
    Find<ListBox>("BannerList").SelectedIndex = 1; Shoot("w1b-weapon");
    tabs.SelectedIndex = 1; Shoot("w2-history");
    int rows = Find<ListBox>("HistoryList").ItemCount;
    Find<ListBox>("RankFilter").SelectedIndex = 3; Shoot("w2b-everything");
    Check(Find<ListBox>("HistoryList").ItemCount == WishTrackerService.Load(out _).Items.Count && rows > 0, "history lists every saved pull");
    tabs.SelectedIndex = 2; Shoot("w3-collection");
    var tile = Find<ItemsControl>("CollectionList").GetVisualDescendants().OfType<Button>().First();
    tile.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Shoot("w3b-from-tile", 200);
    Check(tabs.SelectedIndex == 1 && Find<ListBox>("HistoryList").Items.OfType<PullRow>().All(p => p.Name == (string)tile.Tag!), "a collection tile opens its pulls");
    tabs.SelectedIndex = 3; Shoot("w4-empty-plan", 100);
    Find<NumericUpDown>("NumPrimos").Value = 12000; Shoot("w4-planner");
    w.ShowPage(4); Shoot("w5-today", args.Contains("--online") ? 5000 : 300);
    w.ShowPage(3); tabs.SelectedIndex = 0; w.Width = 1020; w.Height = 660; Shoot("w6-small");
    w.Width = 1220; w.Height = 790;
    Find<Button>("BtnTheme").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Shoot("w7-light");
    w.ShowPage(0); Shoot("w8-light-play");
    w.Close();
}

void Screenshots(string dir, string? inspect = null)
{
    Directory.CreateDirectory(dir);
    CreateInstall("7.2.0");
    // Sparse-ish sample files so the storage strip has something to show.
    var samples = new (string Name, int Mb)[] { ("Cs_LiYue_1.usm", 9), ("Cs_Inazuma_1.usm", 12), ("Cs_Sumeru_1.usm", 14), ("Cs_Fontaine_1.usm", 16), ("Cs_Natlan_1.usm", 11),
        ("Cs_NodKrai_1.usm", 7), ("Cs_AQ7008.usm", 10), ("Cs_AQ7033_Extra.usm", 5), ("Cs_EQ_1.usm", 4), ("Cs_Fontaine_Boy.usm", 6), ("Cs_Fontaine_Girl.usm", 6) };
    foreach (var (name, mb) in samples) File.WriteAllBytes(Path.Combine(video, name), new byte[mb << 20]);
    File.WriteAllBytes(Path.Combine(video, "Cs_102_Mengde.usm"), []);

    AppBuilder.Configure<App>().UseSkia().WithInterFont()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false }).SetupWithoutStarting();
    var w = new MainWindow();
    void Shoot(string name, int ms)
    {
        var until = Stopwatch.StartNew();
        while (until.ElapsedMilliseconds < ms) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); Thread.Sleep(20); }
        using var frame = w.CaptureRenderedFrame();
        frame?.Save(Path.Combine(dir, name + ".png"));
        Check(frame != null, $"{name} rendered");
    }
    w.Show();
    w.SetGamePath("");
    Shoot("0-no-game", 800);
    w.SetGamePath(game);
    string[] pages = ["1-play", "2-space", "3-hotfixes", "3b-wishes", "3c-today", "4-activity"];
    for (int i = 0; i < pages.Length; i++)
    {
        w.ShowPage(i);
        Shoot(pages[i], i == 0 ? 4000 : 600);
    }
    w.Width = 1020; w.Height = 660;
    w.ShowPage(0);
    Shoot("5-play-small", 600);
    w.ShowPage(1);
    Shoot("6-space-small", 600);
    w.Width = 1200; w.Height = 780;

    if (inspect != null)
    {
        // Read-only look at a real install: scan it and ask for the live revision. No button that writes is pressed.
        w.SetGamePath(inspect);
        w.ShowPage(0); Shoot("real-play", 6000);
        w.ShowPage(1); Shoot("real-space", 500);
        w.ShowPage(2);
        w.GetVisualDescendants().OfType<Button>().First(b => b.Name == "BtnCheck").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Shoot("real-hotfixes", 12000);
        w.Close();
        return;
    }

    // Click through the real buttons.
    if (w.GamePath != game) throw new InvalidOperationException("Refusing to click: the window is not showing the test install.");
    T Find<T>(string name) where T : Control => w.GetVisualDescendants().OfType<T>().First(c => c.Name == name);
    void Click(Button b) => b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    bool Wait(Func<bool> done, int seconds = 20)
    {
        var until = Stopwatch.StartNew();
        while (!done() && until.Elapsed.TotalSeconds < seconds) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); Thread.Sleep(20); }
        return done();
    }
    string? Answer(string? button, string? shot = null)
    {
        if (!Wait(() => w.DialogHost.Children.Count > 0)) return null;
        var d = w.DialogHost.Children[0];
        for (int i = 0; i < 10; i++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); Thread.Sleep(20); }
        if (shot != null) using (var frame = w.CaptureRenderedFrame()) frame?.Save(Path.Combine(dir, shot + ".png"));
        string title = d.GetVisualDescendants().OfType<TextBlock>().First().Text!;
        Click(d.GetVisualDescendants().OfType<Button>().First(b => (string?)b.Content == button));
        Wait(() => w.DialogHost.Children.Count == 0);
        return title;
    }
    long Size(string name) => new FileInfo(Path.Combine(video, name)).Length;
    bool SpaceReady() => Find<SpaceView>("SpacePage").IsEnabled;

    Find<ListBox>("Traveler").SelectedIndex = 2;
    Click(Find<Button>("BtnRemove"));
    Check(Answer("Cancel", "7-confirm")?.StartsWith("Remove ") == true && Wait(SpaceReady) && Size("Cs_LiYue_1.usm") > 0, "cancelling the prompt removes nothing");
    Shoot("8-after-cancel", 800);
    Check(Find<ListBox>("Traveler").SelectedIndex == 2, "selection survives a rescan");
    Click(Find<Button>("BtnRemove"));
    Answer("Remove");
    Check(Wait(() => SpaceReady() && Size("Cs_LiYue_1.usm") == 0), "Remove empties the ticked files");
    Shoot("9-removed", 1500);
    Check(Size("Cs_Fontaine_Boy.usm") == 0 && Size("Cs_AQ7033_Extra.usm") > 0, "unticked Snezhnaya 7.3 is kept");

    var menu = ((MenuFlyout)Find<Button>("BtnMore").Flyout!).Items.OfType<MenuItem>().First(m => ((string)m.Header!).StartsWith("Restore"));
    menu.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
    Check(Answer("Restore")?.StartsWith("Restore ") == true && Wait(() => SpaceReady() && !File.Exists(Path.Combine(video, "Cs_LiYue_1.usm"))) && Size("Cs_AQ7033_Extra.usm") > 0,
        "Restore clears only the empty files");

    w.ShowPage(2);
    Click(Find<Button>("BtnCheck"));
    Check(Wait(() => Find<Button>("BtnCheck").IsEnabled && Find<TextBlock>("LblResult").IsVisible, 40), $"hotfix check answers: {Find<TextBlock>("LblServer").Text}");
    Shoot("10-hotfix-checked", 400);

    w.ShowPage(0);
    Check(Wait(() => Find<Control>("PnlUpdate").IsVisible), "update offered");
    Click(Find<Button>("BtnUpdate"));
    Check(Wait(() => ((string)Find<Button>("BtnUpdate").Content!).StartsWith("Download "), 60), $"update size shown: {Find<Button>("BtnUpdate").Content}");
    Shoot("11-update-size", 400);

    bool refused = false;
    try { GameGuard.RequireFreeSpace(game, new UpdatePlan { Operations = [new UpdateAssetOperation { RelativePath = "x", TargetMd5 = "", CategoryField = "game", OperationKind = "Patch", TargetSize = 1L << 50 }] }); }
    catch (IOException) { refused = true; }
    Check(refused, "an update that doesn't fit on the disk is refused");
    w.Close();
}

sealed class CancelWhenApplying(CancellationTokenSource cts) : IProgress<UpdateProgressReport>
{
    public void Report(UpdateProgressReport r) { if (r.Stage.StartsWith("Applying")) cts.Cancel(); }
}

sealed class CancelAfterFirstFile(CancellationTokenSource cts) : IProgress<UpdateProgressReport>
{
    public void Report(UpdateProgressReport r) { if (r.CompletedItems > 0) cts.Cancel(); }
}
