// Self-contained checks for the shared engine on a throw-away fake install.
//   dotnet run                       offline checks
//   dotnet run -- --live             also runs a real (tiny) update against HoYoverse's CDN
//   dotnet run -- --shots <dir>      also renders every page to PNG (writes SlimmerLauncher's settings file!)
using System.Diagnostics;
using System.Text;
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
    int shots = Array.IndexOf(args, "--shots");
    if (shots >= 0) Screenshots(args[shots + 1]);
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

void Screenshots(string dir)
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
    string[] pages = ["1-play", "2-space", "3-hotfixes", "4-activity"];
    for (int i = 0; i < pages.Length; i++)
    {
        w.ShowPage(i);
        Shoot(pages[i], i == 0 ? 4000 : 600);
    }
    w.Width = 900; w.Height = 620;
    w.ShowPage(0);
    Shoot("5-play-small", 600);
    w.ShowPage(1);
    Shoot("6-space-small", 600);
}
