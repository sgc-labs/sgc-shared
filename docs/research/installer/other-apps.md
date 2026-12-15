<!-- SPDX-License-Identifier: GPL-3.0-or-later
     Copyright (C) 2026 SGC Labs contributors -->

# What other apps do for installers (read 2026-12-08)

Method: GitHub API (gh api) for release assets and sizes, raw repo files for installer source, HTTP HEAD on vendor download URLs for sizes (nothing downloaded), vendor docs via fetch. Anything I could not check is marked UNVERIFIED. Signing status was NOT checked on the binaries (no downloads), except where a repo shows the signing config.

## 1. Survey table

| App | Installer tech | MSI for IT? | Size (read 8 Dec 2026) | Scope | Updater | Evidence |
|---|---|---|---|---|---|---|
| PowerToys 0.102.3290 | WiX 5.0.2 Burn bundle, stock WixStandardBootstrapperApplication with its own RTF theme file + a native C++ BAFunctions DLL (SilentFilesInUseBA). MSI is chained inside | MSI inside the bundle; GPO templates zip | x64 setup 304,273,568 B; user setup 304,233,344 B | Two separate bundles: PowerToysSetup (machine) and PowerToysUserSetup (user) | In-app | api.github.com/repos/microsoft/PowerToys/releases/latest; installer/PowerToysSetupVNext/PowerToys.wxs (raw) |
| .NET SDK/runtime | Windows Installer "executable" with /install /quiet /norestart /repair /uninstall (Burn bundle behaviour; the doc does not name WiX, so tech is UNVERIFIED) | exe is the product; winget + zip too | not read | Machine, admin | Microsoft Update; new "dotnetup" for user-level installs | learn.microsoft.com/dotnet/core/install/windows (page dated 2026-12-04) |
| Visual Studio | Small bootstrapper vs_community.exe 5,998,272 B (HEAD) that downloads and runs the Visual Studio Installer (custom UI). Docs say ~1 MB, real file is ~6 MB | layouts for offline; winget with --override | 5.99 MB stub | Machine, admin | The VS Installer itself | learn.microsoft.com/visualstudio/install/use-command-line-parameters-to-install-visual-studio (2026-10-08); aka.ms/vs/stable/vs_community.exe HEAD |
| Paint.NET 5.2 | Own installer (not an off-the-shelf one; UNVERIFIED which tech) plus a separate winmsi zip | Yes: paint.net.5.2.winmsi.x64.zip 141,287,862 B | install x64 zip 90,255,586 B; web stub zip 1,132,139 B | UNVERIFIED | In-app | gh api repos/paintdotnet/release |
| ShareX 22.5.0 | Inno Setup (ShareX.Setup/InnoSetup/ShareX-setup.iss), PrivilegesRequired=none (asks user/admin) | No MSI in release | setup 168,213,936 B | user or machine | In-app | gh api; iss file |
| Files app 4.4 | MSIX: Store + sideload workflows (cd-store-stable, cd-sideload-stable). The GitHub release has NO assets | MSIX only | n/a | per-user MSIX | Store / App Installer | .github/workflows listing |
| Flow Launcher 2.1.4 | Squirrel.Windows 1.9.0, releasify with --no-msi (Scripts/post_build.ps1) | No | Setup.exe 101,789,184 B | per-user | Squirrel (RELEASES + nupkg) | gh api; raw post_build.ps1 |
| Bitwarden 2026.11.0 | electron-builder: nsis-web (installer stub 734,264 B downloads a 146 MB nsis.7z), portable, appx. perMachine=false, oneClick=false, signs with publisherName Bitwarden Inc. | No MSI asset | stub 0.7 MB; portable 361 MB; appx 209 MB | per-user | electron-updater | desktop-v2026.11.0 release; apps/desktop/electron-builder.json |
| Signal Desktop | electron-builder NSIS, signed (certificateSubjectName Signal Messenger, LLC), generic provider updates.signal.org | No (UNVERIFIED in release assets, repo tag had no assets) | not read | UNVERIFIED | in-app | package.json lines 472-500 |
| Tor Browser 16.0.3 | No installer: portable self-extracting exe tor-browser-windows-x86_64-portable-16.0.3.exe, 121 MB, with .asc PGP signature, plus .mar incremental updates | No | 121 MB | extract anywhere | MAR incremental | dist.torproject.org/torbrowser/16.0.3/ |
| Mullvad VPN 2026.7-beta1 | NSIS (dist-assets/windows/installer.nsh, installersidebar.bmp) plus a Rust "installer-downloader" app; PGP .asc for every file | No MSI asset | x64 143,631,000 B; universal exe 281,199,576 B | machine | in-app upgrade view | gh api; repo tree |
| Proton VPN 5.1.10 | Inno Setup (Setup/SetupBase.iss: WizardStyle=modern, custom Pascal pages, own bmp images, signtool Sectigo) | No | x64 135,335,720 B | machine | in-app | gh api; raw SetupBase.iss |
| NordVPN | Stub NordVPNSetup.exe 1,752,408 B (downloads the app). Tech UNVERIFIED | UNVERIFIED | 1.75 MB stub | UNVERIFIED | in-app | HEAD downloads.nordcdn.com |
| ExpressVPN 12.105.0.x | Single exe 121,103,608 B. Tech UNVERIFIED | UNVERIFIED | 121 MB | UNVERIFIED | in-app | HEAD |
| Discord | Squirrel-style per-user (Update.exe, app-x folders under AppData Local; anecdotal from forums). Setup 163,664,824 B (HEAD, build 1.0.9271) | No | 163 MB | per-user | Squirrel-style | HEAD; forum posts only, so tech UNVERIFIED |
| Spotify | Stub SpotifySetup.exe 1,037,800 B | Store version exists (UNVERIFIED) | 1 MB stub | per-user (UNVERIFIED) | in-app | HEAD |
| Steam | SteamSetup.exe 2,380,800 B (stub, NSIS in my memory, UNVERIFIED) | No | 2.4 MB | machine | Steam client | HEAD |
| VS Code 1.149.0 | Inno Setup per the VS Code doc ("VS Code uses Inno Setup"). Two exes: VSCodeUserSetup-x64 283,018,928 B (no admin, recommended) and VSCodeSetup-x64 283,017,784 B (system, admin); ZIP. Doc does not mention an MSI | Enterprise guidance via system installer | 283 MB | user (recommended) or machine | in-app (user), elevation needed for system | code.visualstudio.com/docs/setup/windows; HEAD update.code.visualstudio.com |
| Notepad++ 8.9.9.x | NSIS (PowerEditor/installer/nppSetup.nsi, MUI wizard bitmap) + WiX MSI (installer/msi/nppInstall.wixproj). Every file has a .sig | Yes: Installer.x64.msi 7,933,952 B | exe 7,048,536 B | machine | WinGUp | gh api; tree |
| 7-Zip 26.06 | Own small installers + .msi: 7z2606-x64.exe 1,659,704 B, 7z2606-x64.msi 2,003,456 B | Yes, listed on download page as alternative MSI | 1.7 / 2.0 MB | machine | none | gh api ip7z/7zip; 7-zip.org/download.html |
| Docker Desktop | Docker Desktop Installer.exe 605,010,864 B (HEAD); `install --user` per-user (default and recommended) or all-users; docs mention MSI only for MDM context | Docs page shows no MSI download | 605 MB | per-user default | in-app | docs.docker.com/desktop/setup/install/windows-install/ ; HEAD |
| Cloudflare WARP 2026.9.4083.0 | The "ga" download is an MSI: Cloudflare_WARP_2026.9.4083.0.msi 68,591,616 B | Yes (MSI is the download) | 68.6 MB | machine | in-client | HEAD downloads.cloudflareclient.com |
| Brave | Online stub BraveBrowserSetup.exe 1,276,768 B; offline brave_installer-x64.exe 170,040,912 B. No official MSI found (forum reports only) | No official MSI found | 1.3 MB stub / 170 MB | per-user by default per forums (UNVERIFIED) | Brave updater | HEAD; WebSearch forum results |
| Obsidian 1.15.1 | Obsidian-1.15.1.exe 339,406,872 B. Tech UNVERIFIED (electron app, release repo has no installer source) | no | 339 MB | UNVERIFIED | in-app asar | gh api |
| Malwarebytes | Stub MBSetup.exe 2,907,216 B; business MSI page returned 403, so MSI claim UNVERIFIED | UNVERIFIED | 2.9 MB stub | machine | in-app | HEAD |
| Wireshark | Both exe 98,577,584 B and msi 88,768,512 B exist on wireshark.org/download/win64 (HEAD of the latest links). User guide: silent install with /S, signed by Wireshark Foundation. The exe tech is UNVERIFIED (guide does not name it) | Yes | 98.6 / 88.8 MB | machine | none | HEAD; wsug page |
| OBS Studio 33.0.3 | Installer exe 193,809,816 B. I found no .iss/.nsi in the public repo tree, so tech is UNVERIFIED | no | 194 MB | machine | in-app | gh api |
| Lively Wallpaper 2.2.1.x | Inno Setup (src/installer/Script.iss, Script_x64.iss); setup 218,063,717 B; repo now lively-community/lively | no | 218 MB | UNVERIFIED | Store + in-app | tree; releases |
| Ryujinx | Portable archives, no installer (UNVERIFIED: original repo returns HTTP 451, project moved to git.ryujinx.app) | no | n/a | n/a | n/a | gh api 451 |
| Rufus 4.16 | No installer: single portable exe 1,985,016 B with .sig | no | 1.9 MB | n/a | check-for-update | gh api |
| Windows Terminal 1.25.3131.0 (stable) | MSIX bundle 23.8 MB, plus portable zips; Group Policy templates zip | MSIX only | 24 MB | per-user MSIX | Store / winget | gh api |

Smaller managed-BA project data points are in section 2.

## 2. Custom managed (WPF) WiX Burn bootstrapper applications in the wild

Searched GitHub code search (BootstrapperApplicationApi, ManagedBootstrapperApplication.Run). Real, current examples:

1. DS4Windows (hbashton/DS4Windows, 424 stars, pushed 2026-10-15). WiX 5 Burn bundle with custom WPF UI. BA project installer/DS4Windows.Bootstrapper: net8.0-windows, UseWPF, SelfContained, PublishSingleFile, WixToolset.BootstrapperApplicationApi 5.0.2, Main calls ManagedBootstrapperApplication.Run(new InstallerApplication()), writes a failure log to temp if it throws. Bundle chains a managed MSI plus ExePackages and optional packages. Release asset DS4Windows_5.0.12.0_Setup_x64.exe = 201,063,659 B. README documents: detach and sign the engine then reattach then sign the bundle (two-step), signing fail-closed on stable releases, Burn restore point creation can block forever when System Protection/WMI is unhealthy so they set DisableSystemRestore="yes", one transaction ID shared across Burn and helper logs, bundle version scheme so a CI build never blocks a later release.
2. Salvo / StartupGroups (beelzer/startup-groups, pushed 2026-12-07). ROADMAP.md is a written post-mortem and the closest match to our plan: self-contained WPF net10.0-windows BA with WPF-UI Fluent, Mica, dark/light following Windows, four to five screens; bundle ~208 MB with ~400 runtime DLLs hand-listed as payloads; MSI kept for IT. Battle scars recorded: (a) because Burn calls BA Run on its own thread they use Dispatcher.Run, not Application.Run, so OnStartup never fires and theme must be applied by hand (ApplicationThemeManager.ApplySystemTheme) -> matches our "WPF runs on its own STA thread" spike; (b) type name clashes (StartupEventArgs, ErrorEventArgs) with WPF/System.IO, fixed with using aliases; (c) WiX 5 renamed the extension to WixToolset.BootstrapperApplications.wixext and the old id is "damaged"; (d) bal host wrapper element removed in WiX 5, SourceFile goes on BootstrapperApplication; (e) DisplayInternalUI removed; (f) payload globbing not in 5.0.2 so they generate a PayloadGroup from the publish folder; (g) elevated MSI cannot write per-user data, so the BA (unelevated) writes first-run settings after ApplyComplete; (h) detect/plan race solved with a small lock state machine. They also considered and rejected: MSIX (needs a trusted cert), ClickOnce (fixed UI), Inno/NSIS (no deltas), themed WixStdBA (cannot do Fluent/Mica/dark following).
3. EyeDropper (gachris/EyeDropper, 4 stars, pushed 2025-07): MVVM WPF BA host split into Core/Host/UI projects; shows the pattern, but the release installer Setup.EyeDropper.exe is only 5.9 MB, so it uses framework-dependent or other settings (details UNVERIFIED).
4. Reference code: wixtoolset/wix src/test/burn/WixToolset.WixBA, oleg-shilo/wixsharp samples, rsmart8452/Wix4BurnTutorial (tutorial base used in WiX issue 9295).

Official WiX issue tracker lessons (read via gh api, dates are last update):
- #9295 (closed 2026-05-20, WiX 7.0.0): the BA exe extracted to TEMP/<guid>/.ba is NOT signed by signing the bundle; AppLocker customers complained. WiX maintainer: BAs are now their own processes and do not inherit the bundle signature, sign them before building the bundle; WiX never signs payloads. Sign engine+UX container via the bundle step so UAC shows the publisher.
- #8654 (closed 2026-03): an out-of-proc .NET 8 BA started before its prerequisite runtime was installed and showed the .NET download popup. Irrelevant to a self-contained BA (our spike matches: no .NET needed on Windows 10).
- #8758 / #8857 / #8856: COMException from BootstrapperApplicationRun on Windows 8.1 x86 / Framework 4.8 BAs; maintainers want a repro. Not relevant to win-x64 self-contained BAs on Win 10+.

PowerToys is the big-name reference for a WiX Burn bundle but NOT a managed BA: stock WixStandardBootstrapperApplication with Theme rtfLicense, a custom RtfTheme.xml, LogoFile, SuppressRepair=yes, plus a C++ BAFunctions DLL for files-in-use. Its bundle checks Windows build >= 19041, detects older MSI-era installs by UpgradeCode with util:ProductSearch, installs WebView2 as ExePackage, and has two flavors (machine/user). Size 304 MB.

## 3. Patterns that repeat

1. Almost every consumer app that people trust is signed (Signal config, Bitwarden publisherName, Proton signtool, Wireshark docs, Notepad++ .sig files, Tor/Mullvad PGP .asc, Rufus .sig). Open-source apps without a commercial EV certificate still publish detached signatures.
2. IT gets an MSI as a separate, clearly named download in apps that serve companies (Notepad++, 7-Zip, WARP, Wireshark, Paint.NET) or inside the bundle (PowerToys, DS4Windows, StartupGroups). Consumer-only apps (Discord, Signal, Flow, Files, Bitwarden, Proton, ShareX, Lively) ship no MSI.
3. Per-user install is the beginner default where possible (VS Code recommended, Docker default, Bitwarden, Flow, Discord, ShareX asks). Per-machine is used when a service or driver is involved (Mullvad, Proton VPN, WARP, Wireshark). PJ runs a service, so machine scope is correct.
4. "Themed" almost never means a hand-drawn custom window. It means the stock engine with brand art: Inno WizardStyle=modern + custom bmps (Proton, VS Code), NSIS MUI sidebar bitmap (Mullvad, Notepad++), WixStdBA + RTF theme (PowerToys). True custom UI is the exception: Visual Studio Installer, Paint.NET, DS4Windows and Salvo (WPF).
5. Sizes: stubs that download (1-6 MB: Steam, Spotify, Brave, NordVPN, Malwarebytes, VS, Bitwarden 0.7 MB) vs offline 100-300 MB for .NET/Electron apps. Our 152 MB setup is in the normal band (DS4Windows 201, Salvo 208, PowerToys 304, ShareX 168, Flow 102, Proton 135, Mullvad 144, Wireshark 99).
6. Updaters are separate from the installer (in-app, Squirrel/Velopack, Store, MAR). Nobody relies on the installer UI to update. No one in the list needs upgrade from a dead beta.
7. Small tools skip installers (Rufus, Tor portable exe, Windows Terminal zip, Ryujinx).

## 4. Fit for PJ

- Our spike (Burn bundle + WPF BA, MSI inside, MSI available to IT) is the same architecture as DS4Windows (WiX 5, shipping since at least 2026, 424 stars) and Salvo (same stack as ours: net10, WPF-UI). It is not exotic.
- Alternative that needs far less work: stock WixStdBA + RTF theme (PowerToys). Cheaper and smaller, but cannot match our app's styles. The owner requires the themed .NET window, so the managed BA stands.
- To avoid repeat of the VirusTotal pain: sign BA exe, helper, Go launcher, sgc-snowflake.exe, MSI and the final bundle (engine detach/sign/reattach); add them all to SignPath policy before the first signed build (WiX issue 9295 and DS4Windows README).
- Reduce size: our BA is 58 MB of the 152 MB. Salvo hand-lists ~400 runtime files; DS4Windows uses PublishSingleFile+IncludeNativeLibrariesForSelfExtract. Both stay near 200 MB, so no one has solved this; accept it or trim.
- Ideas from DS4Windows worth copying: DisableSystemRestore="yes" on the Chain (restore-point hang), failure log written from Main if BA throws, bundle version scheme for CI builds, one correlation id in all logs.
- Ideas from Salvo: apply system theme by hand, write per-user first-run data from the unelevated BA after ApplyComplete, start Detect in background while the user reads the first screen, jump straight to progress for repair/uninstall actions, alias clashing types.

## 5. Version facts read today

- WiX latest release v7.0.1, 2026-10-26 (gh api repos/wixtoolset/wix/releases). v7.0.0 2026-04-06.
- Velopack latest 1.2.161, 2026-09-29 (gh api repos/velopack/velopack).
- Inno Setup latest release tag is-7_1_1 (2026-10-28) (gh api repos/jrsoftware/issrc/releases/latest); NSIS 3.13 (2026-09-27, SourceForge best_release).
- DS4Windows and Salvo target WiX 5.0.2 (older than our 7.0.1). PowerToys uses WixToolset.Sdk 5.0.2.

## 6. Not verified (explicit)

Installer technology for NordVPN, ExpressVPN, Discord, Spotify, Steam, Obsidian, Malwarebytes, OBS, Wireshark exe, Paint.NET, Brave, .NET installer; signing state of any binary I did not open; Tor "portable" extractor technology; Brave per-user default; existence of Malwarebytes MSI (support page blocked, 403); Ryujinx (repo blocked 451). Search result quality for closed-source apps was poor (forum posts only); a deeper check needs downloading the installers and inspecting them, which I did not do (needs owner OK). Antigravity was not used.
