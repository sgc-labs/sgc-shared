# Installer plan for SGC Labs apps (Puddle Jumper first)

Written 8 Dec 2026, revised the same day after an independent review (see "Review notes" at the end). Where this plan and the old text disagree, the review changes win. Every web fact below was read on 8 Dec 2026 unless it says UNVERIFIED. Links are the sources.

Words used:
- **MSI**: the standard Windows install file. Companies use it for Group Policy and Intune.
- **Burn bundle / setup .exe**: a WiX wrapper that shows our own window, then installs the MSI inside it.
- **BA** (bootstrapper application): our own window program inside the bundle.
- **Signing**: a digital stamp that says who made a file. Antivirus and Windows trust stamped files more.
- **SAC** (Smart App Control): a Windows 11 mode that blocks unstamped, unknown programs. It has no "run anyway" button.
- **SmartScreen**: the Windows "unrecognised app" warning. It only warns.
- **STS / LTS**: .NET short-term / long-term support.

---

## 1. Destination

### What we ship for Puddle Jumper (PJ) 0.9.0 (unsigned, pre-release)
Two files per release, both built by WiX 7.0.1 from one set of source:
1. `PuddleJumper-Setup-0.9.0.exe` (the themed setup, about 150 MB). One window in the apps' own styles, light and dark following Windows, one permission prompt, one entry in Windows "Apps". Measured in the spike: 152 MB, window appears after 1.2 s on Windows 10 and 8.6 s on Windows 11 (spike result, 8 Dec).
2. `PuddleJumper-0.9.0-x64.msi` (about 96 MB), the same MSI, published as its own file for IT. It shows its own "Apps" entry when installed alone. No `PJ_BUNDLED` property: remove `ARPSYSTEMCOMPONENT` from the MSI source and leave the MSI package's `Visible` at its default; WiX itself adds `ARPSYSTEMCOMPONENT=1` when the MSI is inside a bundle (`SetPackageVisibility`, read 8 Dec: [source](https://raw.githubusercontent.com/wixtoolset/wix/main/src/wix/WixToolset.Core.Burn/Bundles/ProcessMsiPackageCommand.cs)). Size is now "about 120 to 150 MB, measured in step 3" (see D2).

The setup window is a face only: everything functional (files, service, registry, per-user defaults) lives in the MSI or the app's first run, so `msiexec /qn` and the setup .exe give the same result. A test compares the two.

Plus: `SHA256SUMS`, build attestation, release notes with the plain warning in section 7.

Inside the app: the same programs as today. App (WPF, C#), elevated helper (C#), Go launcher `PuddleJumper.Elevated.exe`, and `sgc-snowflake.exe` (Go; our own program, about 7,000 lines in `PuddleJumper\snowflake\host` with its own go.mod, using Tor's Snowflake library v2.15.4 as a dependency, checked locally 8 Dec). No Velopack, no `vpk`, no Update.exe. Binary count stays the same.

How it looks: the same brand styles as the app (sgc-shared Brand), light or dark with Windows, readable at 100 to 225 percent scaling, works with keyboard and Narrator (checked each release, see risks).

How IT installs it: `msiexec /i PuddleJumper-0.9.0-x64.msi /qn` (plain MSI, no setup window). The setup .exe also takes `/quiet`, `/passive`, `/norestart`, `/log file`, which are exactly the switches winget sends for Burn installers ([winget-cli source](https://raw.githubusercontent.com/microsoft/winget-cli/master/src/AppInstallerCommonCore/Manifest/ManifestCommon.cpp)). The 0.9.0 docs also carry hashes and a note that unsigned files may need an allow-by-hash rule.

How users update in 0.9.0: no updater, on purpose. Download the newer setup and run it over the old one (MSI major upgrade). The existing "no update check" privacy claim and its test stay. Source for the current rule: `PuddleJumper\docs\packaging-puddle-jumper.md` and `docs\for-it-departments.md` (local files).

### 1.0.0 (signed only if the owner picks a signing route that exists today; see D4)
- Same two files, every program inside them signed, plus the MSI, the Burn engine and the bundle. 1.0.0 is no longer tied to "signed" unless route (b) or (c) of D4 is chosen; if only SignPath is wanted, signed releases may be many months away.
- winget listing (setup .exe or MSI; winget treats Burn like MSI).
- Update path: winget, plus an opt-in button "Check for a newer version" in About. It reads GitHub's public release data and opens the release page. It downloads and runs nothing. Default is an OWNER DECISION (section 7): either on by default (notify only, one GitHub request) or a no-network "this version is N months old" notice, because the proxy is an internet-facing WebRTC service and beginners who never update stay unpatched. Company policy switch to disable it. The 1.1 verification design (signer name plus hash) is fixed now so the 1.0.0 check needs no rewrite.
- Custom graphics suite (already planned).

### Later (1.1.0 or after)
Download-and-run update only after signing is proven, and only with signature, signer name, SHA-256 and version checks (the Notepad++ lesson: [8.8.9 notes](https://notepad-plus-plus.org/news/v889-released), [The Register, 18 Feb 2026](https://www.theregister.com/2026/02/18/notepadplusplus_security_update/)). Native arm64 after 1.0.0.

### How Chappa'ai and MALP reuse it
- The whole kit lives in `sgc-shared\installer` (already a submodule in each app): the data-driven WPF setup window, shared WiX source files, a release inspector (reads MSI tables, checks sums), and one reusable GitHub workflow that each app calls in about 15 lines. Private repos may call a public reusable workflow; minutes bill to the caller ([GitHub docs](https://docs.github.com/en/actions/reference/workflows-and-actions/reusable-workflows)).
- Rule: no app name in shared code. Names, GUIDs, exe names, texts and pictures come from a small per-app facts file.
- Shared WiX parts are included as source into each app's own project, not pre-compiled, because per-app values do not reach inside a pre-compiled library (likely, from how WiX compiles; confirm in the one-day spike, [WiX tool docs](https://github.com/wixtoolset/web/blob/master/src/Docusaurus/docs/tools/wixexe.md)).
- Code goes into `sgc-shared\installer` with a facts file from day one (cheap, avoids rework). The dummy second app in CI and the code-uniqueness CI check are DEFERRED until Chappa'ai is real C# (not 0.9.0).
- Each app keeps its own UpgradeCodes (never shared).
- CI cost: standard GitHub-hosted runners are free in public repos; Windows in private repos is US$0.010 a minute ([docs](https://docs.github.com/en/billing/concepts/product-billing/github-actions)). PJ and sgc-shared work costs nothing; the US$10 budget matters only for Chappa'ai and MALP.
- Chappa'ai and MALP start unsigned (private; SignPath wants public, released projects, see section 3).

---

## 2. Versions

Rule: latest stable. Exceptions are named and have a reason.

| Item | Version to use | Why / source | When to move |
|---|---|---|---|
| .NET SDK / runtime | SDK 10.0.404, runtime 10.0.15 (LTS) | Newest 10.0. .NET 11.0.0 (STS, SDK 11.0.100) shipped 10 Nov 2026 but both end support 14 Nov 2028 ([releases-index](https://raw.githubusercontent.com/dotnet/core/main/release-notes/releases-index.json)). Its WPF changes are bug fixes only ([MS](https://learn.microsoft.com/en-us/dotnet/desktop/wpf/whats-new/net110)). The CPU-floor argument is DROPPED: Microsoft says the new floor is already required by Windows 11 and every CPU officially supported on Windows 10 ([MS](https://learn.microsoft.com/en-us/dotnet/core/compatibility/jit/11/minimum-hardware-requirements), cited by the review, not re-read). The releases index still showed 10.0.15 and 11.0.0 when read on 8 Dec; 8 Dec is the second Tuesday, the usual patch day (INFERENCE), so these pins are stale within a day. | Step 2: re-pin after the December patches land; step 3: .NET 11 trial on 11.0.1. Decide once, before any signed pipeline (a runtime change changes every host file). Owner's call, see section 7. |
| C# | default for the SDK | | with the SDK |
| WiX | 7.0.1 (26 Oct 2026) | Latest ([releases](https://github.com/wixtoolset/wix/releases)). Needs EULA acceptance (`-acceptEula wix7`), fee only at US$10k or more revenue ([OSMF](https://github.com/wixtoolset/wix/blob/master/OSMFEULA.txt)). | Re-check monthly. A fix for the bundle-signing bug #9336 is planned for WiX 8 only ([issue](https://github.com/wixtoolset/issues/issues/9336)). |
| WixToolset.BootstrapperApplicationApi | 7.0.1 | Same release; targets net462 and netstandard2.0 ([nuget](https://www.nuget.org/packages/WixToolset.BootstrapperApplicationApi)). | With WiX |
| WiX install in CI | `dotnet tool install --global wix --version 7.0.1`, pinned in a tool manifest | The runner only has WiX 3.14.1 ([runner-images](https://github.com/actions/runner-images)). | With WiX |
| Go | 1.27.4 | Latest ([go.dev](https://go.dev/dl/?mode=json)). | Monthly |
| Snowflake | v2.15.4 | Newest tag ([tags](https://gitlab.torproject.org/tpo/anti-censorship/pluggable-transports/snowflake/-/tags?format=atom)). | On new tag |
| Go modules | pion/webrtc 4.2.29, pion/ice 4.4.10, pion/dtls 3.1.16, pion/sctp 1.12.2, pion/transport 4.1.3, miekg/dns 1.1.74, x/crypto 0.60.0, x/net 0.63.0 | Current on proxy.golang.org (checked 8 Dec). We are a few patch releases behind. One separate batch (step 2), with Snowflake tests and a soak, then `build.ps1 -Update` and re-hash. | Step 2 |
| Velopack | removed | Stub flagged by 10 of 73 engines on our test build; maintainer cannot fix it ([#1201](https://github.com/velopack/velopack/issues/1201)). Stable was 1.2.161. | Never (1.3.39 `--noStub` is a pre-release, not a fallback we plan on) |
| H.NotifyIcon.Wpf | 2.4.1 | Newest stable (2.5.0 is dev) | Monthly |
| System.Management | 10.0.15 (11.0.0 exists) | Follows the runtime choice | With runtime |
| Test tools | Test.Sdk 18.12.0, coverlet 10.1.1, xunit 2.9.3 | Current. xunit.v3 4.0.4 is the active line; moving touches every test project for no user gain. Check the 4.0.2 runner works with xunit 2.9.3 before any bump. | After 1.0.0 |
| GitHub Actions | checkout v7.0.1, setup-dotnet v6.1.0, upload-artifact v7.0.2, download-artifact v8.0.2, fetch-metadata v3.1.0 | Latest releases | Dependabot |
| CI runner | `windows-2025` | The label `windows-latest` is the same image today, so pinning only guards against a future move ([README](https://raw.githubusercontent.com/actions/runner-images/main/README.md)). Reproducibility comes from the SDK pin in global.json and the Go pin, not the label. The image is now the VS 2026 variant and updates weekly. | When GitHub announces a move |
| BA runtime | self-contained .NET 10, single file (spike) | See decision 2. | Step 3 measurement |
| Architecture | x64 only | Decision 7 | After 1.0.0 |

Not read and so UNVERIFIED: the full .NET 11 breaking-change list (the page 404ed), the WiX v6 to v7 release notes in full, and whether WPF0001 (ThemeMode experimental flag) still applies in .NET 11.

---

## 3. Decisions, reasons, and what we rejected

**D1. Installer technology: WiX 7.0.1 plain MSI, plus a Burn bundle with our own WPF window.**
Why: the owner requires the themed .NET window. Peers already ship this: DS4Windows (custom WPF window, setup 201 MB, [repo](https://github.com/hbashton/DS4Windows/tree/master/installer)), Salvo/StartupGroups (net10, WPF-UI, MSI kept for IT, about 208 MB, UNVERIFIED size, [roadmap](https://raw.githubusercontent.com/beelzer/startup-groups/master/ROADMAP.md)), PowerToys (Burn with the stock window, 304 MB, [installer](https://microsoft.github.io/PowerToys/core/installer/)). Our spike passed on Windows 10 and 11 including silent install as SYSTEM and upgrade over the old MSI.
Rejected: Velopack (antivirus flags, no themed window); Inno Setup 7.1.1 or NSIS 3.13 (no MSI for IT, a second toolchain); MSIX (corrected reason: Microsoft re-signs Store MSIX for free worldwide with a free developer account, [MS](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/code-signing-options), updated 10 Nov 2026; but a service needs a restricted capability and admin install ([MS](https://learn.microsoft.com/en-us/windows/msix/packaging-tool/convert-an-installer-with-services)), Store approval for that is UNVERIFIED, the elevated helper needs rework, and there is no MSI for companies. A half-day paper check only if D4 ends in option (a), as the only free SAC-proof route for an individual outside the US and Canada); stock WiX window with a theme file (cheaper, but not our styles); Squirrel (consumer only, old).
Caveat, told plainly: no peer runs the v7 BA API in production yet; all three use WiX 5.0.2. We are early. Keep a rollback pin to WiX 5.0.2 for the BA only if a v7 problem appears.
Caveat 2: Antigravity found no polished open-source app with a custom WPF Burn window beyond DS4Windows and Salvo (my survey did find those two). The fallback if the BA becomes a drag: ship the plain MSI first and the themed .exe when ready. Neither blocks the other because they are built from the same MSI.

**D2. BA runtime: keep the self-contained .NET 10 BA (proven) and tune it. Measure a .NET Framework 4.8 BA once, for numbers only.**
Why: the BA is 58 MB and WPF cannot be trimmed or made native ([MS](https://learn.microsoft.com/dotnet/core/deploying/trimming/incompatibilities), [WPF dotnet/wpf#3811](https://github.com/dotnet/wpf/issues/3811)). Tuning to try: turn off single-file compression and add ReadyToRun (compression costs start-up time and memory per [MS](https://learn.microsoft.com/dotnet/core/deploying/single-file/overview)). A net48 BA needs no runtime payload (net48 is in Windows 10 1903+ and Windows 11, [MS](https://learn.microsoft.com/dotnet/framework/migration-guide/versions-and-dependencies)) but it is the one project not on modern .NET, against the owner's "latest" rule.
Rule for the choice (revised): "setup near 105 MB" cannot be met by a self-contained .NET 10 window (MSI 96 MB plus a 58 MB runtime copy; INFERENCE: 120 MB or more after tuning), and ReadyToRun makes files bigger. So it is a straight owner choice, told now: .NET 10 (about 120 to 150 MB, slower first window) or .NET Framework 4.8 (about 100 MB, fast, but the one project not on the latest .NET). Measure both once in step 3, then the owner picks.
Rejected: framework-dependent BA with a runtime prerequisite (the .NET download popup appears before the prerequisite installs, [WiX #8654](https://github.com/wixtoolset/issues/issues/8654)); trimming or native AOT (unsupported for WPF); a web downloader stub (new network pattern, new antivirus look).
Threading: our own spike is the truth. Main must not be `[STAThread]` (RPC_E_CHANGED_MODE) and WPF runs on its own thread. Salvo does it the other way round, so do not copy its threading ([roadmap](https://raw.githubusercontent.com/beelzer/startup-groups/master/ROADMAP.md)).

**D3. Binaries and languages: C# for everything we write; Go only for the Snowflake proxy (our program on Tor's library) and the small launcher (launcher language decided in step 3, see below); PowerShell for build and test tools only, never shipped.**
Why the launcher exists: an elevated program inherits the user's environment variables and .NET reads some before any of our code runs; this was shown to work as an attack on 4 Dec 2026 (`PuddleJumper\docs\elevated-helper.md`, local). A C# native-AOT launcher is feasible (my test: 0.84 MB, ignored all profiler/hook variables on this PC, local scratchpad `aot-trial`), but no evidence says it lowers antivirus hits. A .NET maintainer noted the same code without native AOT had no hits ([dotnet/runtime#33745](https://github.com/dotnet/runtime/issues/33745)), and Go's team can only advise signing and reporting ([microsoft/go#1255](https://github.com/microsoft/go/issues/1255)).
Decision (revised): decide ONCE, before the signed pipeline, not after it. The one-day C# native-AOT launcher spike moves into step 3. Reason: switching after signing means new false-positive reports, a new security review and new CI (the double work the owner objected to); three of the four engines flagging the Go launcher are company endpoint tools (Elastic, CrowdStrike, SentinelOne), which is the MSI audience; a C# launcher would also drop Go from sgc-shared for apps that do not ship the proxy. Owner is asked for a one-off exception to scan both tiny launcher builds on VirusTotal (public sgc-shared code only), since "no evidence it lowers hits" can only be settled by scanning. Move the launcher build into CI either way (today a prebuilt file is committed; whether `launcher.yml` builds the shipped bytes is UNVERIFIED, checked in step 3).
Rejected: merging the launcher decision into "after signing"; merging helper into app (puts WPF in an elevated process); a native-AOT helper (needs a rewrite of the firewall COM code and the QoS WMI code); Rust or C launcher (third language).
Chappa'ai: its own plan already retires the big PowerShell script into C# (local plan, not quoted).

**D4 (REVISED). The signing identity is the critical path, not the installer. It is decided in step 1 by the owner, before any build work, and cannot be swapped later (each switch changes the publisher name and resets reputation).**
Facts that drive it (read 8 Dec 2026):
- Azure Artifact Signing: "Individual developers must be located in the United States or Canada"; organisations in more countries are listed ([quickstart](https://learn.microsoft.com/en-us/azure/artifact-signing/quickstart), updated 20 Nov 2026, re-read today). So Azure needs a registered company (cost, sole-trader eligibility UNVERIFIED). The older code-signing-options page (10 Nov) gives a shorter list; the two pages disagree, so confirm with Microsoft before any spend.
- SignPath Foundation: our own research leaned towards refusal for a very new, 0-star repo; publisher shown is "SignPath Foundation", not SGC Labs ([terms](https://signpath.org/terms)), so the permission prompt will not show our name and companies cannot write a publisher rule for us alone. Each release needs 3 to 4 manually approved requests in sequence.
- Certum Open Source (EUR 49): the only route open today. The certificate carries natural-person data prefixed "Open Source Developer" ([shop](https://shop.certum.eu/open-source-code-signing-on-simplysign.html)), so the owner's legal name shows on every permission prompt (clashes with the personal-data rule). Unattended CI use UNVERIFIED.
Owner options: (a) wait for SignPath, accept signed releases may be many months away (Windows 11 SAC users blocked meanwhile); (b) register a company and use Azure under the brand name; (c) Certum with the personal name shown.
Action now (owner sends, costs nothing): the drafted SignPath pre-application question, asking: will you sign our own Go program `sgc-snowflake.exe` (our code with an upstream library dependency, not Tor's program), the Burn engine and bundle, `burn.exe`/`mbanative.dll`; can inner files and MSI go in one deep-signing request; approval time; and does the detached engine carry our product name and version (SignPath enforces that metadata).
Build the signing pipeline as separate CI jobs that can wait for manual approval, for whichever identity is chosen, tested with a self-made certificate first.
Original reasoning kept below for reference:
- Azure Artifact Signing: organisations in a list of countries are eligible, but individual developers only in the US and Canada, and it needs a paid Azure subscription, about US$9.99 a month (price from [MS SmartScreen page](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/smartscreen-reputation), the pricing page showed placeholders) ([quickstart](https://learn.microsoft.com/en-us/azure/artifact-signing/quickstart), [FAQ](https://learn.microsoft.com/en-us/azure/artifact-signing/faq)). Whether a sole trader counts as an organisation (the quickstart says "Organization or a DBA") is UNVERIFIED. It signs anything SignTool supports, so the Burn steps work.
- SignPath Foundation: free, no country limit stated. Terms (a draft page, so re-read when applying): OSI licence, only our own source built in a verifiable automated build, MFA, roles, a published signing policy, project already released in the signed form, manual approval every release, publisher shown is "SignPath Foundation", may refuse ([terms](https://signpath.org/terms)). Unsigned upstream files may sit inside signed packages. It says the reputation check is a one-time gate. It "may later require" signed-only contents, so we sign everything we build. One 2026 applicant was refused after about a month for lack of third-party mentions ([account](https://zenn.dev/shm_7ec/articles/signpath-oss-code-signing?locale=en), single source). SignPath's docs list MSI and PE signing and say nothing about Burn ([docs](https://docs.signpath.io/artifact-configuration/syntax)): UNVERIFIED, must ask.
- Certum Open Source: EUR 49, personal name "Open Source Developer", 5,000 signatures a month, needs an interactive app and mobile codes, so unattended CI use is UNVERIFIED ([shop](https://shop.certum.eu/open-source-code-signing-on-simplysign.html)).
Rejected: EV certificates (no SmartScreen benefit now, [MS](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/smartscreen-reputation)); signing first at 1.0.0 (reputation takes weeks and hundreds of clean installs).
Signing order in CI (from [FireGiant](https://docs.firegiant.com/wix/tools/signing/) and [WiX #9295](https://github.com/wixtoolset/issues/issues/9295)): sign the BA exe, helper, launcher, `sgc-snowflake.exe` and app first; build the MSI and sign it; build the bundle; `wix burn detach`; sign the engine; `wix burn reattach`; sign the bundle. Signing the bundle does not sign the BA, so the BA goes first. Timestamp every signature. Do not re-sign FireGiant's `mbanative.dll`.
Known trap: signing the whole bundle can break it (attached-container hash, [#9336](https://github.com/wixtoolset/issues/issues/9336), open, milestone v8.0.0-rc.1, no maintainer fix; the reporter traces it to padding signtool adds before the certificate table, so it depends on file size and can come and go between builds). Therefore one spike cannot clear it: it is a GATE ON EVERY RELEASE BUILD. After the final signature, check the attached container against the manifest and run a real install from the signed file. Fallback: sign MSI and programs only and lead with the signed MSI.
One identity forever: changing the signer or its name resets reputation.
Note on the self-made-certificate spike: it will log every file in the SAC audit, so it gives the file inventory only, not a "zero events" result.

**D5. Update route: none in 0.9.0; winget plus opt-in "check and open the page" at 1.0.0; in-app download later.**
Why: unsigned files cannot be verified by a downloader; the privacy promise and a test forbid network use; users in 0.9.0 are few. Store is discovery only: it does not update EXE/MSI apps for existing users ([MS](https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msi/publish-update-to-your-app-on-store)). Windows 11's new update orchestrator excludes Windows 10 ([MS](https://techcommunity.microsoft.com/blog/windows-itpro-blog/introducing-a-unified-future-for-app-updates-on-windows/4416354)). Burn's own update feed works in WiX source but is thin in docs, unsigned, and needs us to host a feed (no reference app found), so only revisit with a VM spike.
Rejected: background update service (SYSTEM, big risk and flag surface); own feed server; Velopack-style updates.
Details for 1.0.0: one request to GitHub's public API, no identifiers, 60 requests an hour per IP is plenty ([docs](https://docs.github.com/en/rest/using-the-rest-api/rate-limits-for-the-rest-api)); turn on GitHub immutable releases; a registry policy and MSI property disable it; replace the "no update source" test with one allowing one host in one place, in the same commit as the privacy text.

**D6. ARM64: x64 only.** Windows 11 on Arm runs x64 by emulation; Windows 10 on Arm cannot run x64 ([MS](https://learn.microsoft.com/windows/arm/apps-on-arm-x86-emulation)). Native arm64 would double Go, .NET and MSI work. Say so in the docs; smoke-test on Windows 11 Arm only if a machine or VM is at hand.

**D7. MSI for IT: ship the same MSI as its own file, with the Apps entry shown when installed alone.** No custom property: WiX hides the MSI's entry inside the bundle by itself (see section 1). Use a FRESH UpgradeCode (the old one only helps the dev PC and VMs; uninstall the vpk MSI by hand there), and one fixed bundle UpgradeCode, never changed. Extra mixed-case tests: setup .exe run over a standalone MSI of the same version (Burn will not reinstall, likely two Apps entries), standalone MSI over a bundle install, uninstalling either. Keep pre-release labels out of the four-part version.

**D8. winget: list at 1.0.0 (wanted). Read the manifest values from the registry entry the bundle actually writes in the VM.** Burn gets the same default switches as MSI ([winget-cli](https://raw.githubusercontent.com/microsoft/winget-cli/master/src/AppInstallerCommonCore/Manifest/ManifestCommon.cpp)). Validation needs HTTPS, a direct publisher URL, silent install, clean uninstall and no unresolved antivirus detection ([MS](https://learn.microsoft.com/windows/package-manager/package/repository)). Signing is not a winget rule. Antivirus findings go first to the vendor as a false-positive question, then Defender and Microsoft submissions, so a flag is not automatic rejection. Test with `winget install --manifest`, upgrade and uninstall in the VM first.

**D9. Setup size: accept about 120 to 150 MB (see D2).** Every comparable bundle is 200 to 300 MB. Do the free tuning from D2 and test `Cache="remove"` on the MSI (should free about 96 MB of the 145 MB Package Cache; repair is untested, so if repair breaks, offer "reinstall" instead).

**D10. Windows 10 wording: "works on Windows 10 22H2", never "supported".** Microsoft's .NET 10 and 11 lists name Windows 10 only for LTSC and Enterprise, and Home and Pro support ended 14 Oct 2025 ([MS](https://learn.microsoft.com/en-us/dotnet/core/install/windows), [lifecycle](https://learn.microsoft.com/en-us/lifecycle/products/windows-10-home-and-pro), [list](https://github.com/dotnet/core/blob/main/release-notes/10.0/supported-os.md)). Keep Windows 10 Home in the VM matrix.

**D11. Licence check for the BA.** The FSF calls MS-RL (the WiX source licence) incompatible with the GPL ([FSF list](https://www.gnu.org/licenses/license-list.html)); WiX 7 binaries fall under the OSMF EULA. Whether this touches a separate-process BA that references the BA API is a legal reading we have NOT done (UNVERIFIED). Done in step 1, before any build work. Fallback: keep GPL code out of the BA exe, or use the stock WiX window with a theme.

---

## 4. What other apps do, and what we copy (approach only)

Read 8 Dec 2026 from release lists and repos unless noted.
- **PowerToys** (WiX Burn, stock window with a theme, MSI inside, 304 MB, per-user and machine setups): proves Burn plus MSI at scale ([installer docs](https://microsoft.github.io/PowerToys/core/installer/)). We copy: one bundle that wraps one MSI.
- **DS4Windows** (custom WPF window, WiX 5, 201 MB): we copy its documented fixes: `DisableSystemRestore=yes` (restore-point creation can hang), two-step engine signing, writing a failure log from Main when the BA throws. It also keeps notes on three installer problems we must test against: duplicate Apps entries, startup recovery after install, an unattended-install mutex problem (files under `docs/validation/` in [the repo](https://github.com/hbashton/DS4Windows)). Note: the 201 MB file is from a fork's release tag, size drifts.
- **Salvo/StartupGroups** (net10 WPF-UI window, MSI kept for IT): we copy: apply the Windows theme by hand, start detection in the background while the user reads, skip pre-install screens for repair and uninstall, write per-user first-run data from the unelevated BA after the install finishes (an elevated process cannot write to the user's profile), one shared log id.
- **Notepad++, 7-Zip, Wireshark, Cloudflare WARP, Paint.NET**: publish the MSI as its own named download. We copy that.
- **ShareX, Flow Launcher, Proton VPN, VS Code, Bitwarden**: consumer-only installers (Inno Setup, Squirrel, NSIS), no MSI. Not our audience's need (companies).
- **Tor Browser, Mullvad, Rufus**: publish PGP signatures or hashes on every file. We copy: hashes and attestation with each release.
- **Notepad++ update hijack** (fixed Dec 2025 and Feb 2026): lesson is to verify both the instructions and the installer, not only HTTPS. Drives D5.
- Closed-source apps (NordVPN, Discord, Spotify, Steam, OBS, Brave, Malwarebytes and others): installer technology UNVERIFIED, so not used as evidence.
We never copy look, layout or wording. Our setup window uses our own styles and our own text.

---

## 5. Risks

Likelihood: Certain / High / Medium / Low. "Done" means a check that passes, not a belief.

| # | Problem | Likelihood | Impact | Fix | Done when |
|---|---|---|---|---|---|
| R1 | Unsigned code is blocked from RUNNING, not only installing, on Windows 11 PCs with SAC on: "no way to bypass Smart App Control protection for individual apps" ([support](https://support.microsoft.com/en-us/topic/what-is-smart-app-control-285ea03d-fa88-4d56-882e-6698afdb7003); [MS](https://learn.microsoft.com/en-us/windows/apps/develop/smart-app-control/overview), updated 6 Oct 2026). SAC can now be turned back on without a clean install, so "off, install, on" leaves an installed app whose unsigned service and tray app will not start (INFERENCE, test) | Certain on such PCs; share of users unknown | Beginners cannot install or run | Release notes say "will not run on PCs with Smart App Control on", not "may refuse to install". Testers first; sign once D4 is decided. Do not tell people to turn SAC off as the fix. Test on a clean VM: install with SAC off, turn it on, reboot, check service and app | Notes written from what we observed in the VM (step 6) |
| R2 | One unsigned extracted file (custom-action DLL, extracted BA, engine copy in Temp, uninstaller) blocks a signed install ([MS test guide](https://learn.microsoft.com/windows/apps/develop/smart-app-control/test-your-app-with-smart-app-control), [winfsp#527](https://github.com/winfsp/winfsp/issues/527)) | Medium | Install fails with no useful message | Run Microsoft's SAC audit policy without cloud reputation in the VM through install, run, upgrade, uninstall; list every CodeIntegrity 3076 event; ship no custom-action DLL or sign it | Zero events on the signed build (step 8, gate for each signed release) |
| R3 | SmartScreen warns on new signed files for weeks; reputation needs hundreds of clean installs; a new key does not inherit it ([MS](https://learn.microsoft.com/windows/apps/package-and-deploy/smartscreen-reputation)) | High | Warnings at launch if the clock starts late | Start signing at the first 0.9.x, one identity, stable download URL, submit signed files to Microsoft WDSI ([guide](https://learn.microsoft.com/en-us/defender-xdr/submission-guide)) | First signed 0.9.x out |
| R4 | Antivirus flags remain: Go launcher (4 ML engines), helper and proxy (1 each), unsigned Burn engine, self-contained BA | Medium | Same trust problem that started this | Sign everything; no packers or obfuscation; scan release candidates only (test builds stay off VirusTotal, owner's rule); then Microsoft WDSI, then each flagging vendor; rescan after signing | Release-candidate scan reviewed; flags reported |
| R5 | SignPath refuses (maturity of a 4-day-old 0-star repo, third-party mentions, burn.exe, or Burn signing requests; `sgc-snowflake.exe` is OUR program with a library dependency and is signed, never left unsigned: unsigned it fails under SAC) | High (review raised from Medium) | No free signing | Gather mentions first; ask the Burn and Tor-code questions in the application; the terms allow a visible fork only if upstream publishes signed builds (Tor does not appear to; UNVERIFIED); fallbacks Azure (entity) or Certum; or ship signed MSI only | Written answer from SignPath |
| R6 | Azure unavailable to an individual outside the US and Canada | High as documented | Fallback needs a legal entity (cost, time, validation 1 to 30 business days) | Owner decision (section 7) | Owner decides |
| R7 | Bundle breaks after signing (#9336) or Burn Cancel and rollback bugs ([#9302](https://github.com/wixtoolset/issues/issues/9302), [#9296](https://github.com/wixtoolset/issues/issues/9296)) | Medium | Hung setup or half-install | Signing spike on 7.0.1 with a test cert; check attached-container hash after the exact signer touches it; Cancel tests at every stage | Spike passes; Cancel test passes at each stage |
| R8 | BA does not do what the engine does not do: `/norestart`, exit codes, downgrade block, files-in-use ([WiX source](https://raw.githubusercontent.com/wixtoolset/wix/main/src/burn/engine/core.cpp)). Most of it exists: the managed API's `ParseCommandLine()` handles `norestart` and `forcerestart` and collects unknown arguments ([source](https://raw.githubusercontent.com/wixtoolset/wix/main/src/api/burn/WixToolset.BootstrapperApplicationApi/BootstrapperCommand.cs), read 8 Dec); use it, write no parser | Certain unless wired | Forced reboots, hung quiet installs, newer version wiped | Fixed contract: `/quiet /passive /norestart /log`; exit codes 0, 3010, 1602, 1603, 1638 (downgrade); block downgrade in `OnDetectRelatedBundle`; answer files-in-use for our own files | Automated VM tests pass (step 5) |
| R9 | BA needs a real window handle for silent Apply; Main must not be STAThread | Certain | Silent install hangs or crashes | Already solved in spike; keep as regression tests | Silent test as SYSTEM in every release |
| R10 | Setup size 152 MB, 145 MB Package Cache, Windows 11 first start 8.6 s | Certain | Feels slow, people click twice | D2 tuning, early plain window with progress text, `Cache="remove"` test, re-measure signed build | Numbers recorded in step 3 |
| R11 | Standalone MSI has no Apps entry (spike hid it); mixed bundle/MSI installs give two entries | High | Breaks "plain MSI for companies" | Remove `ARPSYSTEMCOMPONENT` from MSI source, default Visible (D7) | Test MSI alone, in bundle, and the mixed cases |
| R31 | Setup-window logic makes MSI-only installs behave differently (Intune, GPO, `msiexec /qn` never run the window) | Medium | Different state per install route | Window is a face only; all function in MSI or app first run | Test compares setup-exe install state with MSI-only state |
| R32 | Signature-time bundle break (#9336) varies by file size | Medium | Signed bundle fails to install | Per-release gate (D4) | Gate passes on every release build |
| R12 | System restore point hangs on unhealthy PCs | Low to medium | Setup looks frozen | `DisableSystemRestore=yes` ([DS4Windows](https://github.com/hbashton/DS4Windows/tree/master/installer)) | In Chain; checked |
| R13 | Theme not applied because the dispatcher is not `Application.Run` | Certain unless handled | Unstyled window, type name clashes | Apply Brand styles after InitializeComponent; using-aliases | Visual check light and dark |
| R14 | Accessibility: screen reader, keyboard, high contrast, DPI 100 to 225 percent | High if untested | Fails the quality bar and excludes users | Reuse Sgc.Shell TextScale and LiveRegion; AutomationProperties; per-monitor DPI manifest; access keys | Narrator, Tab-only, high contrast, three scales, each release (step 5 and gate) |
| R15 | Windows 10 and Home: .NET 10 not supported on consumer Windows 10; first window 1.2 s on Win10 is fine | Certain (support list) | No upstream fix for Win10-only bugs | Wording "works on" (D10); Windows 10 Home VM in matrix; watch .NET 11 DWM fixes | Matrix run each release |
| R16 | Windows 10/11 on Arm: x64 only | Low | Some users cannot install | Document; smoke-test if possible | Docs line present |
| R17 | Files in use during upgrade (app or service running) | Medium | Failed upgrade or reboot | Files-in-use answer in BA; MSI restart manager; app never replaces the running sharing program (a person presses Update Snowflake, #233); test upgrade with app running | Upgrade test with app open |
| R18 | Upgrade identity mistakes: changed or reused UpgradeCode, two Apps entries, related bundle missing from cache | Low to medium | Stale entry, one app removing another | Keep current MSI code; one bundle code forever; unique-code check in sgc-shared CI; test upgrade from the old vpk MSI on the dev PC and VM only (0.8.0 users do not matter) | Checks pass |
| R19 | Silent installs: standard user, SYSTEM, winget switches, mutex problems | Medium | IT deployment fails | Tests: quiet as SYSTEM, quiet as standard user (clean error), `/passive`, log written; cross-check DS4Windows' three known problems | VM tests pass |
| R20 | Enterprise blocking: ASR prevalence rule, AppLocker, WDAC block new exes or the Burn engine copy in Temp ([MS](https://learn.microsoft.com/en-us/defender-endpoint/attack-surface-reduction-rules-reference)); thresholds not published | Medium in managed fleets | Companies cannot deploy | Plain MSI for IT; hashes; path and hash allow-list notes in `for-it-departments.md`; setup .exe stays optional | Doc written |
| R21 | CI: no WiX 7 on runner, EULA required, failed runs cost money | Medium | Wasted minutes | Tool manifest 7.0.1, `<AcceptEula>wix7</AcceptEula>`, NuGet lock files, full local run of the exact CI steps on the exact commit, one job at a time, trigger on tag only | Local run equals CI |
| R22 | Bit-identical installers cannot be promised ([WiX #8978](https://github.com/wixtoolset/issues/issues/8978)) | Certain | Reproducible check on MSI fails | Check the programs' hashes, not the MSI bytes | Check written that way |
| R23 | Licences: WiX EULA and MS-RL vs GPL (D11); Burn stub and `mbanative.dll` ship inside our setup | Low to medium | Notice gap or SignPath question | Read both once; add to THIRD-PARTY-NOTICES; tell SignPath | Reading done and written (step 1) |
| R24 | Privacy: an update check breaks the "no network" claim and test | Certain at 1.0.0 | Contradiction with privacy text and SignPath's terms | Opt-in, one host, no identifiers; change text, doc and test in one commit | Same commit |
| R25 | Go module bump changes WebRTC behaviour beyond what Tor tested | Low | Proxy stops accepting or leaks | Snowflake tests and soak, compare metrics, separate batch from installer work | Soak passes |
| R26 | .NET 11 choice made late changes every host hash after signing starts | Medium | Reputation and test churn | Decide in step 3 on 11.0.1, before the signed pipeline | Decision recorded |
| R33 | Beginners never update an internet-facing service | High | Unpatched WebRTC stack | Owner decision on update-check default (section 7) | Decision recorded |
| R27 | Owner wants latest, we stay on 10 | High | Another "should have said" | Told now (section 7) | Owner answers |
| R28 | Reference apps are on WiX 5; v7 API differences, EULA flow | Medium | Small surprises | Short check against Salvo's recorded WiX 5 pitfalls in step 3 | Checklist done |
| R29 | Closing the setup window via Cancel leaves the process hanging | Medium | Ghost process | Cancel tests; exit paths in Main | Test passes |
| R30 | Certum or SignPath terms change (SignPath page is a draft) | Medium | Plan shifts | Re-read at application | Re-read dated |

---

## 6. Order of work

0.9.0 steps are 1 to 7. Steps 8 to 12 are the first signed 0.9.x and 1.0.0. Each step ends only when its checks pass. Follow the project's rules: one issue per step on the board, full local check on the exact commit before any push, nothing pushed that has not passed.

**1. Owner decisions and paper checks (no code; about half a day of mine, then waiting on the owner and SignPath).**
- Owner decisions first (section 7): signing identity (D4), window runtime (D2), .NET 10 or 11, update default. Owner sends the SignPath question.
- Read the OSMF EULA and the MS-RL/GPL question for the BA (D11). Write the answer.
- Read the three DS4Windows validation notes, Salvo's WiX 5 pitfall list, and the Microsoft SAC audit-policy page.
- Read the .NET 11 breaking-change list from the dotnet/docs repo.
- Done: a short note per item, committed as docs. Any "needs a lawyer" result goes to the owner.

**2. Clean base.**
- Re-pin .NET after the December patches land (see section 2).
- Go module batch (section 2) with Snowflake tests and a soak, then `build.ps1 -Update`, re-hash. Pin `windows-2025`; pin WiX tool manifest 7.0.1.
- Done: tests green; soak metrics unchanged; hashes recorded.

**3. One-day spikes, then a decision note. Measure, then build once.**
a. BA size and speed: tuned .NET 10 BA (no compression, ReadyToRun), optionally net48 for numbers. Record first window time on Windows 10 and 11 and setup size.
b. `Cache="remove"` repair, upgrade, uninstall.
c. Shared-kit shape: one-hour check whether a library project reference builds on 7.0.1; otherwise source include. How the BA reads variables, custom data and picture files.
d. Signing spike on 7.0.1 with a test certificate: sign programs, MSI, detach, sign engine, reattach, sign bundle, install in the VM, check the attached-container hash (automated, reused as the per-release gate). Include SAC audit run for the file inventory (not a zero-events result). Check the detached engine carries our product name and version.
e. .NET 11 trial branch on 11.0.1: build everything, run tests.
f. C# native-AOT launcher vs Go launcher: one-day spike, scan results compared (owner's one-off VirusTotal exception for the two tiny public builds); decide once. Confirm `launcher.yml` builds the shipped bytes.
g. SAC order test: install with SAC off, turn on, reboot, check service and app.
- Done: one decision note with numbers; D2 and the .NET choice settled (owner sees it if net48 or .NET 11 wins).

**4. Installer source (0.9.0).** Build directly into the shared shape in `sgc-shared\installer`:
- WiX MSI source with all app names as data; no `ARPSYSTEMCOMPONENT`, no `PJ_BUNDLED`; fresh UpgradeCode; remove Velopack and the vpk parts of PjPack (the MSI patching becomes plain authoring). No logic outside the MSI and the app.
- Code lives in `sgc-shared\installer` with a facts file from day one. Dummy second app and code-uniqueness check deferred to when Chappa'ai is C#.
- Move the generic inspector (MSI table reader, sums, release checks) from PjPack into sgc-shared as `Sgc.Release`, driven by a facts file (kept if cheap; otherwise after 0.9.0).
- Done: PJ MSI builds and installs; the release inspector passes; PJ contains no unshared installer code except its facts file.

**5. Themed setup window and its contract (0.9.0).**
- Custom WPF BA on sgc-shared Brand styles; contract R8; Cancel at every stage; files-in-use; downgrade block; failure log; `DisableSystemRestore`; early plain window; use `ParseCommandLine()` for `/norestart`. NO setup logic in the window (per-user first-run data belongs to the app's first run, not the BA). Test: setup-exe install state equals MSI-only state; mixed-install tests (D7).
- Accessibility pass (R14).
- Done: VM test list below passes.

**VM test list (every release; repeat on the signed build):**
- Windows 10 22H2 Home with no .NET, Windows 10 Pro, Windows 11 clean, and Windows 11 with SAC enforcing.
- Install by double-click (one permission prompt, one Apps entry); `/quiet` as SYSTEM; `/quiet` as standard user; `/passive /norestart /log`.
- MSI alone: `msiexec /qn` and Apps entry present; uninstall from Apps.
- Upgrade from the previous build with the app running and with sharing on (sharing stays on); downgrade attempt blocked.
- Repair; uninstall (service cleanup runs); Cancel at each stage; reboot-pending case.
- Light and dark; 100, 150, 225 percent; Narrator; Tab-only; high contrast.
- Package Cache size after install; no leftovers after uninstall.
- Defender scan clean (test builds not on VirusTotal).

**6. SAC and release notes (0.9.0).**
- Run the audit in the VM, record unsigned files; test whether SAC can be turned back on and write only what we saw.
- Write the plain warning: Windows will call the file unrecognised; PCs with Smart App Control on will NOT RUN unsigned Puddle Jumper at all (not only refuse to install); how to check hashes; how IT excludes by hash; signing is coming. Update `for-it-departments.md`.
- Done: notes reviewed against what the VM showed.

**7. Release 0.9.0 (owner publishes).** Release candidate scan on VirusTotal (once, for the release file only); Microsoft WDSI submission as software developer; hashes and attestation. Update the "Windows 10" wording (D10).
- Done: assets published by the owner.

**8. Signed pipeline, for the identity chosen in step 1 (first signed 0.9.x, or later if route (a)).**
- SignPath question was already sent in step 1; the full application follows 0.9.0 publication if route (a). Ask: Burn engine and bundle, `burn.exe`/`mbanative.dll`, `sgc-snowflake.exe` (our program), one deep-signing request or several, approval time. Gather third-party mentions first (forum or Tor community post, the Snowflake team's reply; the Snowflake team email is already planned for 0.9.0 publish).
- Build the CI pipeline in D4's order as separate jobs that can wait for approval; launcher built in CI; #9336 gate on every release.
- .NET and launcher decisions already recorded in step 3.
- Done: signed build installs on Windows 10 and 11 VMs; SAC audit shows zero events; `signtool verify` passes on every file including the extracted BA and the bundle.

**9. Submit and watch reputation (0.9.x).** WDSI and vendor submissions for signed files; keep the same identity and download URL.

**10. winget (1.0.0).** VM check of winget first; manifest from real registry values; `winget install --manifest`, upgrade, uninstall; submit.

**11. Update check (1.0.0).** Opt-in "Check for a newer version" (opens page), registry policy, MSI property, privacy text, doc and test changed in one commit; immutable releases on.

**12. Reuse (after PJ 1.0.0 or when each app is ready).** Chappa'ai and MALP add a facts file and a 15-line workflow. Unsigned until each is public and released. After 1.0.0: xunit v3, arm64 decision, in-app download update decision.

---

## 7. What we warn the owner about now, and what is the owner's call

### Warnings
1. Unsigned 0.9.0 will not RUN at all on Windows 11 PCs with Smart App Control on, with no "run anyway". Signing is the only real fix, and the signing identity, not the installer, decides when that happens.
2. SignPath may say no (very new, 0-star repo) or take months; it would show "SignPath Foundation" as publisher, not SGC Labs. Azure Artifact Signing is closed to individuals outside the US and Canada (quickstart, 20 Nov 2026). Certum works today for EUR 49 but shows the owner's legal name. Signing identity cannot be changed later without resetting reputation.
3. Signing does not remove warnings at once. SmartScreen needs weeks and many clean installs.
4. The Go launcher may stay flagged by a few antivirus engines even after signing. A C# rewrite has no proof of fewer flags.
5. No other popular app we found ships our exact themed-window setup on WiX 7. DS4Windows and Salvo do it on WiX 5. We are early adopters.
6. WiX has open bugs on signing a bundle and on Cancel. We test both before relying on them.
7. WiX's licence needs a one-time EULA acceptance on each PC and in CI, and there is a licence question for the setup window (D11). The fee does not apply: no revenue.
8. Windows 10 Home is outside Microsoft's support list for .NET 10 and 11. We will say "works on", not "supported".
9. Honest note on the past: the antivirus and installer problems should have been researched before the first build. This plan puts all research before work and adds spikes for every unproven point.

### Owner's decisions (in step 1, before build work)
- SIGNING IDENTITY (first and most important): (a) wait for SignPath, signed releases maybe months away; (b) register a company, Azure Artifact Signing under the brand (about US$9.99 a month, sole-trader eligibility UNVERIFIED, ask Microsoft first); (c) Certum EUR 49 with the owner's legal name on every prompt. Whether 1.0.0 waits for "signed".
- Sending the SignPath pre-application question now (free, answer decides the route) and any email to the Snowflake team (messages in the owner's name; ask before sending).
- One-off exception to scan both tiny launcher builds (Go and C#) on VirusTotal.
- Setup window runtime: .NET 10 (about 120 to 150 MB) vs .NET Framework 4.8 (about 100 MB, fast, not latest .NET), after step 3 numbers.
- Accepting the WiX EULA on the dev PC and CI (accepting terms is the owner's act).
- Publishing 0.9.0 and later releases; winget submission; making Chappa'ai and MALP public (needed for free signing).
- .NET 10 or 11 (my recommendation: 10 for 0.9.0, because the support end date is the same and WPF gains nothing (the CPU-floor and "no patch yet" arguments are withdrawn); trial it on 11.0.1 in step 3; if the trial is clean, move once before signing). The owner's "latest of everything" rule leans to 11, so this is theirs.
- BA runtime only if the net48 numbers beat the tuned .NET 10 BA by a lot (D2).
- Update check default: on (notify only, one GitHub request) vs a no-network "this version is N months old" notice. My recommendation: the notice plus an on-by-default notify-only check can wait for your call; either beats "off", which leaves beginners unpatched.
- Whether to ask Antigravity (Gemini) for anything: only fresh-eyes wording of the release warning text.

---

## 8. Open questions and how each is answered

| Question | How it gets answered | Step |
|---|---|---|
| Does MS-RL or the OSMF EULA limit a GPL-or-later setup window that references the BA API? | Read the licences; plain-language note; owner decides if unclear | 1 |
| Can SignPath sign a Burn engine and bundle (two requests), accept `burn.exe`/`mbanative.dll`, and sign `sgc-snowflake.exe`? | Ask in the application | 8 |
| How long does SignPath take, and is a draft-page change likely? | Application reply; re-read terms | 8 |
| Can a sole trader pass Azure organisation validation? | Ask Microsoft support before paying | before any Azure spend |
| Can Certum sign unattended in CI? | Ask Certum or test | only if fallback |
| Does a freshly signed publisher pass SAC? Field reports conflict ([Q&A 1](https://learn.microsoft.com/en-us/answers/questions/5791210/application-signed-and-blocked-by-smart-app-contro), [Q&A 2](https://learn.microsoft.com/en-us/answers/questions/6086348/trusted-signing-validly-signed-installer-blocked-b)) | VM test with the signed build and SAC audit | 3d, 8 |
| Can SAC be turned back on without a reset? (Support page says yes on recent updates, except if diagnostic data was off or in S mode) | Test the toggle in the VM | 6 |
| Does detach/sign/reattach/sign work on 7.0.1 with our BA (#9336)? | Signing spike; hash check | 3d |
| Does a library-to-library project reference work on 7.0.1; how does the BA read custom data and pictures? | One-day spike | 3c |
| Does `Cache="remove"` break repair? | VM test | 3b |
| First-window time on Windows 11 with tuned .NET 10 BA, and with net48? | Measure | 3a |
| .NET 11 breaking changes, WPF0001 on 11, WPF-UI/H.NotifyIcon/TraceEvent/Costura on 11? | Read the list; trial branch build and tests | 1, 3e |
| Does `launcher.yml` build the exact shipped launcher bytes? | Read workflow, compare hashes | 8 |
| Are `wix burn extract` or `/layout` usable for the sums script on our bundle? | Test | 4 |
| What are the real ASR prevalence thresholds and does a signature exempt a file? | Not published; test in a Defender-managed VM if possible; otherwise doc as unknown | 6 |
| Do GitHub release digests exist for old assets? | Irrelevant for new releases; skip | none |
| Does Chappa'ai's bridge or service name clash with PJ's? | Read when Chappa'ai starts (private; not read here) | 12 |
| Azure price from the official pricing page (placeholders shown)? | Azure pricing calculator before budgeting | before any Azure spend |
| Installer technology of closed-source apps (NordVPN, Discord and others)? | Not needed; leave UNVERIFIED | none |

---

## Review notes (independent critique, 8 Dec 2026)

Technology verdict accepted: WiX 7.0.1 MSI plus Burn bundle with our WPF window stays. Re-checked on the web today: Azure individuals US/Canada only (quickstart, 20 Nov 2026), WiX adds ARPSYSTEMCOMPONENT by itself (ProcessMsiPackageCommand.cs), `ParseCommandLine()` handles norestart (BootstrapperCommand.cs), releases-index still 10.0.15 / 11.0.0, and `sgc-snowflake.exe` is our own module (local go.mod, 7,078 lines).

1. Signing decided too late: ACCEPTED. Moved to step 1 as the owner's first decision (D4); SignPath question sent now; 1.0.0 no longer tied to "signed".
2. SAC blocks running: ACCEPTED. R1, release notes and a SAC-on-after-install VM test (3g) updated; the "turn back on" reading stays INFERENCE until tested.
3. snowflake exe contradiction: ACCEPTED (verified locally). Described as our program, signed, never shipped unsigned.
4. Logic in the setup window: ACCEPTED. Window is a face only; state-comparison test added (R31).
5. PJ_BUNDLED unnecessary: ACCEPTED (verified in WiX source). Removed; mixed-install tests added.
6. One spike cannot clear #9336: ACCEPTED. Per-release gate (R32); engine metadata check added.
7. Launcher decision deferred: ACCEPTED. Spike moved to step 3; VirusTotal exception is the owner's call.
8. D2 size rule set to fail: ACCEPTED. Now a straight owner choice with numbers from step 3; ~105 MB target dropped.
9. .NET versions stale / CPU-floor argument: ACCEPTED. Re-pin in step 2, trial on 11.0.1; CPU argument withdrawn (cited MS page not re-read by me; I accept it as the critique quotes it).
10. Unpatched service: ACCEPTED as owner decision; 1.1 verification design fixed now.
11. 0.9.0 scope too big: ACCEPTED in part. Dummy app and uniqueness check deferred; shared-kit code and facts file kept from day one.
12. `/norestart` mostly exists: ACCEPTED (verified). Use `ParseCommandLine()`.
13. MSIX reason wrong: ACCEPTED. Reason corrected; paper check only under route (a).
14. SignPath publisher name: ACCEPTED. In D4 and owner decision.
15. 3 to 4 approvals per release: ACCEPTED. Separate jobs that can wait; one-deep-signing question stays UNVERIFIED.
16. CI cost fear misplaced: ACCEPTED (docs link from critique; matches the repo being public).
Low items: fresh UpgradeCode ACCEPTED (dev PC and VMs uninstall by hand). Azure country-list disagreement ACCEPTED, confirm with Microsoft before spend. Arm and accessibility unchanged.
Rejected: none. One softening: the critique's "very probably refuse" for SignPath is a judgement from our own research, not a verified fact, so R5 is raised to High rather than Certain.
Not verified by me or the critique: Go, pion, GitHub Actions, H.NotifyIcon and test-tool versions in section 2 (read earlier on 8 Dec; re-check when re-pinning in step 2).

---

## Decisions after review (8 Dec 2026)
- Signing: SignPath Foundation, applied for later once there is a public footprint (PuddleJumper#110). 0.9.x ships unsigned. Certum, Azure and forming a company are rejected.
- D11 settled: WiX v7 stays. The setup window carries a GPLv3 section 7 additional permission for WixToolset.BootstrapperApplicationApi and mbanative.dll (wording on PuddleJumper#109); the API DLL stays a separate payload file (ExcludeFromSingleFile). Details: wix-gpl/check.md.
- The Burn engine carries our product name, company and version (checked on the 0.9.150 test setup). No SignPath-signed Burn bundle exists anywhere yet: prove it with SignPath's test certificate; fallback is the Open-Shell layout (signpath-burn/check.md).
- The OSMF EULA is acceptable (free app, no fee).
- No IT-department work: releases offer one download, the setup .exe. The MSI exists only inside the bundle; no separate MSI asset, no msiexec/Group Policy/Intune tests, no for-it-departments.md work. Silent install of the setup .exe stays, for winget. This overrides "two files" in section 1 and the IT items in sections 5 to 7.
- Update check (owner, 8 Dec 2026: "yes to checking for updates"): on by default, notify only, one daily request to GitHub; PuddleJumper#111, release 0.9.1. 0.9.0 ships without it, as its docs and test say.
- .NET 11 (owner, 8 Dec 2026: "Go with .net 11 now, if we're going to do it we may as well early"): every repository moves to net11.0-windows, SDK 11.0.100, before the installer work; sgc-shared#43.
- Owner, 8 Dec 2026 evening: 0.9.0 ships the WiX installer AND the themed setup window (PJ#52 moved to 0.9.0). Signing does not hold back 1.0.0 ("Signing comes when it comes"). The Tor Project offer goes unsigned after 0.9.0 (PJ#38). The mark is final. Untracked plan items filed: PJ#112 (Go modules), PJ#113 (Smart App Control), sgc-shared#45 (launcher Go vs C#; trial source in launcher-spike\). This file is not in git: the issues and the repos' docs are the record.
