## <p align="center">GenshinSlimmer & SlimmerLauncher</p>

<p align="center">
  <img width="380" alt="GenshinSlimmer & SlimmerLauncher Logo" src="gensh_slimmer_launcher_logo.png" />
</p>

<p align="center">
  <a href="https://github.com/dnullptr/GenshinSlimmer/releases"><img src="https://img.shields.io/badge/SlimmerLauncher-v1.1%20(GenshinSlimmer%20v15)-238636?style=for-the-badge&logo=github" alt="SlimmerLauncher v1.1" /></a>
  <a href="https://ko-fi.com/dnullptr"><img src="https://img.shields.io/badge/Support%20on-Ko--fi-29ABE0?style=for-the-badge&logo=kofi&logoColor=white" alt="Ko-fi" /></a>
  <a href="https://paypal.me/dnullptr"><img src="https://img.shields.io/badge/Donate-PayPal-00457C?style=for-the-badge&logo=paypal&logoColor=white" alt="PayPal" /></a>
</p>

<p align="center">
  <b>Smart delta game updater &amp; disk-space slimmer for Genshin Impact</b> — bypasses HoYoPlay's 45–50 GB update repairs, keeps pre-rendered cutscenes &amp; BeyondUGC audio stubbed at <code>0 KB</code>, and auto-syncs live server manifests.
</p>

---

### Download & Version

- **Recommended:** **SlimmerLauncher v1.1** *(Standalone C# WinUI 3 `.exe` powered by **GenshinSlimmer v15 Engine**)* — download `SlimmerLauncher-v1.1-win-x64.zip` from [GitHub Releases](https://github.com/dnullptr/GenshinSlimmer/releases), extract anywhere, and run `SlimmerLauncher.exe` (no PowerShell scripts or copying into the game folder required).
- **Beta for Windows and macOS:** see [SlimmerLauncher 1.2 beta](#slimmerlauncher-12-beta-windows-and-macos).
- **Legacy CLI edition:** `GenshinSlimmer.ps1` (**v14**).

---

### What's New in SlimmerLauncher v1.1 (2026 Dec 19)
- **Fixed Silent-Update Auto-Fetch & Recovery (7.3.0 / `R50108615`):**
  - When HoYoverse rotates a major version's `dispatchSeed` (`ProtoDispatchKey`) before Collapse's metadata repo updates, `query_cur_region` rejects the old seed. `SlimmerLauncher` no longer masks this with a stale hardcoded baseline — it reports the live dispatch status honestly and automatically prioritizes any user-supplied **Custom DispatchSeed**.
  - **Automatic `cache_versions_*` & `info.txt` Recovery:** If a silent update hits before the new `ProtoDispatchKey` is published, simply launch the game to the download prompt → click **Stop Download** → close the game → click **Auto-Fetch R & Full Sync** in **Revisions & Hotfixes**. `SlimmerLauncher` detects the higher `Persistent\cache_versions_<R>` (e.g., `50108615`), cleans `.tmp`/`*versions_remote*`, syncs `res_revision` + `res_revision_eternal`, and preserves existing newer `silence_revision` / `data_revision` values instead of downgrading them.
- **One-Click Desktop Shortcut:** Added a **Desktop Shortcut** button directly on the main Launcher screen (`SlimmerLauncher.lnk` with app icon) so you can launch straight into SlimmerLauncher like HoYoPlay.
- **Launch Progress Animation & Running-Game Guard:** Clicking **Launch Game** now displays a smooth ~2.5-second launch progress bar animation and monitors running game processes (`GenshinImpact.exe` / `YuanShen.exe`) so the button switches to **Game Running** and prevents duplicate launches while Genshin is already open.

---

### Prior Version History

- **SlimmerLauncher v1.0 / GenshinSlimmer v15 (2026 Dec):** Standalone WinUI 3 launcher (`SlimmerLauncher.exe`), Smart Sophon Delta Updater (`getGameBranches` + `getPatchBuild` + `HDIFF13`) skipping all `0 KB` `.usm` stubs and missing `BeyondUGC` (~5.7–7.9 GiB vs 50+ GiB in HoYoPlay), Pre-Update Traveler Gender Filter, 7.3 `DownloadPref` sync, and split **Snezhnaya 7.0–7.2 / 7.3** targets.
- **v14 (2026 Nov):** Added **Live Server Revision Auto-Fetch** (`query_cur_region` protobuf decryption before launch) and PR #20 (**@DarRahman**) silent-update recovery (`res_revision_eternal` sync + clearing `Persistent\VideoAssets\*.tmp` and `*versions_remote*`).
- **v13 (2026 Nov):** Added WPF Dark GUI (`GenshinSlimmer_GUI.ps1`), split 7.0–7.1 / 7.2 Snezhnaya options, experimental `pkg_version` sync (`[P]`), Prologue `Cs_102*` / `*Backstory*`, and auto-refreshing `.bak` manifests.
- **v12 (2026 Oct):** Fixed 7.1 strict `"hash"` validation (`ef46db3751d8e999`), suffix matching for `VideoAssets/` prefix changes, and multi-manifest `*versions*persist*` scanning.
- **v11 (2026 Sep):** Replaced Windows ACL Deny locks with `res_versions_persist` manifest sync (`[M]`), Revision Manager (`[R]`), UAC auto-elevation, and legacy ACL cleanup (`[U]`).

---

### SlimmerLauncher 1.2 beta (Windows and macOS)

**Beyond slimming (1.2 beta 5):**
- **Wishes:** every 3★, 4★ and 5★ pull with portraits, pity, 50/50 results and search; a collection view; a planner with real odds. Syncs by itself after you open Wish History in the game (More, Sync automatically). Keeps pulls after HoYoverse's 12-month limit, tells accounts apart, and imports and exports [UIGF](https://uigf.org).
- **Today:** resin timer, server resets and active redemption codes from the Genshin Impact Wiki.

One redesigned app for both systems, using the same engine as v1.1. It is a beta: a full game update has not been tested on macOS yet.

**Windows:** download `SlimmerLauncher-*-windows-x64.exe` and run it. No installation needed.

**macOS 14 or newer:** runs next to [Yaagl](https://github.com/yaagl/yet-another-anime-game-launcher) ("Yaagl OS"), which installs the regular Windows game files. Download the `.dmg` for your Mac (`arm64` = Apple Silicon, `x64` = Intel), open it and drag SlimmerLauncher into Applications. The app is not notarized by Apple, so the first launch is blocked: open **System Settings > Privacy & Security** and click **Open Anyway**, or run

```sh
xattr -dr com.apple.quarantine /Applications/SlimmerLauncher.app
```

**Use:**
1. **Free up space:** tick what you have already watched and remove it.
2. **Play:** protects the removed files and checks for a silent hotfix first, so the login door doesn't download them again. On macOS it then opens Yaagl, which starts the game.
3. **Update in SlimmerLauncher**, not in HoYoPlay or Yaagl. Their update and repair download the removed files again. On macOS, quit Yaagl first.

**Build:** needs the .NET 8 SDK. Windows: `dotnet publish SlimmerLauncher.Desktop -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true`. macOS: `./SlimmerLauncher.Desktop/build-app.sh arm64`.

---

### Key Features
- **Delta Patch Engine:** Updates major/minor patches (`7.x -> 7.y`) via HTTP `Range` diffs + HDiffPatch without wiping stubs.
- **Anti-Redownload Manifest Engine:** Synchronizes `res_versions_persist` (and audio variants) + `res_revision` / `res_revision_eternal` so the in-game checker validates `0 KB` stubs as intact.
- **Supported Targets:** Mondstadt, Liyue, Inazuma, Sumeru, Fontaine, Natlan, Nod-Krai, Snezhnaya (split `7.0–7.2` / `7.3`), Events & Misc, **BeyondUGC** audio cache, and **Boy/Girl Traveler** duplicates.
- **NTFS LZX Compression:** One-click `compact.exe /EXE:LZX` support for extra disk savings.

---

### Major Updates & Silent Hotfixes Note
For game updates (`7.x -> 7.y`), update **inside `SlimmerLauncher.exe`** instead of HoYoPlay so HoYoPlay doesn't repair/re-download your stubbed `BeyondUGC` and `.usm` files. After launching a new version for the first time, if a silent hotfix triggers at the login door:
1. Click **Auto-Fetch R & Full Sync** in **Revisions & Hotfixes**.
2. If HoYoverse rotated the version's `ProtoDispatchKey` and live dispatch is unavailable yet, either paste a custom 16-hex `DispatchSeed`, **or** let the game hit the download prompt → click **Stop Download** → close the game → click **Auto-Fetch R & Full Sync** again (recovers automatically from `cache_versions_*`) or enter the `R` number manually (e.g., `50108615`).

---

### Support the Project
I've been building and maintaining GenshinSlimmer for over a year to save the community 40–50+ GB on every patch. If SlimmerLauncher & GenshinSlimmer saved your SSD, consider buying me a coffee!

<p>
  <a href="https://ko-fi.com/dnullptr"><img src="https://img.shields.io/badge/Ko--fi-ko--fi.com%2Fdnullptr-29ABE0?style=flat-square&logo=kofi&logoColor=white" alt="Ko-fi" /></a>
  <a href="https://paypal.me/dnullptr"><img src="https://img.shields.io/badge/PayPal-paypal.me%2Fdnullptr-00457C?style=flat-square&logo=paypal&logoColor=white" alt="PayPal" /></a>
</p>

---

### Screenshots from v13 (Legacy PowerShell GUI & Terminal)
<img width="1020" height="999" alt="image" src="https://github.com/user-attachments/assets/56c1cc01-2226-4939-91ff-022c06654f66" />
<img width="1218" height="931" alt="image" src="https://github.com/user-attachments/assets/10151893-683f-4237-9f70-4ea2a3895984" />
