<!-- SPDX-License-Identifier: GPL-3.0-or-later
     Copyright (C) 2026 SGC Labs contributors -->

# Versions of everything: PuddleJumper + sgc-shared (read 2026-12-08)

All "latest" values below were read from the URL given, today (2026-12-08). Anything marked UNVERIFIED was not confirmed.

## 1. Inventory: pinned now vs latest stable

| Item | Pinned now (file) | Latest stable today (source) | Gap |
|---|---|---|---|
| .NET SDK | 10.0.404, rollForward latestFeature (global.json, both repos) | 10.0 line: SDK 10.0.404 / runtime 10.0.15 (2026-11-10); 11.0: SDK 11.0.100 / runtime 11.0.0 (2026-11-10). https://raw.githubusercontent.com/dotnet/core/main/release-notes/releases-index.json | 10 line current. 11 not adopted. No 11.0.1 yet today (index still shows 11.0.0) |
| Target framework | net10.0-windows (Directory.Build.props) | net11.0-windows exists | one major behind |
| C# | LangVersion latest (=C# 14 with the 10 SDK; my inference, UNVERIFIED) | C# 15, default for net11.0 on the 11 SDK. https://learn.microsoft.com/en-us/dotnet/csharp/whats-new/csharp-15 | LangVersion latest means installing the 11 SDK alone moves the compiler |
| WPF | in-box with .NET 10 | WPF 11 ships with .NET 11 | see section 3 |
| Go toolchain | 1.27.4 (snowflake/build.ps1, host/go.mod) | 1.27.4 (2026-11-10); 1.27.0 was 2026-08-19; 1.26.11 also current. https://go.dev/doc/devel/release | none |
| Snowflake proxy lib | v2.15.4 (host/go.mod, UPSTREAM.txt) | v2.15.4, tagged 2026-11-18; proxy.golang.org shows it as highest. https://gitlab.torproject.org/tpo/anti-censorship/pluggable-transports/snowflake/-/tags?format=atom | none. Its own go.mod says go 1.26.10 |
| pion/webrtc/v4 | v4.2.18 | v4.2.29 (2026-11-22). proxy.golang.org | 11 patches |
| pion/ice/v4 | v4.4.1 | v4.4.10 (2026-12-02) | 9 patches |
| pion/dtls/v3 | v3.1.14 | v3.1.16 | 2 |
| pion/sctp | v1.11.1 | v1.12.2 | one minor |
| pion/transport/v4 | v4.1.0 | v4.1.3 | 3 |
| miekg/dns | v1.1.72 | v1.1.74 | 2 |
| golang.org/x/crypto | v0.59.0 | v0.60.0 (2026-12-04) | 1 minor |
| golang.org/x/net | v0.62.0 | v0.63.0 | 1 minor |
| golang.org/x/sys | v0.50.0 | v0.50.0 | none |
| prometheus/client_golang | v1.25.0 | v1.25.0 | none |
| gorilla/websocket | v1.5.3 | v1.5.3 (2024-06-14, unmaintained pace but latest) | none |
| System.Management (Core) | 10.0.15 | 11.0.0 exists (the 10.x line is 10.0.15). nuget flat container | follows TFM |
| H.NotifyIcon.Wpf (App) | 2.4.1 | 2.4.1 stable; 2.5.0-dev.2 is pre-release | none |
| Velopack (App) + vpk tool | 1.2.161 | 1.2.161 stable (2026-09-29); 1.3.39-g8d2844f pre-release (17 Oct). https://github.com/velopack/velopack/releases | none; to be removed when WiX replaces it |
| Microsoft.NET.Test.Sdk | 18.12.0 | 18.12.0 | none |
| coverlet.collector | 10.1.1 | 10.1.1 | none |
| xunit | 2.9.3 | xunit 2.9.3 is the last v2 on nuget; xunit.v3 4.0.4 is the current line | v2 vs v3 |
| xunit.runner.visualstudio | 4.0.2 | 4.0.2 | none (v3 needs >= 3.0.0, met) |
| WiX (planned) | 7.0.1 spike | 7.0.1 (2026-10-26). https://github.com/wixtoolset/wix/releases | none |
| WixToolset.BootstrapperApplicationApi (planned) | 7.0.1 spike | 7.0.1 (nuget; targets net462, netstandard2.0, native; needs licence acceptance, OSMFEULA.txt) | none |
| actions/checkout | v7.0.1 pinned SHA | v7.0.1 (2026-07-20) | none |
| actions/setup-dotnet | v6.1.0 | v6.1.0 (2026-11-03) | none |
| actions/upload-artifact | v7.0.2 | v7.0.2 (2026-10-07) | none |
| dependabot/fetch-metadata | v3.1.0 | v3.1.0 | none |
| Runner image | windows-latest, ubuntu-latest | windows-latest = Windows Server 2025 (also windows-2025, windows-2025-vs2026); windows-2022 exists. https://raw.githubusercontent.com/actions/runner-images/main/README.md | -latest moves with 1-2 months notice; pin windows-2025 |
| SignPath action (planned) | not yet | github-action-submit-signing-request v2 (2025-10-23) | n/a |

Not used by PJ today (checked): WPF-UI, TraceEvent (nuget latest 4.0.2, WPF-UI 4.3.0), Costura (6.2.0), Windows App SDK (not referenced in any csproj; not researched further, UNVERIFIED relevance).

The repos are already almost entirely on latest. The real decisions are .NET 11, the Go module drift, xunit v3 and the installer toolchain.

## 2. .NET 11: released, but is it worth targeting now?

Verified facts:
- .NET 11 GA 2026-11-10, STS, 11.0.0, SDK 11.0.100, end of support 2028-11-14. https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core (read today).
- .NET 10: LTS, GA 2025-11-11, latest 10.0.15 (2026-11-10), end of support 2028-11-14. Same end date as 11. So 11 buys NO extra support time.
- .NET 9 and 8 went out of support 2026-11-10.
- Next major (.NET 12): not on the page. Pattern suggests Nov 2027 LTS. That is an inference, UNVERIFIED.
- Visual Studio 2026 18.12 needed for .NET 11 SDK. https://learn.microsoft.com/en-us/dotnet/core/install/windows

What .NET 11 adds that touches us:
- C# 15: collection expression arguments, union types, closed hierarchies, extension indexers, labeled break/continue (https://learn.microsoft.com/en-us/dotnet/csharp/whats-new/csharp-15). Nice, nothing we need.
- Runtime async no longer preview on net11.0. Not needed for a tray app.
- WPF 11: the only documented changes (page marked RC1, updated 2026-09-18) are bug fixes: ijwhost.dll now included in self-contained WPF publish, DWM-failure crash prevention, Fluent window backdrop fixes on Windows 10, a WeakEventTable fix. https://learn.microsoft.com/en-us/dotnet/desktop/wpf/whats-new/net110 . No new controls or ThemeMode graduation listed.
- SDK: nothing that changes our build (NativeAOT CLI, test CLI features, `--min-publish-age-hours` for nuget sources).
- Process APIs (StartSuspended, run-and-capture) are new; irrelevant today.

What .NET 11 costs:
- Hardware floor raised to x86-64-v2 (needs POPCNT, SSE4.2, CX16). Fails to start with "The current CPU is missing one or more of the baseline instruction sets." Docs say this matches every CPU officially supported by Windows 10/11, so effect is tiny. https://learn.microsoft.com/en-us/dotnet/core/compatibility/jit/11/minimum-hardware-requirements . Our audience (beginners with old PCs, censored regions) is the one most likely to have old hardware, so that is a nonzero risk. Note a self-contained app carries the runtime, so the floor applies to our users, not just to developers.
- Only 4 weeks old, no servicing release yet.
- Dependabot rules currently ignore System.* major bumps (by design) and would need updating.
- Breaking-change index page (learn.microsoft.com/dotnet/core/compatibility/11.0) returned 404 for me: I could NOT review the full .NET 11 breaking change list. UNVERIFIED. Must be read before a move.

Windows 10 reality check (important for the "Windows 10 and 11 incl. Home" promise):
- Microsoft's .NET Windows table lists Windows 10 supported only as 21H2 / 1809 / 1607 LTSC and Enterprise, for both .NET 10 and 11. https://learn.microsoft.com/en-us/dotnet/core/install/windows (updated 2026-12-04).
- Windows 10 Home/Pro 22H2 support ended 2025-10-14/15. https://learn.microsoft.com/en-us/lifecycle/products/windows-10-home-and-pro
- Our self-contained build ran on a Windows 10 Home VM in the spike, so it works in practice; but it is not a Microsoft-supported combination and no Windows 10 Home user can be promised fixes from upstream. Wording in docs should be "works on Windows 10", not "supported".
- Consumer ESU end date: not checked, UNVERIFIED.

Option to get the C# 15 compiler without moving the runtime: install SDK 11, keep net10.0 TFM, LangVersion latest gives C# 15. Union types need runtime types (UnionAttribute is listed under .NET 11 libraries), so only some C# 15 features would work on net10. UNVERIFIED which. Not recommended.

Recommendation: ship 0.9.0 on .NET 10.0.404/10.0.15 (the latest of its line, same support end as 11). Make a throwaway branch moving to net11.0 now to measure (WPF, tests, size, first-start time, Defender/VirusTotal), and decide at the 1.0.0 gate, after the first 11.0.x servicing release exists. If the owner overrules ("always newest"), the move is cheap: change TargetFramework, global.json, System.Management 11.0.0, rebuild, rerun the full check, rebuild the spike BA. Because everything is self-contained, no end-user prerequisite changes either way.

## 3. WPF, Fluent, ThemeMode

- Fluent theme arrived in .NET 9; ThemeMode (Light/Dark/System/None) is available. Setting ThemeMode in XAML works; setting it in code was experimental (WPF0001) as of .NET 9 docs (read today). https://learn.microsoft.com/en-us/dotnet/desktop/wpf/whats-new/net90
- .NET 10 docs (updated 2026-02-10): "Fluent UI style support is still in progress"; added DatePicker, GridSplitter, GridView, GroupBox, Hyperlink, Label, NavigationWindow, RichTextBox, TextBox styles; Grid short form `ColumnDefinitions="1*, Auto"`; MessageBox new buttons. https://learn.microsoft.com/en-us/dotnet/desktop/wpf/whats-new/net100
- .NET 11 WPF: bug fixes only (above). Whether WPF0001 is still raised in 11: not stated, UNVERIFIED.
- PJ already uses its own Brand styles (sgc-shared Sgc.Shell/Design). Because the owner wants a custom graphics suite for 1.0.0, do not adopt in-box Fluent. Optionally use ThemeMode=System only if the custom dictionaries are removed: not recommended. System accent colour keys (SystemColors.AccentColor*) work without Fluent and could feed the brand later.
- Windows App SDK / WinUI 3: not evaluated. Not a fit for this move (WPF code base, single-file self-contained). UNVERIFIED current version.

## 4. WiX and the bootstrapper

- WiX 7.0.1 is current (2026-10-26); 7.0.0 was 2026-04-06; RC1/RC2 Feb/Mar 2026; 6.0.2 was 2025-08-28. https://api.github.com/repos/wixtoolset/wix/releases
- The binary release requires acceptance of the OSMF EULA; source is free. Fee scope ($10k revenue threshold) is from the task text, not re-verified by me against the OSMF page.
- WixToolset.BootstrapperApplicationApi 7.0.1 targets .NET Framework 4.6.2 and netstandard2.0 plus a native layer (depends on WixToolset.DUtil 7.0.1); a .NET 10/11 self-contained BA is therefore outside the "designed" path; the spike showed it works. https://api.nuget.org/v3-flatcontainer/wixtoolset.bootstrapperapplicationapi/7.0.1/wixtoolset.bootstrapperapplicationapi.nuspec
- Open Burn bugs I saw (first 5 of the burn label, 2026-12-08): #9302 cancelling with non-vital MSI packages does not roll back; #9296 cancelling leaves the process hanging after closing; #9336 bundle manifest hash for WixAttachedContainer does not match the built exe; #9320 containers not parallelised; #9001 burn fails to elevate (v5). https://github.com/wixtoolset/issues/issues . Test Cancel in the themed setup window, and the attached-container hash (matters if the bundle is signed after build: signing a Burn bundle needs the engine detached and reattached; WiX provides `wix burn detach/reattach` in v4+; UNVERIFIED for v7 details).
- WiX release notes page (docs.firegiant.com/wix/whatsnew/releasenotes/) could not be read in full via the fetch tool (144k chars). v6 to v7 differences UNVERIFIED beyond the release pages.
- Velopack for comparison: stable 1.2.161 (2026-09-29, one fix for the OS-architecture check). Pre-release 1.3.39 (17 Oct) adds `--noStub` to omit the Windows launcher stub, fixes MSI uninstall cleanup and preserving user data on MSI upgrade, and Azure Trusted Signing management. https://github.com/velopack/velopack/releases . The stub is what 10/73 engines flagged; `--noStub` is a possible fallback if WiX fails, but it is a pre-release.
- Removing Velopack: PuddleJumper.App.csproj references Velopack 1.2.161, .config/dotnet-tools.json pins vpk 1.2.161, tools/PjPack wraps vpk. All go with the move (the Dependabot "app-libraries" group names Velopack*, vpk too).

## 5. Signing programs (affects what we build)

- SignPath Foundation: free OSS terms page is marked draft; needs an OSI licence without commercial dual licensing for all components, no malware/PUA, build from source in a verifiable automated way, manual approval per release, MSI given as an example of a package that may contain unsigned upstream DLLs; Burn bundles and nested signing not addressed. https://signpath.org/terms . Whether it can sign a Burn bundle plus its inner MSI plus the BA exe: UNVERIFIED, ask SignPath before building around it. GitHub action: SignPath/github-action-submit-signing-request v2 (2025-10-23).
- Azure Artifact Signing (renamed Trusted Signing): per a web search summarising Microsoft's quickstart, individual developers must be in the US or Canada for Public Trust; organisations in more countries listed. Secondhand (search summary), UNVERIFIED against the quickstart page. For an individual elsewhere, expect to be ineligible. https://learn.microsoft.com/azure/artifact-signing/quickstart
- Consequence for AV problem: upstream burn.exe is unsigned (from task), so signing the final bundle is what makes the engine stub carry our signature. Plan signing before judging AV results; an unsigned build will keep being flagged by ML engines (Go launcher flagged by 4 ML engines).

## 6. Go and Snowflake

- Go 1.27.4 is latest; 1.27 and 1.26 are the supported majors; each major is supported until two newer ones exist. https://go.dev/doc/devel/release . 1.27.4 fixed cgo, go command, compiler, linker and net/http security issues (2026-11-10).
- Snowflake v2.15.4 (2026-11-18) is the newest tag (v2.15.0..3 in Oct, v2.14.x Jun). Upstream requires go 1.26.10 minimum, so our 1.27.4 is fine.
- Module drift listed in section 1. Pion packages release often; upgrading beyond what Tor tested in 2.15.4 gives security/bug fixes but is untested by Tor. Dependabot already files monthly Go PRs; changes must also refresh snowflake\SHA256SUMS and SOURCES.sha256 (build.ps1 -Update), which is the reproducible-build gate.
- AV angle: the unsigned Go launcher is flagged by 4 ML engines regardless of Go version. Newer Go does not fix ML heuristics.

## 7. Test tools

- xunit 2.9.3 is the last v2 on nuget; xunit.v3 4.0.4 is current (needs .NET 8+, Exe output type, no async void, package renames, runner.visualstudio >= 3.0.0). https://xunit.net/docs/getting-started/v3/migration . Whether v2 gets more releases: not stated, UNVERIFIED.
- Microsoft.Testing.Platform 2.5.3 on nuget; .NET 11 `dotnet test` templates default xunit v3 to MTP. 
- coverlet.collector 10.1.1 and Test.Sdk 18.12.0 are current.

## 8. Recommended order (each step = one full local check, then one CI run)

1. Pin the CI runner: windows-2025 instead of windows-latest (no risk; stops surprise image moves). Ubuntu jobs: ubuntu-24.04 pin is optional, UNVERIFIED which label is current.
2. Go modules bump in one batch (pion/*, x/crypto, x/net, miekg/dns), run snowflake tests, soak, `build.ps1 -Update`, check VirusTotal on the new exe. Risk low-medium (WebRTC). Do not mix with installer work.
3. WiX 7.0.1 installer + BA as already spiked; remove Velopack, vpk, PjPack's vpk logic. Add .NET 11-vs-10 decision afterwards, because the BA is a self-contained .NET app of its own (58 MB) and its size depends on the runtime chosen.
4. .NET 11 trial branch, measured, decision at the 1.0.0 gate (section 2).
5. xunit v3 after 1.0.0 (nothing user-visible; touches every test project and the build-output tests).
6. Watch list: WiX 7.0.x, Velopack 1.3 (only if falling back), Snowflake 2.15.x, .NET 11.0.1+, SignPath terms leaving draft.

## 9. Why the antivirus problem was foreseeable (for the retrospective)

- Unsigned launcher stubs and self-extracting or Go-built small binaries are the classic ML false-positive profile; the earlier choice of Velopack's launcher plus a Go launcher put two such files in the package. Burn's unsigned engine is a third. Signing, not tool choice, is the lever. Plan: sign every executable from CI, submit each release to Microsoft's false-positive portal, and keep binaries few. This paragraph is my analysis, not a sourced claim.
