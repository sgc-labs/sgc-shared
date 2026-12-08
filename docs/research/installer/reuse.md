# One installer system for Puddle Jumper, Chappa'ai and MALP (research, 8 Dec 2026)

Read 8 Dec 2026. Verified = I read it on that date at the URL given. UNVERIFIED = not confirmed; needs a spike. Nothing was installed, no account made, no EULA accepted, no repo changed. Antigravity was not used (not needed for this topic).

## 1. Verified facts (versions, rules)

| Fact | Source (read 8 Dec 2026) |
|---|---|
| WiX 7.0.1 released 2026-10-26 (7.0.0 on 2026-04-06; 6.0.2 on 2025-08-28). NuGet has 7.0.1 for WixToolset.Sdk, BootstrapperApplicationApi, BootstrapperApplications.wixext, Util.wixext, NetFx.wixext, wix. | https://api.github.com/repos/wixtoolset/wix/releases ; https://api.nuget.org/v3-flatcontainer/wixtoolset.sdk/index.json |
| v7 new: Payloads element, dual-purpose (per-user/per-machine) MSI in bundles, long paths, `-nohardlinks` (7.0.1), Heat removed, OSMF EULA v1.1 needs an explicit accept gesture. v5: Burn BAs run out of process (a BA is a WinExe that calls ManagedBootstrapperApplication.Run; OnCreate/OnDestroy callbacks). | https://docs.firegiant.com/wix/whatsnew/releasenotes/ ; https://docs.firegiant.com/wix/whatsnew/oopbas/ |
| OSMF fee: only for revenue-generating use with annual gross revenue >= US$10,000; no open-source exemption; says nothing about CI or about MSIs you make. Source stays MS-RL. | https://github.com/wixtoolset/wix/blob/master/OSMFEULA.txt |
| `OutputType` = Package, Module, Patch, PatchCreation, **Library**, Bundle. `.wixlib` via `WixLibrary` item or ProjectReference. `BindFiles=true` for libraries. WiX's own extensions (Util, Bal, NetFx, UI...) are built as Library wixprojs with BindFiles=true. | https://docs.firegiant.com/wix/tools/msbuild/ ; https://github.com/wixtoolset/wix/blob/master/src/ext/Util/wixlib/util.wixproj |
| wix.targets: a ProjectReference to a wixproj/csproj gives bind paths and `$(_Name_.TargetPath)` style defines. `Publish="true"` on a ProjectReference exists on master only: not in v7.0.1 or v6.0.2 tags (grep count 0). Do not rely on it. | https://github.com/wixtoolset/wix/blob/master/src/wix/WixToolset.Sdk/tools/wix.targets (tags v7.0.1, v6.0.2 read through gh api) |
| `wix build`: `-bv name=value` (bind variable), `-d` (preprocessor), `-lib`, `-loc`, `-ext`, `-arch`, `-bindpath`. `wix burn detach` / `reattach` for signing. | https://github.com/wixtoolset/web/blob/master/src/Docusaurus/docs/tools/wixexe.md |
| BundleCustomData writes custom data into the BA's data manifest (BootstrapperApplicationData.xml), with BundleAttributeDefinition/BundleElement children. Built-in Burn variables include WixBundleName, WixBundleManufacturer, WixBundleVersion, WixBundleElevated. | https://docs.firegiant.com/wix/schema/wxs/bundlecustomdata/ ; https://docs.firegiant.com/wix/tools/burn/builtin-variables/ |
| Bundle signing = detach engine, sign it, reattach, then sign whole bundle. MSIs/cabs inside a bundle need no own signature. | https://docs.firegiant.com/wix/tools/signing/ |
| **OPEN WiX bug**: after reattach, signing the whole bundle can break extraction (manifest hash of WixAttachedContainer wrong, error 0x80070002). Seen on SDK 6.0.1/6.0.2; milestone v8.0.0-rc.1; no maintainer fix. Not checked on 7.0.1. | https://github.com/wixtoolset/issues/issues/9336 |
| PowerToys ships a WiX 5 Burn bundle .exe (separate per-user and machine-wide builds, `/quiet /passive /layout`), installs from winget, MSI can be taken out with `wix burn extract`. A bundle .exe with MSI inside is a mainstream pattern. | https://microsoft.github.io/PowerToys/core/installer/ ; https://learn.microsoft.com/en-us/windows/powertoys/install |
| winget accepts MSI, WIX, BURN, EXE (silent flags), etc. | https://learn.microsoft.com/en-us/windows/package-manager/winget/ |
| Reusable workflows: private callers may call public (and allowed private) workflows; up to 10 levels, 50 unique per file; `env` does not propagate; billing and runner come from the CALLER; pin by SHA or tag; called workflow can only lower token permissions. | https://docs.github.com/en/actions/reference/workflows-and-actions/reusable-workflows |
| Latest actions today: checkout v7.0.1, setup-dotnet v6.1.0, upload-artifact v7.0.2, download-artifact v8.0.2 (PJ's build.yml already pins checkout 7.0.1, setup-dotnet 6.1.0, upload 7.0.2). Runner image: Windows Server 2025 with Visual Studio 2026 (20261129). | https://api.github.com/repos/actions/*/releases/latest ; https://api.github.com/repos/actions/runner-images/releases/latest |
| .NET 11.0.0 released 2026-11-10, STS, EOL 2028-11-14. .NET 10.0.15 LTS, EOL 2028-11-14 (same date). SDK 11.0.100 / 10.0.404. Both list Windows 10 only as LTSC/IoT editions (10-21h2-e-lts, 1809, 1607), not consumer Win10 22H2. | https://builds.dotnet.microsoft.com/dotnet/release-metadata/releases-index.json ; .../11.0/supported-os.json ; .../10.0/supported-os.json |
| SignPath Foundation free tier: OSI licence, no proprietary code, actively maintained, ALREADY released in the form to be signed, "verifiable reputation" for executables, sign your own projects only, product name = project name, MFA, EVERY release manually approved, publisher shows as "SignPath Foundation". SignPath artifact config has `pe-file`, `msi-file` (nests pe-files), `zip-file`, `directory`; no Burn element is documented. | https://signpath.org/terms.html ; https://docs.signpath.io/artifact-configuration/syntax |
| Azure Artifact Signing public trust: organisations in AU/NZ/EU/UK/US/CA/JP etc.; individuals only US and Canada. | https://learn.microsoft.com/azure/artifact-signing/quickstart (via search summary; confirm in portal) |

## 2. What exists today (read from the repos)

- **sgc-shared**: `src/Sgc.Core` (elevated pipe/helper code, `ElevatedUninstall`, `StartWithWindows`, `SettingsStore`), `src/Sgc.Shell` (WPF, `Design/Brand*.xaml`, `BrandTheme`, tray look, `ProgressWindow`), `src/Sgc.Launcher` (the Go elevated launcher), `src/Release.Publish.props` (self-contained, win-x64, single file, compressed, not trimmed, not R2R), `Elevated.manifest`, `templates/tray-app`, `tools/` (PGP check, personal-data check, board scripts), `tests/` (`check.ps1`, `Run-InContainer.ps1`, `Run-ElevatedTests.ps1`...). Nothing for installers yet.
- **Sharing mechanism**: each app has `lib/sgc-shared` as a git submodule (relative URL `../sgc-shared`) PLUS `tools/Sync-Shared.ps1`, which keeps byte-identical copies of ~16 files (global.json, check scripts, docs) and fails CI on drift.
- **PJ packaging** (`PuddleJumper/tools/PjPack`, 1784 lines C#): `Program` (pack/patch/inspect), `PackPlan` (PackFacts: PackId, Title, MainExe, HelperExe, UpgradeCode ... all PJ-specific constants), `ReleaseInspector` (reads MSI tables; many checks are Velopack-specific: vpk hooks, RustLaunchApplication, Update.exe), `WindowsInstallerTables` (msi.dll reader, generic), `UninstallRemoval` (adds a deferred no-impersonation custom action that runs the helper `--remove-for-uninstall` at complete removal), `AppsListSize`, `WindowsUpdatesCheck` (Win10 missing updates refusal), `InstallerArt` (+ Welcome/Readme/Conclusion txt). `tools/Get-ReleaseSums.ps1` (msiexec /a extraction, hash of six named programs, hard-coded list). Tests in `tests/PuddleJumper.App.Tests`: PjInstallerTests, PjUninstallRemovalTests, PjUpgradeSharingTests, PjWindowsUpdatesCheckTests. CI: `.github/workflows/build.yml` (build+test+personal-data check), `snowflake.yml`, `geoip-freshness.yml`. No release workflow yet. vpk is pinned in `.config/dotnet-tools.json` (1.2.161).
- Consequence: today's PjPack is mostly **patching an MSI after another tool made it** (remove 4 vpk hook rows, add 1 custom action, add ARPSIZE, add launch condition, swap pictures). With WiX these all become plain authoring in a .wxs. Most of PjPack's patching code is thrown away; only the read-only inspection survives, and that is the part worth sharing.
- MALP is an empty window (src/MALP.App only). Chappaai: PowerShell script moving to C# (src/Chappaai.App, .Elevated, .Tor). Both private; both have `lib/`.

## 3. Recommended structure (what lives where)

### sgc-shared (public): installer kit, one place
```
installer/
  Sgc.Setup.Ba/            WPF WinExe bootstrapper app (self-contained single file; NOT [STAThread] Main; own STA thread)
                           references Sgc.Shell Brand styles (light/dark/high contrast already there)
                           reads per-app values at run time (see below); never has app names in code
  wix/
    Sgc.Common.wxs / .wxi  shared Fragments + include files: ARP properties, ARPSYSTEMCOMPONENT on the MSI, major upgrade,
                           per-machine package defaults, Win10-updates launch condition, "run helper at complete removal" custom action,
                           ARPSIZE, Start menu shortcut, bundle skeleton (Bundle + BA + MsiPackage chain)
    Sgc.Setup.Library/     (optional) Library wixproj for the parts that need NO per-app value
  tools/Sgc.Release/       the inspector (generic core of ReleaseInspector + WindowsInstallerTables + sums writer)
  docs/installer.md        the design doc (what each app must supply)
.github/workflows/
  release-installer.yml    reusable (on: workflow_call): checkout app + submodules, setup-dotnet from global.json, publish app, build setup,
                           inspect, make SHA256SUMS, upload artifact, optional signing job
  ci-build.yml             (later) the shared build/test shell that build.yml in each app calls
templates/tray-app/        add Setup/ folder (app.wixproj + AppFacts)  so a new app gets its installer by copying a template
```
### Each app (PJ, Chappa'ai, MALP) supplies only
- `installer/App.wixproj` (WixToolset.Sdk/7.0.1) + `installer/app.wxs` (a few lines: Package Name/Manufacturer/UpgradeCode, Files harvest of its publish folder, the shared fragment refs).
- `installer/AppFacts.json` (or .props): product name, exe names, helper exe, hashes to list in sums, upgrade code, setup texts (welcome, what it does, finish), icon and the 2-3 pictures.
- Its own UpgradeCode (Package) and its own bundle `UpgradeCode` (see pitfalls), its own assets under `assets/`.
- A ~15 line `release.yml` that calls `sgc-labs/sgc-shared/.github/workflows/release-installer.yml@<sha>` with inputs (app name, sln, wixproj, facts path). Private callers calling a public workflow is allowed (verified), minutes bill to the caller.

### Why source-include before wixlib (the key design call)
- A .wixlib is compiled ahead of time. Preprocessor `$(var)` values from the app's project do NOT reach inside it; only bind-time variables (`!(wix.Name)`, `-bv`, WixVariable) and localization strings (`!(loc.X)`) are resolved at link/bind. So a library can carry fixed pieces but anything per-app (names, exe names, GUIDs) has to be a WixVariable/loc string. That is workable but harder to debug than text includes.
- Recommended: put the shared authoring in `.wxi` include files and `.wxs` Fragments inside sgc-shared and compile them INTO each app's wixproj (`<Compile Include="..\lib\sgc-shared\installer\wix\*.wxs" />`, `DefineConstants` from AppFacts). The submodule is already the way apps get sgc-shared, so no new fetch step and no copy drift. Keep a Library wixproj only for parts with zero per-app values, and only after a one-hour spike proves a wixproj-to-Library-wixproj ProjectReference builds on 7.0.1 (UNVERIFIED: the docs example is wixproj -> csproj; WiX's own extensions show Library output and the SDK has the `WixLibrary` item).
- Do NOT copy installer files with Sync-Shared. Sync-Shared exists for tooling files that must sit in the repo root (global.json, hooks). Installer sources should be read from `lib/sgc-shared` in place.

### The shared BA: per-app text, pictures, brand
- Per-app short strings: Burn `Variable` elements (`SgcAppName`, `SgcTagline`, `SgcFinishText`, `SgcProductUrl`) set in app.wxs; BA reads them with the engine's variable calls. Simple, and the same mechanism as WixBundleName.
- Per-app structured data (list of what the app does, support link, licence text): `BundleCustomData` -> BootstrapperApplicationData.xml (verified element; exact managed read API UNVERIFIED, spike).
- Per-app pictures and licence text: `Payload` files of the BootstrapperApplication, extracted next to the BA at run time (UNVERIFIED that the managed host exposes the path cleanly; the spike used sgc-shared brand styles, so test pictures the same day).
- Colours/fonts: the BA references `Sgc.Shell` Brand styles, so a style change reaches the apps and all three setups together. Per-app accent comes from a Variable (hex) read once.
- Localisation later: `.wxl` files per app, strings read via `!(loc.X)` / BA culture; skip now (English only today).

### What PJ builds first so the others reuse it with no rework
Build PJ's installer directly in the final shared shape, never as "PJ-only, extract later":
1. Create `sgc-shared/installer/` first and put the BA and the common wxs there from the first commit; PJ only supplies facts. (This is the point that stops double work: the spike's BA lives in a PJ-flavoured spot today.)
2. Make ALL names data (AppFacts), including pictures. Rule: grep for "Puddle" in sgc-shared/installer must find nothing.
3. Prove the parameterisation on day one with a **dummy second app**: add a `SgcSample` installer in the tray-app template and build it in sgc-shared's own CI. If the dummy builds, Chappa'ai and MALP will. Cost: a few hours; saves the rework.
4. Port the inspector to `tools/Sgc.Release` with PJ's checks expressed as facts, not constants (see next section).
5. Reusable `release-installer.yml` in sgc-shared, called by PJ first; the same file serves the others.
6. Only then add PJ-specific bits (snowflake folder, geoip files, helper uninstall run) as PJ's own wxs fragment.

### Shared release inspection and sums
- Move `WindowsInstallerTables` and the generic half of `ReleaseInspector` into `tools/Sgc.Release` (net10/11 console, GPL, tests in sgc-shared). Inputs: the facts file. Checks: product name/version/UpgradeCode equal facts; install folder is under Program Files; ARPSYSTEMCOMPONENT set on the MSI and ONE Apps entry (bundle); no custom action except the allowed list (names in facts); the removal custom action is deferred + no-impersonate + conditioned on complete removal; helper exe and launcher present; no file outside the allowed list; sizes within budget; SHA-256 of each named program equals the sums; picture bytes equal the repo's.
- Drop the Velopack-only checks (vpk hooks, RustLaunchApplication, Update.exe): not applicable with WiX.
- `Get-ReleaseSums.ps1`: becomes one script in sgc-shared/tools taking `-Facts`; the program list comes from facts (PJ: App, Elevated launcher, helper, sgc-snowflake.exe; no Update.exe or "Puddle Jumper.exe" stub any more). Extraction: `msiexec /a` still works on the MSI; the setup .exe is checked with `wix burn extract` (what PowerToys documents) — the burn extract route is UNVERIFIED for our bundle, test it.
- PJ's tests (PjInstallerTests etc.) become generic `Sgc.Release.Tests` run per app with each app's facts; PJ keeps only tests of PJ-only behaviour (sharing survives upgrade, removal ends the proxy, Win10 gate).
- Keep the "VM run is the gate" rule: real install/upgrade/remove on the VM stays per app and cannot be shared, but the VM script (silent as SYSTEM, upgrade over previous, removal by product code and from Apps) can be one parameterised script in sgc-shared/tests.

### Reusable workflow design
- `sgc-shared/.github/workflows/release-installer.yml`, `on: workflow_call` with inputs `app-name`, `solution`, `wixproj`, `facts-path`, `version`, `sign` (bool), secrets only for signing. Jobs: build (windows-latest) -> inspect -> upload artifact -> (sign) -> release-draft. Steps use SHA-pinned actions as PJ does now.
- Call by full SHA of sgc-shared, bumped by Dependabot (actions ecosystem) so no app silently changes.
- `env` does not cross the boundary: pass everything as inputs. Billing and runner are the caller's: for private Chappa'ai/MALP that spends the org's Actions budget (the $10 limit in memory); PJ and sgc-shared are public. Keep "one run per batch" and make `release-installer.yml` run only on tag/manual, never on every push.
- Test the workflow in sgc-shared on the dummy app (see above), not on a real app's release.

## 4. Pitfalls and the fix for each

1. **UpgradeCode per app, and per layer.** Three apps need three Package UpgradeCodes AND three Bundle UpgradeCodes, all fixed forever and generated once (not derived from a name at build time by a shared fragment that accidentally defaults). Put the GUID in AppFacts and have the inspector fail if two apps' facts share one (a cross-repo check in sgc-shared's CI on the dummy). PJ's existing MSI UpgradeCode is read by the app's own "Remove Puddle Jumper" button (PackFacts.UpgradeCode): keep it as the new MSI's UpgradeCode, or change the app and the installer in the same commit. 0.8.0 upgrades do not matter (owner), but the 0.9.x test VMs do.
2. **Same Windows Installer product, two entries.** Burn bundle + MSI shows twice in Apps unless the MSI sets ARPSYSTEMCOMPONENT (spike did). Put it in the shared fragment, and have the inspector fail without it. Per-machine only: no dual-purpose packages (WiX 7 option) needed; PowerToys needed both, we do not.
3. **Services.** Today PJ's MSI does NOT install the service; the app's helper creates it at "Set up", and the MSI only runs the helper at complete removal. Keep that pattern for all three: the shared fragment must not hard-code `ServiceInstall`; offer the "run helper with args at complete removal" custom action as the one shared mechanism (parameters: helper file Id, args). Do not let the shared package ever create a service named after one app. (Chappa'ai's service/bridge: check for name clashes with PJ's service before sharing a template; UNVERIFIED, not read.)
4. **Per-app elevation helper and launcher.** The helper pattern is already shared in sgc-shared (Sgc.Core, Sgc.Launcher, Elevated.manifest); the installer just ships `<App>.Elevated.exe` + `<App>.Elevated.Helper.exe`. The AV record: our Go launcher was flagged by 4 ML engines; three apps = three flagged copies. Build it once, name per app, publish hash in each release's sums, submit false-positive reports from the first release; consider later whether a C# launcher removes the Go ML-engine class of flag (not researched here).
5. **Burn bug when signing (biggest unknown).** WiX issue #9336 (open, SDK 6.0.x) says signing the finished bundle after engine reattach can break it. SignPath docs do not list a Burn element: the engine detach/sign/reattach/sign loop would be two signing requests per release, each approved by hand. Do a signing spike BEFORE the BA is polished: build the spike bundle on 7.0.1, run detach -> sign with a throw-away self-made test certificate -> reattach -> sign -> install in the VM. Not done here (it needs the WiX EULA and a build). If it fails: options are an uncompressed bundle (hinted in WiX discussion #8829, UNVERIFIED), sign only the MSI + app exes and leave the bundle engine unsigned (SmartScreen cost), or ship the signed MSI as the main file and the bundle second.
6. **SignPath Foundation eligibility is per project, not per org.** Needs: released in the form to be signed, public, reputation, product name = project name, manual approval each release. Chappa'ai and MALP are private and unreleased: they will not qualify until public and released. So the installer system must work UNSIGNED for them at first and must not assume signing exists. Azure Artifact Signing: individuals only US/Canada; organisations in more countries listed. The owner is an individual: likely not available without a registered entity (UNVERIFIED for 2026-12; check the portal).
7. **Burn engine itself is unsigned upstream (burn.exe)** unless we sign it; the spike saw mbanative.dll signed by FireGiant. Fixed by the same sign loop; until then AV may score the bundle as unknown. Keep the VirusTotal pass on every release (scripts exist).
8. **Size.** Setup 152 MB per app (BA 58 MB self-contained WPF + MSI 96 MB); Package Cache keeps 145 MB per installed app. Three apps = three BAs. Mitigations: WPF cannot be trimmed; the BA stays self-contained (a clean Win10 has no .NET). Ship the MSI alone (96 MB) for IT and the setup exe for people; accept the rest. Do not invent a shared "SGC Setup" downloader.
9. **STAThread and hwnd** (from the spike): shared BA must not mark Main [STAThread]; Apply needs a real hwnd in silent mode. Fixing it once in sgc-shared is the strongest argument for sharing. Put both as regression tests (silent as SYSTEM) in the shared VM script.
10. **EULA/OSMF in CI.** Accepting the WiX v7 EULA is an explicit gesture per environment (`-acceptEula wix7`, as the spike used). The owner must do it for each build context (dev PC, the reusable workflow's env). Only the owner decides this. Fee applies only at >= US$10,000 yearly revenue; there is none. Pin WixToolset.Sdk version in `global.json`'s msbuild-sdks (`"WixToolset.Sdk": "7.0.1"`) so all three apps and CI use the same one (the msbuild-sdks pin is standard .NET SDK mechanism; wix-specific confirmation UNVERIFIED).
11. **Mixed target frameworks.** Sgc.Shell is net10.0-windows; the BA references it, so the BA must target the same TFM as the apps. A move to .NET 11 must therefore be done once for apps + BA + launcher helper together (see recommendation).
12. **Relative path rule change in v7**: `Files` relative paths now resolve against the source path (breaking change in 7.0.0). Use absolute/bind paths from the wixproj in shared fragments.
13. **Heat gone**: harvest with `Files` wildcards. Keep an inspector check "every file in the publish folder is in the MSI and nothing else" so a new file in a later release cannot be silently missed (the same risk vpk had).
14. **Version coupling.** Shared fragment changes affect three installers at once. The app's CI must run the dummy and the inspector at the pinned sgc-shared SHA; releasing a shared change = bump SHA in each app deliberately (the submodule already works this way).
15. **Per-user settings and Windows Home.** None of this is Home-specific; MSI and Burn work on Home. Keep Home in the VM matrix (memory: Windows Home test plan).

## 5. Latest versions to adopt (owner: "use the latest of everything")
- WiX 7.0.1 (SDK, BootstrapperApplicationApi, Util/NetFx/BootstrapperApplications wixext), all 7.0.1 on NuGet.
- GitHub actions at the versions above (already current in PJ).
- **.NET 11.0.0 (STS, 10 Nov 2026) vs staying on 10.0.15 (LTS)**: same EOL (14 Nov 2028), so 11 costs nothing in support time and gives the newest; both officially list Windows 10 only as LTSC/IoT editions, so Win10 22H2 is the same (spike ran fine on Win10 with 10). Risk: every pinned package (WPF-UI, H.NotifyIcon, TraceEvent, Costura...) must be checked for net11; the AV profile of every exe changes at once. Recommendation: decide NOW, before 0.9.0 installer work, and move apps, helper, launcher host, BA and Sgc.Release together in one tested change; do not do it half-way and do not do it after the installers exist (that is the double work the owner complained about). This is the owner's call; UNVERIFIED that our dependencies build on net11.
- Velopack: gone from the packaging path (kept only if an updater is ever wanted, which is not planned).

## 6. Open questions for a spike (all cheap, do before committing to the structure)
1. wixproj -> Library wixproj ProjectReference on 7.0.1 (or stay with source include).
2. Managed read of BundleCustomData / Variables / BA Payload pictures from the WPF BA.
3. Detach/sign/reattach/sign on a 7.0.1 bundle, installed in the VM (test certificate).
4. `wix burn extract` on our bundle to feed the sums script.
5. net11 build of the app set.
6. SignPath handling of two requests per release (ask SignPath support; the docs do not cover Burn).
