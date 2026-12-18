<!-- SPDX-License-Identifier: GPL-3.0-or-later
     Copyright (C) 2026 SGC Labs contributors -->

# WiX v7 Burn bundle with a custom WPF bootstrapper application: risks and fixes

Read on 2026-12-08. Every item says VERIFIED (I read it in a vendor page or source today), INFERENCE (my reasoning from verified facts) or UNVERIFIED (could not confirm; needs a test). The FireGiant docs site returns mostly navigation text through the fetch tool, so where the page body was unreadable I read WiX engine source on GitHub instead (raw.githubusercontent.com/wixtoolset/wix/main/src/burn/engine/*.cpp, read 2026-12-08).

## 0. Where we stand (facts)

- WiX 7.0.1 is the latest release, published 26 Oct 2026 (security release: removes a vulnerable .NET assembly, adds `-nohardlinks`). 7.0.0 was 6 Apr 2026. Sources: github.com/wixtoolset/wix/releases; docs.firegiant.com/wix/whatsnew/releasenotes/ (VERIFIED).
- The `wix` dotnet tool 7.0.1 targets net8.0 and is compatible with net9 and net10 (nuget.org/packages/wix/7.0.1, VERIFIED). `WixToolset.BootstrapperApplicationApi` 7.0.1 targets net462 and netstandard2.0, 2.84 MB (nuget.org, VERIFIED). So a BA can be .NET Framework 4.6.2+ or .NET (it is just an exe that talks to Burn).
- Since WiX v5, BAs run out of process: the BA is a separate exe (WinExe for C#), Burn starts it, `ManagedBootstrapperApplication.Run` always runs the UI on its own thread, `OnCreate`/`OnDestroy` replace the factory. Source: docs.firegiant.com/wix/whatsnew/oopbas/ (VERIFIED). Reason: .NET 8 AOT and single-file broke v4's in-process .NET hosting (wixtoolset/issues #7916, VERIFIED). This is why our self-contained single-file BA works at all.
- WiX v7 EULA: OSMF v1.1, fee only above US$10,000 annual revenue; accept with `-acceptEula wix7` or `<AcceptEula>wix7</AcceptEula>` in the .wixproj (docs.firegiant.com/wix/osmf/, VERIFIED). Free forever app with no revenue: no fee, but acceptance is still required in CI.
- v7 also adds: dual-purpose MSI packages with per-user/per-machine chosen by the BA, `Payloads` element, long paths, RedirectionGuard, integrity-level elevation detection (rc.1 blog, release notes, VERIFIED). Heat is removed.
- Our PJ repo: .NET SDK 10.0.404 pinned in global.json (same as the newest SDK line on the runner image and nuget 10.0.404 listed on dotnet.microsoft.com 2026-12-08); runtime 10.0.15 released 10 Nov 2026 (VERIFIED). Publish is self-contained, single-file, compressed, not trimmed, not R2R (sgc-shared Release.Publish.props, read locally).
- GitHub `windows-latest` image 20261129.346.1 (Windows 10.0.26100) has WiX **3.14.1** only plus .NET SDKs 8.0.x, 9.0.x, 10.0.115/204/303/404 and 11.0.100 (github.com/actions/runner-images Windows2025-Readme, VERIFIED). WiX 7 must be installed by `dotnet tool install`.

## 1. Risk register

Format: RISK, evidence, FIX.

### R1. Bundle size and Package Cache disk use (spike: setup 152 MB, 145 MB left in Package Cache)

- Evidence: BA 58 MB + MSI 96 MB. Burn caches packages by default (`Cache="keep"`). Valid values for MsiPackage/@Cache are `keep` (default), `force`, `remove`. `remove`: cached to run securely, then always removed when finished. `keep`: stays until package uninstalled. `force`: always stays (docs.firegiant.com/wix/schema/wxs/msipackage/, docs.firegiant.com/wix/api/wixtoolsetmbacore/bootstrapper_cache_type/, VERIFIED). The BA payloads stay cached as long as the bundle is installed because Settings > Uninstall runs the cached bundle (INFERENCE from Burn design; a Microsoft Q&A answer says the same, community, not official).
- FIX in order of size win:
  1. `Cache="remove"` on the MsiPackage: should free about 96 MB. Cost: repair (and a later upgrade that needs the old package's source) may have to find the MSI again. UNVERIFIED whether `/repair` from Settings works with the MSI removed; Windows Installer keeps its own copy of the MSI under C:\Windows\Installer, and uninstall by product code does not need the payload (INFERENCE). Test: install, uninstall via ARP, repair via ARP, major upgrade, all with `Cache="remove"`, in the VM. If repair fails, do not offer Repair in the BA ("reinstall" is the fix this audience needs anyway).
  2. Shrink the BA (the other 58 MB). Options, see R2.
  3. Do not double-compress: the single-file compression (LZ-style) already inside the BA exe and the app exe gains nothing inside Burn's cab container. Measure `EnableCompressionInSingleFile=false` for the BA and for the app: the cab may compress them as well or better and it removes the start-up cost (R3). UNVERIFIED size result; one build each is enough.
  4. The cache folder can be moved by IT through policy (HKLM\Software\Policies\WiX\Burn, value PackageCache; spelling of the key differs between sources, UNVERIFIED). Source file cache.cpp confirms "machine package cache can be redirected through policy" (VERIFIED).
- Do not use `Compressed="no"`/external download: one-file setup is the point.

### R2. BA runtime choice: self-contained .NET 10 vs .NET Framework 4.8(.1) vs shared runtime vs trim/AOT

- WPF cannot be trimmed: Microsoft docs say trimming support for WPF is disabled in the SDK, almost no WPF apps run after trimming, tracked in dotnet/wpf#3811 (learn.microsoft.com .../trimming/incompatibilities, page updated 2025-12-03, VERIFIED). What's new in WPF for .NET 10 (updated 2026-02-10) lists no trimming or AOT (VERIFIED). A proof-of-concept fork (lezzi/wpfaot) exists, not official. So 58 MB cannot be trimmed away; NativeAOT is not available for WPF.
- .NET Framework 4.8 is in-box on Windows 10 1903 and later and Windows 11; 4.8.1 is in-box only on Windows 11 22H2 and later and Server 2025 (Win10 gets it only as an add-on) (learn.microsoft.com .../versions-and-dependencies, updated 2026-03-30, VERIFIED). Microsoft states Framework stays in Windows with no removal plans (same page). So a **net48** BA (target `net48`, not 4.8.1) needs no runtime payload: the BA shrinks from 58 MB to well under 5 MB (size UNVERIFIED, estimate), starts in well under a second (no single-file decompression, no 58 MB scan; INFERENCE), and works on every Windows 10 version we support (1903+; the only gap is Windows 10 1809 and older, which are out of support anyway).
- Costs of net48: (a) the "latest of everything" rule: the BA would be the one project not on .NET 10; (b) C# is still the latest language version for net48 only partly (LangVersion `latest` compiles, but .NET 10 library APIs are missing); (c) sgc-shared Brand styles, TextScale, MotionPreference, LiveRegion are in `Sgc.Shell` which targets net10.0-windows (read locally), so the XAML/dictionaries would have to be multi-targeted or linked into the BA; (d) WPF on Framework has the older Aero2/Win10 look, no Fluent theme (the Fluent style work in .NET 10 is still in progress per the WPF docs, VERIFIED). WPF-UI 4.3.0 (4 May 2026) supports net462, net481 and net8/9/10 (nuget.org, VERIFIED), so a library-based look is possible on both.
- Self-contained .NET 10 BA (the spike): proven working, shares all code with the apps, costs 58 MB in the setup and in the cache, 8.6 s first start on Windows 11 (R3).
- Framework-dependent .NET 10 BA with the runtime installed first: rejected. A prerequisite install means a .NET installer inside a beginner setup, a possible reboot (the WiX "Cleanup Bundle After Quit" WIP exists because of exactly this reboot trap; WIP 6297, VERIFIED text), and the .NET popup problem: with a WinExe BA and no runtime, .NET shows its own download dialog before Burn can install the prerequisite (wixtoolset/issues #8654, closed 6 Mar 2026 by documentation only, workaround `DOTNET_DISABLE_GUI_ERRORS=1` or OutputType Exe; VERIFIED).
- Sharing one runtime between the BA and the app: not possible for self-contained apps (each is its own runtime copy). Idea of the BA reusing the installed app's runtime on repair/uninstall: rejected (fails on first install, fragile).
- **Recommendation**: decide by a measured spike of a net48 BA that reuses only the XAML resource dictionaries and brand tokens (2 hours of work): if first-window time and size are as expected, ship net48 for the BA and keep everything else on .NET 10. If .NET 10 everywhere is required, keep the self-contained BA and apply R1 + R3 fixes. Either way the decision is a one-time cost now, not later.

### R3. First-start time and Defender scanning of big files

- Spike: Windows 10 first window after 1.2 s; Windows 11 first start 8.6 s (Defender scanning, extraction of the BA from the bundle, JIT). The BA is a ~150 MB exe uncompressed on disk after extraction (INFERENCE).
- Verified: compressed single-file apps must decompress assemblies into memory at every start, which adds start-up latency and memory; Microsoft says to measure before enabling compression where start-up matters (single-file overview, updated 2026-12-04, VERIFIED). ReadyToRun reduces JIT work, grows assemblies 2-3x, and on Windows x64 the SDK can cross-compile for x86, x64 and Arm64 (ready-to-run page, updated 2026-11-10, VERIFIED). Composite R2R is on by default for self-contained single-file R2R (same page).
- FIX (apply to the BA first, then consider for the app):
  1. `EnableCompressionInSingleFile=false` for the BA.
  2. `PublishReadyToRun=true` for the BA (the repo comment says it needs a compiler pack not in the SDK; the pack is the NuGet package `microsoft.netcore.app.crossgen2.<rid>`, restored automatically with a RID; offline restore is the only issue. UNVERIFIED that it restores without extra feed config on the runner; test once).
  3. `TieredPGO=false`, `TieredCompilation` defaults, no logging at start; show the window before doing detection work (the spike already shows the window first).
  4. Pre-show: Burn starts the BA only after extracting it, so there is nothing to show before it. An alternative is a tiny native splash: rejected (more code).
  5. A net48 BA removes most of this problem (R2).
- Defender: scanning cost is paid per file written; a smaller BA means less. Unsigned binaries get a cloud lookup (INFERENCE). Signing (R17) reduces this; time-to-first-window must be re-measured with the signed build.

### R4. Accessibility of a custom BA (screen readers, keyboard, high contrast, DPI)

- Burn gives no UI help: WixStdBA has its own limited UI; a custom WPF BA gets WPF's UI Automation for free for standard controls, nothing else. We must supply it. VERIFIED nothing about WixStdBA accessibility; INFERENCE only.
- FIX (acceptance list, test in the VM, not just by reading):
  - Every control has `AutomationProperties.Name` and a visible keyboard focus; Tab order is logical; Enter = default button, Esc = cancel; an access key on every button (WPF .NET 10 fixed missing RecognizesAccessKey and High Contrast crashes in Fluent; WPF docs, VERIFIED).
  - Progress and status text announce through a live region (`LiveRegion.cs` already exists in Sgc.Shell, read locally); progress bar with `AutomationProperties.Name`.
  - High Contrast: use `SystemColors`/theme brushes only; the apps already have high-contrast design images (docs/design/*-high-contrast.png, read locally), so reuse the same dictionaries.
  - DPI: per-monitor v2 `app.manifest` for the BA exe (Burn does not provide it); sgc-shared already has `app.manifest` and `TextScale.cs`. The per-monitor DPI doc URL I tried returned 404, so the exact manifest text is UNVERIFIED, copy the app's own manifest. Test 100, 125, 150, 175, 200, 225 percent, and the Windows "text size" slider (TextScale).
  - Test with Narrator on the VM once per release; test Tab-only use of the whole flow, and `/passive`.
- Log the BA's accessibility checks in docs/dev/manual-checks.md.

### R5. Windows 10, Windows 10 Home, and .NET 10 support status

- .NET 10 officially supports only these Windows 10 versions: 21H2 (E), 21H2 (IoT), 1809 (E), 1607 (E) (enterprise/IoT editions); consumer 22H2 Home/Pro is NOT in the list (dotnet/core release-notes/10.0/supported-os.md, last updated 2026/09/28, VERIFIED). The spike ran fine on Windows 10 (VERIFIED by the spike), so it works but is not an officially supported combination for Home/Pro.
- Windows 10 reached end of support 14 Oct 2025; consumer ESU was extended to 12 Oct 2027 in June 2026 (press reports, bleepingcomputer/tomshardware, not Microsoft's own page: PARTLY VERIFIED).
- FIX: keep Win10 support as a tested-by-us claim ("works on Windows 10 22H2 in our tests") and do not promise Microsoft support. Test matrix: Win10 22H2 Home (the spike used a VM; Home-specific test still to do: no Group Policy editor, no Hyper-V, Defender on), Win10 LTSC 2021 (supported by .NET), Win11 24H2/25H2. A net48 BA works on all of those with no dependency on .NET 10 OS support.

### R6. Windows on ARM64

- Windows 11 on Arm emulates x86 and x64 (Prism since 24H2); Windows 10 on Arm emulates only x86 (learn.microsoft.com/windows/arm/apps-on-arm-x86-emulation, 2025-11-07, VERIFIED). .NET 10 lists Arm64 for Windows and says x64/x86 emulators supported on Windows 11 Arm64 (VERIFIED).
- Consequence: an x64-only bundle runs on Windows 11 Arm64 (burn, BA, app, Tor Go proxy under emulation) and does NOT run on Windows 10 Arm64. Emulation covers user mode only, no drivers (VERIFIED); we have no driver.
- Burn supports ARM64 bundles natively (v4.0.6 notes say ARM64 supported in core toolset, extensions, Burn, VERIFIED via search result summary; the Burn engine is per-platform and a bundle contains only its own architecture). A BA must match the bundle architecture or be managed AnyCPU (WiX FAQ page, VERIFIED).
- FIX / decision: ship x64 only for 0.9.0 and 1.0.0. State "Windows 11 on Arm runs it through emulation; Windows 10 on Arm is not supported" in the docs. Revisit arm64 at 1.1 as a separate decision: it would need an arm64 .NET publish (R2R cross-compile from x64 is supported), a GOARCH=arm64 Go build of the proxy and launcher, a second MSI, and a second bundle; keeping the net48 BA would make the BA arch-neutral (AnyCPU). Test once on a Windows 11 Arm VM or device before claiming emulation works (UNVERIFIED for our stack; Tor proxy performance under emulation unknown).

### R7. Files in use and Restart Manager during upgrade (app or service running)

- VERIFIED from source (apply.cpp, main): Burn forwards the MSI's files-in-use message to the BA as `OnExecuteFilesInUse` with type MSI or MSI_RM, then passes the BA's answer straight through to Windows Installer (`fPassthrough = TRUE`). So in a custom BA **we** decide what happens: our BA must implement `OnExecuteFilesInUse`. Windows Installer's own rules: silent UI level always shuts down applications and services through Restart Manager (Microsoft docs via search summary; `MSIRESTARTMANAGERCONTROL` property; INFERENCE for our package).
- Our existing design (docs/packaging-puddle-jumper.md, read locally) already makes the helper end the open app (#25) and remove the service at MSI uninstall; the bundle must keep that in the MSI (the helper runs as an MSI custom action), because a bundle upgrade runs the MSI major upgrade, which uses the same custom action path. UNVERIFIED that the helper custom action runs on the *old* package's removal during a bundle-driven upgrade; test: install old bundle, set up sharing, run new bundle quietly.
- SUPERSEDED (11 Dec 2026, `docs/decisions.md`, #70): the window answers IDIGNORE to both messages and each app's MSI closes its own app with WiX's `util:CloseApplication`. The plan below was not adopted.
- FIX: in the BA, `OnExecuteFilesInUse`: if the file list holds only PuddleJumper files, return IDOK (let RM close them; the app restarts only if it registered for restart: use `RegisterApplicationRestart` or just do not restart) and show the names in the progress text when not quiet; in quiet mode never return IDCANCEL silently; log the list. The MSI authoring `MsiRMFilesInUse` is not used with an external UI. Test cases: app open, service running, Explorer holding the install folder.
- Do not call RmShutdown from our own code (Microsoft guidance: custom actions should not use RmShutdown/RmGetList/RmRestart, VERIFIED via search summary).

### R8. Reboot handling and exit codes

- VERIFIED (engine.cpp): the process exit code comes from the BA (`userExperience.dwExitCode`, set when the BA calls `Engine.Quit(code)`); Burn itself returns the ERROR_SUCCESS_REBOOT_REQUIRED HRESULT only for related bundles. VERIFIED (core.cpp): Burn's own command line parser handles `-q/-quiet/-s/-silent`, `-passive`, `-layout [dir]`, `-uninstall`, `-repair`, `-modify`, `-unsafeuninstall`, `-package/-update`, `-l/-log/-xlog <path>`, `-?/-h/-help`, `-peruser`/`-permachine` (new in v7 for dual-purpose scope), `-disablesystemrestore`, `-noaupause`, `-keepaupaused`, `-originalsource`. It does **not** parse `/norestart`. So `/norestart` (which winget sends by default) reaches the BA as an unknown argument and our BA must implement it.
- FIX: BA implements `/norestart` (never reboot), `/promptrestart` is not needed. Exit codes: 0 success; 3010 success, restart needed; 1641 only if we initiated the restart (we never do); 1602 user cancelled; 1603 for any fatal error; document them in docs/for-it-departments.md. winget accepts extra non-zero success codes via InstallerSuccessCodes and ExpectedReturnCodes and WinGet 1.12 does not handle or suppress reboot (manifest spec, VERIFIED).
- A reboot is only needed if a file is locked and RM could not close it; our package should never need one. Make the app's own files restart-free by ending the app in the helper first.

### R9. Per-machine scope, Apps entry, uninstall by a standard user, repair

- Spike: one Apps entry (MSI hidden by `ARPSYSTEMCOMPONENT`), one elevation. The hidden MSI keeps our own ARP record workaround only if still needed (the vpk template wrote its own record; with Burn the bundle writes the visible entry). Must re-check the record's size/icon fields (the apps record had a size that PjPack added, #49; Burn does not compute EstimatedSize from our MSI: set `Bundle` ARP properties and `ARPSIZE`-like value by hand; UNVERIFIED how, check `Bundle/@...` ARP attributes in the v7 schema).
- Standard user uninstalling from Settings: the cached bundle runs with a requireAdministrator manifest, so Windows asks for administrator credentials (same as an MSI). INFERENCE; test in the VM with a standard user account.
- Repair: `-repair` runs the BA with action Repair. With `Cache="remove"` see R1.
- v7 dual-purpose packages are not relevant (we are per-machine only); do not use `Scope="perUserOrMachine"` and force `-permachine` semantics: keep `Scope="perMachine"` explicit.
- The Package Cache entry also holds 145 MB per installed version: an upgrade removes the old bundle's cache after success (INFERENCE; verify disk use after two upgrades).

### R10. Related-bundle upgrade, UpgradeCode strategy, downgrade blocking

- Burn detects related bundles by the bundle UpgradeCode; the engine reports them to the BA via `OnDetectRelatedBundle` with operation Upgrade/Downgrade/Addon/Patch; upgrades run the old bundle's uninstall at the end of the chain (search summaries of WiX docs and PR #140, PARTLY VERIFIED). For a custom BA **we** decide to block a downgrade (the engine only reports it). FIX: in `OnDetectRelatedBundle`, if operation is Downgrade, show "A newer version is already installed" and quit with a clear exit code (e.g. 1638 = ERROR_PRODUCT_VERSION, same as MSI "another version installed"; our choice).
- A related bundle that is registered but missing from the package cache is skipped silently (WIP "Handling of related bundles missing from cache", VERIFIED text of design). Known trap: the same per-user bundle found in both the 32-bit and 64-bit registry hives causes a failing second pass. Our bundle is per-machine x64, so only 64-bit hive. Risk: if we use `Cache="remove"` on the MSI and the user later deletes C:\ProgramData\Package Cache, the bundle disappears from the upgrade path and the next bundle installs *beside* it with a second MSI. FIX: the MSI major upgrade (same MSI UpgradeCode) still removes the older MSI, so the app still upgrades; the leftover is only the stale Apps entry. Test it.
- Never reuse the vpk MSI UpgradeCode for the bundle. One UpgradeCode for the **bundle** (new GUID, never change), one for the **MSI** (keeping the existing vpk code, which our uninstall code path and packaging doc name, lets the new MSI replace the earlier vpk MSIs). Decide once; never change either code later.
- Version: Burn compares versions as 4-part numbers; the engine has a SemVer proposal (WIP 6210, text VERIFIED; the release that shipped it is UNVERIFIED, WixToolset.Versioning 7.0.0 lists SemVer support). Our pre-release label ("0.8.0-beta") must stay out of the bundle/MSI version, as already done for the MSI (Directory.Build.props, read locally). Use `0.9.0.0` style and keep the label in the BA text.
- MSI downgrade and same-version handling: keep MSI `MajorUpgrade` with `AllowSameVersionUpgrades="yes"` only if rebuilds with the same version must replace each other; otherwise bump the build number per CI run (our test builds already use 0.9.99 and 0.9.1xx numbering).

### R11. Silent and passive switches

- Burn: `/quiet` (also `/q`, `/s`, `/silent`), `/passive`, `/log <file>`, `/uninstall`, `/repair`, `/layout [dir]` (VERIFIED in core.cpp). The MSI itself, extracted by `/layout`, uses `/qn`. `/quiet` runs **as the calling user**: if not elevated and quiet, Burn can not show UAC and fails (INFERENCE); Intune/SCCM/winget run as SYSTEM or elevate, and the spike confirmed `/quiet` as SYSTEM works after the real-hwnd fix.
- FIX: document one-liners in docs/for-it-departments.md: `PuddleJumper-Setup-x.y.z.exe /quiet /norestart /log C:\Windows\Temp\pj.log` and uninstall `... /uninstall /quiet`. Tests: SYSTEM via PsExec/scheduled task, a standard user (expect elevation error exit code, not a hang), no desktop (service session 0) with `/quiet` (must not touch the UI thread; the spike's hwnd fix covers it; keep a regression test).
- Burn logging default location is %TEMP% of the user running it (UNVERIFIED in v7; check after a run). The bundle log also lists MSI sub-logs; point `/log` at a folder for IT.

### R12. winget

- winget manifest `InstallerType: burn` is valid; winget-cli source gives Burn the same default switches as MSI: Silent `/quiet /norestart`, SilentWithProgress `/passive /norestart`, Log `/log "<LOGPATH>"`, InstallLocation `TARGETDIR="<INSTALLPATH>"` (winget-cli ManifestCommon.cpp, master, read 2026-12-08, VERIFIED). Burn is grouped with exe-type for compatibility, writes an ARP entry, uses a product code, supports ARP version ranges. Manifest schema version is 1.12.0 (Microsoft Learn, updated 2026-09-15, VERIFIED).
- Consequences: (a) our BA must accept `/quiet /norestart` and `/passive /norestart` and `/log <file>` exactly (R8, R11); (b) `TARGETDIR=` is not passed unless the user asks; ignore or map it to nothing; (c) set `InstallerSwitches` explicitly in the manifest anyway; (d) `ElevationRequirement: elevatesSelf` or `elevationRequired` (verified field list); (e) put `ProductCode` (the bundle ID shown in the Apps registry key) and `AppsAndFeaturesEntries` (DisplayName "Puddle Jumper", Publisher "SGC Labs", DisplayVersion equal to what the bundle writes, UpgradeCode = bundle UpgradeCode) so `winget upgrade` correlates; wrong correlation yields "installation technology does not match" (Authoring.md via search summary; PARTLY VERIFIED). PackageName and Publisher must match the Apps entry (manifest doc, VERIFIED).
- UNVERIFIED: the exact registry key and DisplayVersion a v7 bundle writes. Check in the VM after install, then write the manifest from that. Also unverified: how winget's submission pipeline treats an unsigned burn exe and its VirusTotal/Defender checks; sign first (R17).
- Test with a local manifest (`winget install --manifest`) in the VM before submission, including `winget upgrade` from the previous version and `winget uninstall`.

### R13. Intune and Group Policy (MSI-only path)

- Companies want a plain MSI. Burn: `setup.exe /layout <folder>` copies the bundle and its packages into a folder (command exists in core.cpp, VERIFIED); `wix burn extract` extracts attached containers in v4+ (a v4 change note, PARTLY VERIFIED). UNVERIFIED which one yields a loose MSI for a bundle whose MSI is *attached* (I could not read the page); test both.
- FIX: also attach the same MSI as a **separate release asset** (MSI built by WiX is the same file that goes in the bundle, one build, two outputs). Then IT uses the MSI directly (`msiexec /i PuddleJumper.msi /qn`), Group Policy "Assign" works only with MSI, and the bundle is for people. The MSI must work alone: the hidden-ARP MSI used alone shows the MSI entry, so `ARPSYSTEMCOMPONENT` must be conditional on being installed by the bundle (a property the bundle sets, for example `PJ_BUNDLED=1`; the MSI hides its own entry only then). This is a real design trap: as spiked, a lone MSI would have no visible Apps entry.
- Put the standalone MSI in the SignPath request (msi-file is supported, R17), and give hashes in the release notes (tools\Get-ReleaseSums.ps1 exists).

### R14. Localisation

- Bundle strings (ARP name, license) go through WiX localisation (.wxl, culture); BA UI strings are ours. The audience is en-AU; the repo sets `NeutralLanguage en-AU` and ships only English resources (`SatelliteResourceLanguages=en`). FIX: keep BA text in one resource file now, English only, no hard-coded strings in code, so later languages are one file each; do not add `bal:` localisation machinery. WiX localisation details UNVERIFIED (docs unreadable); not blocking.

### R15. Logging

- `-l/-log/-xlog <path>`: `-xlog` is verbose + extra debug (VERIFIED in core.cpp). The BA should write its own events into the Burn log through `Engine.Log` (Mba.Core API; INFERENCE) so one file has everything. Add the log path to our support report (the apps already have a support log feature: SupportLog.cs, read locally). Redact usernames per the personal-data rules (the pre-commit hook blocks such strings in code, not logs).

### R16. CI on GitHub Actions

- Runner has WiX 3.14.1 only (VERIFIED). Steps: `dotnet tool install --global wix --version 7.0.1` (or a local tool manifest committed to the repo: `dotnet new tool-manifest`, `dotnet tool install wix --version 7.0.1`, then `dotnet tool restore`; pinned and reproducible), `wix extension add -g WixToolset.BootstrapperApplications.wixext/7.0.1` and `WixToolset.Util.wixext/7.0.1` (or reference the extensions as NuGet PackageReferences in an SDK-style .wixproj, which restores them automatically), accept the EULA in the project (`<AcceptEula>wix7</AcceptEula>`) or `wix build -acceptEula wix7` (VERIFIED).
- Repo rule: actions pinned to full commit SHAs, no secrets in build, a failed run wastes time and shows nothing a local run would not (the push gate in `docs/review-checklist.md`). FIX: the package versions pinned in a lock file (`packages.lock.json` via `RestorePackagesWithLockFile`), local run of the exact CI steps on the dev PC first (Windows 11 host, same tool version), only then push. One workflow job builds BA -> MSI -> bundle -> extracts engine; signing is a separate job (R17).
- Cache nothing; the WiX tool install takes seconds. `-nohardlinks` (new in 7.0.1) is needed only if the build output is on a filesystem that does not allow hard links; not on runners.
- A second job runs the spike's silent install in a Windows container? No: Burn with UI cannot be tested in a container. Keep the VM test as the gate.

### R17. Signing with SignPath Foundation or Azure Artifact Signing

- WiX signing procedure is two-step: `wix burn detach bundle.exe -engine engine.exe`; sign engine.exe; `wix burn reattach bundle.exe -engine engine.exe -o signed-bundle.exe`; sign the whole bundle (docs.firegiant.com/wix/tools/signing/, VERIFIED). The engine must be signed so the cached copy used for repair/uninstall shows the publisher in the UAC prompt. The `SignBundle` MSBuild target runs only when the bundle is compressed (attached containers), WiX issue #8966 (VERIFIED, blog 293).
- SignPath supports `pe-file`, `msi-file` (deep-sign) and many more, but its artifact configuration reference names no WiX/Burn element (docs.signpath.io/artifact-configuration/reference, VERIFIED). The bundle .exe is a PE, so `pe-file` can sign it; the detach/reattach order means **two signing requests per release** (engine, then bundle), each needing manual approval ("every release requires manual signing approval", SignPath Foundation terms, VERIFIED). No SignPath documentation found for this exact flow (UNVERIFIED that it works; ask SignPath before building around it).
- SignPath Foundation conditions that touch this design (signpath.org/terms, VERIFIED): signed code must come from our own source; unsigned upstream binaries may be included in a signed installer; a modified upstream build may be signed only under conditions. The Burn engine stub (`burn.exe` from the WiX package) is an upstream binary that we would be signing ourselves, unmodified. Whether SignPath accepts that is UNVERIFIED: ask in the application. Also: all components under an OSI-approved licence, no proprietary components: the WiX *binaries* are under the OSMF EULA, though the source is MS-RL; they are build tools and the burn stub is a payload, so this needs one sentence to SignPath. Product name/version metadata must be enforced for signed binaries: set `<Product>` and the file version on BA exe and burn stub is not possible for burn.exe (we do not build it). UNVERIFIED consequence.
- Azure Artifact Signing: public-trust certificates are available only to organisations in the USA, Canada, EU, UK and individuals in the USA and Canada; an individual elsewhere is not eligible without a registered entity (Microsoft quickstart and Q&A, June 2026 answers, PARTLY VERIFIED). So SignPath is the practical route unless an entity exists. Another agent's report (signing.md) may cover this in depth.
- Mitigation if SignPath refuses the burn stub: Keep Burn out of the signed set by signing only what we build (BA, app, helper, launcher, MSI) and leave the engine and bundle as WiX produced? No: the engine and bundle are what users download; an unsigned bundle defeats the purpose. Alternative: build the engine ourselves from source (MS-RL, wixtoolset/wix repo, C++ with the WiX build system): high cost, rejected unless SignPath blocks.
- Antivirus: the 10/73 hits that led to this change were Velopack's stub. Burn's `burn.exe` is widely used and also unsigned upstream; mbanative.dll is signed by FireGiant (spike). Defender was clean in the spike. VirusTotal of the WiX burn stub and of the self-contained .NET BA is UNVERIFIED until we run it; test builds stay off VirusTotal, so check the *release candidate* only, after signing. Expected risk: ML engines (Elastic, SentinelOne, CrowdStrike, Bkav) flag unsigned Go and .NET single-file binaries (they flagged our own Go launcher). Reduce by signing and by publishing hashes; report false positives to vendors after release.

### R18. Reproducible builds

- Windows Installer adds random package-code GUIDs and timestamps; a request for reproducible MSI/WiX output is open and "up for grabs" (wixtoolset/issues #8978, WiX online meeting 293, VERIFIED). So bit-for-bit identical MSI/bundle output should be assumed impossible.
- FIX: our reproducibility rule applies to what we compile: the .NET and Go binaries (Deterministic=true and ContinuousIntegrationBuild already in Directory.Build.props; PathMap `/_/`, read locally). Pin every ID in the .wxs (Bundle Id, UpgradeCode, component GUIDs derived from paths, fixed package code if possible via `SummaryInformation`? UNVERIFIED), embed the build commit in the About text, and publish SHA-256 of the app binaries inside the MSI (rebuildable) and of the final files. Do not promise a reproducible installer.

### R19. Extra engineering traps found in the research

- **No .NET popup**: only for framework-dependent BAs (R2); self-contained removes it. Still set `DOTNET_DISABLE_GUI_ERRORS=1` for the BA process through `app.manifest`? Not possible; skip.
- **UI thread rule** (from the spike): do not mark Main `[STAThread]` (RPC_E_CHANGED_MODE); WPF on its own STA thread; the BA must have a real hwnd before `Apply` (spike). Keep both as automated tests (a test that starts the BA with `/quiet` as SYSTEM).
- **Burn engine stub unsigned upstream**: see R17.
- **The WinExe BA and the cleanup-after-quit WIP**: if the BA fails to start (for example Defender blocks it), Burn leaves a Package Cache entry and ARP entry only if the bundle registered; WIP 6297 is the fix proposal (status UNVERIFIED). FIX: BA exit code on any startup failure; test by killing the BA at start.
- **EULA/fee**: no fee at our revenue; acceptance recorded in the .wixproj; add a README line "WiX v7 is used under the OSMF EULA v1.1, no revenue". Licence compatibility with GPL: WiX is a build tool; the Burn stub and mbanative.dll are redistributed in the bundle: their licence (MS-RL for source; binary terms under the EULA) must be listed in THIRD-PARTY-NOTICES.md. UNVERIFIED the exact redistribution wording; read the EULA page once.
- **Size on the download page**: 152 MB setup vs 96 MB MSI. With net48 BA: about 96 MB + a few MB (INFERENCE).
- **Windows 10 1809 LTSC** (and 1607): no .NET Framework 4.8 inbox; ignore (out of our support set).

## 2. Recommended decisions (concrete)

1. Build: WiX 7.0.1 SDK-style projects (.wixproj for MSI and bundle), pinned by `dotnet tool` manifest and `packages.lock.json`, EULA accepted in the project.
2. BA: spike a **net48** WinExe WPF BA this week (brand dictionaries shared by link). Keep the .NET 10 self-contained BA as the fallback. Pick by two numbers: time to first window on Windows 11 (target under 2 s) and setup size (target under about 105 MB). If the choice is "everything .NET 10", apply `EnableCompressionInSingleFile=false`, R2R, `Cache="remove"` anyway.
3. MSI: same MSI is a release asset and in the bundle; ARP hiding conditional on bundle install; keep the existing helper custom action.
4. BA behaviour: implements /quiet /passive /norestart /log, exit codes, downgrade block, `OnExecuteFilesInUse`, accessibility checklist.
5. x64 only; document Windows 11 on Arm via emulation; no Windows 10 on Arm.
6. Signing: ask SignPath now about (a) the Burn two-step, (b) signing the unmodified upstream burn stub, (c) the WiX binary licence. Plan two signing requests per release.
7. winget: write the manifest from the VM's actual ARP values, test locally with `winget install --manifest`.

## 3. VM test list (all must pass before 0.9.0 ships the installer)

1. Fresh Windows 10 22H2 Home (no .NET): first window time, size on disk, Package Cache size.
2. Windows 11 25H2: same, with Defender on, cold start.
3. Upgrade from the previous vpk MSI (dev PC) and from a previous bundle; app open, service running; quiet and interactive.
4. Downgrade attempt; repair; uninstall by a standard user from Settings; uninstall `/quiet` as SYSTEM.
5. `Cache="remove"` repair, upgrade and uninstall results.
6. Narrator + keyboard-only + high contrast + 100-225 percent scale.
7. `/layout` and the standalone MSI via `msiexec /i /qn` and via a Group Policy-like SYSTEM run; Apps entry present when the MSI is alone.
8. winget local manifest install, upgrade, uninstall.
9. Windows 11 Arm64 (emulation) smoke test, if hardware or a VM is available.

## 4. Not verified, to read or ask

- Exact `-layout` result for an attached MSI (loose MSI or not).
- The exact registry key and values of a v7 bundle ARP entry; Burn default log location.
- Whether SignPath will sign Burn's stub and handle the two-step flow.
- Repair behaviour with `Cache="remove"`.
- Size and first-start numbers of a net48 BA.
- Whether crossgen2 restores without extra setup on the runner.
- The release that shipped Burn SemVer, and whether WIP 6297 (cleanup after quit) shipped.
- Defender/VirusTotal results of the bundle and BA once signed.

## 5. Sources (read 2026-12-08)

- https://github.com/wixtoolset/wix/releases
- https://docs.firegiant.com/wix/whatsnew/releasenotes/
- https://www.firegiant.com/blog/2026/2/6/wix-v700-rc1-is-here/
- https://docs.firegiant.com/wix/osmf/
- https://docs.firegiant.com/wix/whatsnew/oopbas/
- https://docs.firegiant.com/wix/whatsnew/faqs/
- https://docs.firegiant.com/wix/schema/wxs/msipackage/
- https://docs.firegiant.com/wix/api/wixtoolsetmbacore/bootstrapper_cache_type/
- https://docs.firegiant.com/wix/tools/signing/
- https://docs.firegiant.com/wix/development/wips/6297-cleanup-bundle-after-quit/
- https://docs.firegiant.com/wix/development/wips/4991-handling-of-related-bundles-missing-from-cache/
- https://docs.firegiant.com/wix/development/wips/6210-burn-engine-semantic-versioning/
- https://github.com/wixtoolset/issues/issues/7916
- https://github.com/wixtoolset/issues/issues/8654
- https://www.firegiant.com/blog/2025/3/19/wix-online-meeting-293-highlights/
- https://raw.githubusercontent.com/wixtoolset/wix/main/src/burn/engine/core.cpp, engine.cpp, apply.cpp, cache.cpp
- https://www.nuget.org/packages/wix/7.0.1 ; https://www.nuget.org/packages/WixToolset.BootstrapperApplicationApi/7.0.1 ; https://www.nuget.org/packages/WPF-UI
- https://learn.microsoft.com/en-us/dotnet/core/deploying/trimming/incompatibilities
- https://learn.microsoft.com/en-us/dotnet/desktop/wpf/whats-new/net100
- https://learn.microsoft.com/en-us/dotnet/core/deploying/single-file/overview
- https://learn.microsoft.com/en-us/dotnet/core/deploying/ready-to-run
- https://learn.microsoft.com/en-us/dotnet/framework/migration-guide/versions-and-dependencies
- https://github.com/dotnet/core/blob/main/release-notes/10.0/supported-os.md
- https://dotnet.microsoft.com/en-us/download/dotnet/10.0
- https://learn.microsoft.com/en-us/windows/arm/apps-on-arm-x86-emulation
- https://learn.microsoft.com/en-us/windows/package-manager/package/manifest
- https://github.com/microsoft/winget-pkgs/blob/master/doc/manifest/schema/1.12.0/installer.md
- https://raw.githubusercontent.com/microsoft/winget-cli/master/src/AppInstallerCommonCore/Manifest/ManifestCommon.cpp
- https://docs.signpath.io/artifact-configuration/reference ; https://signpath.org/terms
- https://github.com/actions/runner-images/blob/main/images/windows/Windows2025-Readme.md
- Windows 10 ESU extension (press): bleepingcomputer.com, tomshardware.com (not Microsoft's own page)
- Azure Artifact Signing geography: learn.microsoft.com/azure/artifact-signing/quickstart and Microsoft Q&A threads (search summary)
