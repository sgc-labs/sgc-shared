# Binaries and languages: what we ship, and whether to consolidate

Researched 2026-12-08. Local repos read-only (Chappa'ai and MALP read only; nothing quoted from them below except language counts). Every web claim has a URL; "read 8 Dec 2026" unless noted. UNVERIFIED marks what I could not confirm.

## 1. What we ship today (PuddleJumper dist/PuddleJumper/publish, 5 Dec build)

| File | Language | Size | Why it exists |
|---|---|---|---|
| PuddleJumper.App.exe | C# WPF, .NET 10 self-contained single file | 58.8 MB | The tray app (runs as the person) |
| PuddleJumper.Elevated.Helper.exe | C# .NET 10 self-contained single file, WinExe | 38.0 MB | Does everything that needs administrator rights (service set-up/remove, settings, QoS limit, firewall rule) over a pipe |
| PuddleJumper.Elevated.exe | Go 1.27, ~400 lines, only `syscall` and `unsafe` (lib/sgc-shared/src/Sgc.Launcher/main.go, committed prebuilt as sgc-launcher.exe 1.3 MB, hash-pinned, built twice by build.ps1, resources copied from the helper = 2.6 MB shipped) | 2.6 MB | The "launcher": what the UAC prompt names; starts the helper with a fixed environment |
| snowflake/sgc-snowflake.exe | Go 1.27.4: Tor's Snowflake proxy library plus our own ~7,000-line host (snowflake/host: service, status page, config, caps) | 14.7 MB | The service that is the product |
| + 4 WPF native DLLs | C/C++ (Microsoft) | ~8 MB | WPF needs them beside the exe on purpose |
| setup .exe (spike) | WiX Burn engine + WPF bootstrapper app (.NET self-contained) | 152 MB total vs 96 MB MSI | Themed installer |

So today: two languages we write (C#, Go), one shared toolchain pin each. Go is needed for the proxy no matter what we do with the launcher.

## 2. Why the Go launcher exists (from docs/elevated-helper.md "The launcher" and main.go)

Measured by the project on 4 Dec 2026 (Win 11 build 26100): Windows gives an elevated program the person's own HKCU\Environment variables. A program running as the person can set `CORECLR_PROFILER_PATH`, `DOTNET_GCPath`, `COREHOST_TRACEFILE`, `DOTNET_EventPipeOutputPath` and similar, and the .NET host/runtime reads them BEFORE any managed code runs. The project showed the helper loading a library from a person-writable folder as administrator and writing files where the environment said. Setting a flag in the helper (StartupHookSupport=false) closes only the startup-hook case; the profiler, GC path and host trace are read before any of the app's own config. So the fix is a program that starts first and reads nothing from the environment.

What the launcher does (read in main.go, line numbers not needed):
1. `SetDefaultDllDirectories(System32)`. Reads no environment, current folder, PATH or file but the helper.
2. Sets its own token's default DACL (SYSTEM+Administrators full, the logon SID SYNCHRONIZE only, owner read-only) so the helper's threads and everything the helper starts (sc.exe, netsh.exe) cannot be ended or have their exit code chosen by the person's programs (fixes Chappaai#291).
3. Starts `<name>.Helper.exe` by full path with the same command line, a hand-built environment (ComSpec, PATH=System32;Windows, PATHEXT, SystemDrive, SystemRoot, TEMP/TMP = Windows\SystemTemp, windir, `DOTNET_EnableDiagnostics=0`), mitigation policy (no extension points, no remote images, no low-integrity images, System32-first), a per-process DACL for the helper, no inherited handles, no job.
4. Keeps only a SYNCHRONIZE+QUERY_LIMITED handle, waits, returns the helper's exit code (3 = launcher itself failed).
5. The app's pipe check (ElevatedLauncher.IsTheHelper) knows the pipe client is the launcher's child (parent PID + start time).

Why Go (their stated reason): the repo already pins Go by hash and builds reproducibly; Go's runtime loads Windows libraries from System32 only; nothing it reads from the environment names a file (only GODEBUG, GOGC, GOMEMLIMIT, GOMAXPROCS, GOTRACEBACK, which can only slow or stop it). Known unfixable gap in the docs: Go's runtime exits 2 for a bad GOMEMLIMIT, so a launcher failure cannot always be told from "helper refused".

Why the helper is separate from the app (docs): the app runs un-elevated as the person; elevated code must be a console-less, WPF-free program whose entire Main is `ElevatedEntry.RunAsync(args, allowlist)`; the app and helper check each other over an anonymous-client pipe; the helper refuses to run unless it is in an admin-only folder with an admin-only tree. Merging helper into the App exe would put WPF and its 8 MB of native DLLs into an elevated process, defeat the "nothing but our allowlisted operations" structure, and still need the launcher. Do not merge.

sgc-snowflake.exe: Tor Project's Go library plus our own Go host linked in one binary. It must stay Go (the proxy is Go code; porting the host to C# would split it into a C# service plus a Go child process: more files, more AV surface, more bugs).

## 3. Chappa'ai and MALP language mix (local counts, excluding .build, probes, obj, bin)

- Chappa'ai (private): Chappaai.ps1 is a 10,624-line PowerShell widget; 28 PowerShell tools in tools/ run elevated today (Tor-*.ps1, Snowflake-*.ps1, Install-Chappaai.ps1...); 227 C# files; Go in snowflake/ (same proxy as PJ's, sources hash-pinned); 8 Python probe scripts, 5 .cmd, 1 .vbs (probes/dev, not shipped, UNVERIFIED which are shipped).
- docs/plan-chappaai-exe.md (4 Dec 2026): the plan is explicit: a C# .exe (WPF, .NET 10 self-contained) "replaces the widget's relay part, every elevated tool and the PowerShell installer"; Chappaai.ps1 keeps running unchanged until a parity check passes, then is retired (Phase F). Its elevated work goes through the same shared helper+launcher design. So the stated plan already is "C# everywhere except the Go proxy"; PowerShell is a transitional language there.
- MALP (private, early): 175 C# files, 31 PowerShell files (build/test tooling, UNVERIFIED which ship), 3 Go, 5 Python (tools, UNVERIFIED).

## 4. Can the launcher be C# NativeAOT? Evidence

### Official facts
- Native AOT limitations (https://learn.microsoft.com/en-us/dotnet/core/deploying/native-aot/, updated 2026-12-03): no dynamic loading, no Reflection.Emit, "Windows: No built-in COM", implies trimming; needs Visual Studio "Desktop development with C++" on Windows. Windows x64, Arm64 and x86 supported from .NET 9.
- Native AOT security (https://learn.microsoft.com/en-us/dotnet/core/deploying/native-aot/security, 2025-12-03): no runtime code generation; CET shadow stack on by default on Windows; Control Flow Guard opt-in (`ControlFlowGuard=Guard`).
- Diagnostics (https://learn.microsoft.com/en-us/dotnet/core/deploying/native-aot/diagnostics, 2025-04-04): EventPipe is optional and compiled in only with `EventSourceSupport=true`.
- Source read in dotnet/runtime main: NativeAOT config reads `DOTNET_<name>` environment variables (RhConfig.cpp: prefix DOTNET_, no COMPlus_) and GC settings come through the same lookup (gcenv.ee.cpp); nativeaot CMakeLists defines no FEATURE_STANDALONE_GC and no profiler features (https://raw.githubusercontent.com/dotnet/runtime/main/src/coreclr/nativeaot/Runtime/RhConfig.cpp, .../CMakeLists.txt). No hostfxr, hostpolicy, runtimeconfig.json or startup-hook machinery exists in a NativeAOT exe.

### My own measurement (scratchpad aot-trial, .NET SDK 10.0.404, ILCompiler 10.0.15, VS 18 Build Tools; 8 Dec 2026)
A minimal WinExe with two kernel32 P/Invokes (no BCL console/IO), PublishAot, InvariantGlobalization, no symbols:
- Size 859,136 bytes (0.84 MB) vs Go launcher 1.3 MB before resources.
- Run with CORECLR_ENABLE_PROFILING=1, CORECLR_PROFILER_PATH, DOTNET_STARTUP_HOOKS, DOTNET_ROOT, DOTNET_GCName, DOTNET_GCPath, DOTNET_EnableEventPipe, DOTNET_EventPipeOutputPath, COREHOST_TRACE and COREHOST_TRACEFILE all pointing to nonexistent/our paths: exit code was the expected 7, no trace or event file written, no library load attempted. (Absence of loading proven only for a probe with these names, not by a code audit.)
- DOTNET_GCgen0size junk: ignored. `DOTNET_GCHeapHardLimit=1000` made it fail to start (exit -1): the same class of "person can stop it, cannot make it load code" that Go has with GOMEMLIMIT.
- Start time: 50 sequential Start-Process launches took 955 ms total (includes PowerShell process-start overhead, so under ~19 ms each).
- Not signed (as expected). Not scanned on VirusTotal: our rule is test builds stay off VirusTotal, so AV rate of this file is UNVERIFIED.
- Conclusion: for the specific threat the launcher exists for, a NativeAOT program gives the same property (nothing the person's environment names is loaded) with a different, narrower set of environment-readable knobs (DOTNET_ GC and thread-stack settings only). A C# launcher would need to be audited for knob list on each runtime update; Go's list is fixed by the pinned toolchain. Both have a DoS-only knob set.

### AV false positives: NativeAOT vs Go
- Go on Windows: long-running ML false positives (Wacatac!ml, Bearfoos!ml). microsoft/go issue 1255 (opened 2024-06-27, still open on 8 Dec 2026): the Go team says it cannot fix them in the toolchain, advises code signing and per-release submission to Microsoft's portal, reporter found signing helped little; garble obfuscation made it worse (https://github.com/microsoft/go/issues/1255).
- NativeAOT: dotnet/runtime issue 33745 (closed "not planned" 2025-08-02): maintainer reports many AOT false positives, .NET 9 merged `.managedcode`/`hydrated` sections into standard sections (PR 106012, 2024-08-06) and said that "significantly" reduced detections with some vendors (2024-10-22); .NET 8 workaround `/merge:.managedcode=.text`; Aug 2025 maintainer: "I don't think there's anything we can reasonably do to make all AVs happy"; signing and submission were what reporters used (https://github.com/dotnet/runtime/issues/33745). Dylan Beattie, Dec 2024: .NET 9 AOT binary inside a ZIP flagged Wacatac.B!ml (https://dylanbeattie.net/2024/12/09/dotnet-9-aot-zip-file-windows-defender-false-positives.html). Malware authors use AOT too, which increases scrutiny (https://www.cyderes.com/howler-cell/reverse-engineering-net-aot-malware, https://events.aavar.org/avar2025/?p=10343).
- No head-to-head Go vs NativeAOT vs C measurement for a benign launcher exists that I found (searched; a Rust forum report and one academic note only). Both languages are on record as flagged. Our own data point: the Go launcher got 4 of 73 ML engine hits, the helper (.NET single file) and sgc-snowflake.exe 1 each, the Velopack stub 10 (all from the 0.9.99 VirusTotal run in the task brief). That ordering says "small unsigned exe with process-creation and token APIs" is itself suspicious to ML engines regardless of language: a NativeAOT version would import the same CreateProcessW, SetTokenInformation, UpdateProcThreadAttribute (Go resolves these dynamically via LazyDLL, NativeAOT P/Invoke binds them in the import table, which may make them MORE visible; UNVERIFIED, test needed).
- Takeaway: switching language is not a proven way to lower detections; signing + vendor submission is the lever the maintainers themselves point to, and it applies to every exe whatever the language.

## 5. What blocks making the HELPER NativeAOT (the bigger idea: kill the launcher and the 38 MB helper)

If the helper were NativeAOT, there would be no .NET host or profiler to hijack, so the launcher's first reason (environment) mostly disappears. Reading PuddleJumper.Core and Sgc.Core:
- `WindowsHomeNetworkBlocks.cs` uses `dynamic` over `Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FwPolicy2"))`: late-bound IDispatch, which Native AOT does not support (no built-in COM, `dynamic` needs the DLR). Needs rewriting with ComWrappers source-generated COM interfaces or raw vtable calls (https://learn.microsoft.com/en-us/dotnet/standard/native-interop/comwrappers-source-generation).
- `PuddleJumper.Core` references `System.Management` 10.0.15 (WMI) for the QoS speed limit (`WindowsSpeedLimits.cs`). I found no statement that System.Management is AOT/trim compatible (UNVERIFIED; it uses reflection and COM internally, so I expect trim warnings). Replace with direct COM to WMI or the registry/QoS policy route.
- JSON message protocol, strict duplicate-key reader, reflection use in SnowflakeGeoIpManifest.cs: need source-generated System.Text.Json or hand parsing.
- The launcher's second job (token default DACL + process DACL before any helper code) is not replaceable from inside the helper without a short unprotected window (UNVERIFIED how short; would need a spike and a new security review). So the helper-only route likely still wants a tiny first stage, which would have to be NativeAOT C# or Go anyway.
- Elevated tests and 20+ documented security reviews are tied to the current design; a rewrite means re-doing them.
Net: NativeAOT helper is a large change (weeks, not days) with a re-review. It would cut ~35 MB per app and two exes in the best case, but it does not remove the need for a first stage.

## 6. Does having fewer executables reduce AV/SmartScreen exposure?

- Each distinct unsigned PE is a separate ML/reputation event; detection clearances are per file hash and come back each release (observed in the dotnet and Go threads above). Fewer PEs means fewer events per release, but the evidence (our VirusTotal run) shows the big hits came from the installer stub (10 engines), not our 4 programs (1 to 4 each).
- Bigger win: sign all of them. SignPath Foundation certificate is for "a valid, automated build resulting from the source code", needs "a certain verifiable reputation" for executables, only for artifacts built from our own source; unsigned upstream DLLs may be included but SignPath reserves the right to require signed-only later (https://signpath.org/terms, no date shown on the page). Implication: the Go launcher and sgc-snowflake.exe must be BUILT BY CI from source in the same pipeline (not a committed prebuilt sgc-launcher.exe) to be signable under SignPath. Today the launcher is built locally and its hash is committed (lib/sgc-shared/.github/workflows/launcher.yml exists; UNVERIFIED whether it produces the shipped file). Fixing that is needed whichever language the launcher is in.
- SmartScreen reputation does not depend on number of files per se: reputation attaches to the signing identity and file hash (I did not re-verify Microsoft's current SmartScreen/Artifact Signing statements here; another researcher covers signing, UNVERIFIED in this report).

## 7. Versions: "newest of everything" check

- Go: go.dev/dl JSON lists go1.27.4 as latest stable (read 8 Dec 2026, https://go.dev/dl/?mode=json). Repo pins Go 1.27.4: current. Go 1.27 went out Aug 2026 (Microsoft build post dated 2026-08-20, https://devblogs.microsoft.com/go/go-1-27-0-1-microsoft-build-now-available/).
- .NET: dotnet.microsoft.com/download (read 8 Dec 2026) lists .NET 11.0.0 "latest", STS, released 2026-11-10, end of support 2028-11-14, and .NET 10.0 LTS patch 10.0.15 (same date, same end date, page flags some date inconsistencies). Repo is on SDK 10.0.404 / runtime 10.0.15. So .NET 11 exists and the repo is not on the newest. Moving to 11 is a decision for the owner: STS vs LTS lifecycle as the page shows, and I did not verify WPF, WiX 7 BootstrapperApplicationApi 7.0.1 or Velopack-free paths on .NET 11 (UNVERIFIED). NativeAOT in 11: not researched.
- System.Management on nuget.org shows 11.0.0 (https://www.nuget.org/packages/System.Management); the repo uses 10.0.15.

## 8. Recommendation, with trade-offs (not a decision)

Policy (one sentence): We write in C# only, plus Go only for the Snowflake proxy exe because it IS Tor's Go code; PowerShell is a build-tool language only, never shipped, and Chappa'ai's shipped PowerShell is retired by the already-planned C# port (parity check, Phase F).

Binaries:
| Binary | Action | When | Cost (my estimate) | Risk |
|---|---|---|---|---|
| sgc-snowflake.exe (Go) | Keep | n/a | 0 | Go toolchain stays pinned and reproducible |
| App.exe (WPF) | Keep | n/a | 0 | |
| Helper.exe | Keep as separate exe; optional later NativeAOT port | 1.x or later | Weeks plus a new security review | COM/WMI rewrite, DACL window, new reviews |
| Launcher (Go) | Keep for 0.9.0 and 1.0.0; make CI build it so it can be signed | 0.9.0 (CI build) | ~1 day to move build into CI and pin | Low |
| Launcher as C# NativeAOT | Do a one-day spike first (port ~400 lines, run the existing launcher tests, scan with the owner's allowed route, compare with signed Go build); switch only if it is measurably fewer detections or lets us drop the Go toolchain from sgc-shared | After signing exists (1.0.0 timeframe) | Spike ~1 day; full port with tests ~2 to 4 days (estimate); MSVC linker added to reproducible-build pin | Reproducibility of NativeAOT output unproven (UNVERIFIED), signed Go may already be clean, language switch not proven to reduce detections |
| Merge Helper into App | Do not | n/a | | Puts WPF in elevated process; launcher still needed |
| Merge Launcher + Helper | Only via NativeAOT helper (section 5) | not before post-1.0 | big | big |

Why not switch now: the antivirus hits (4 ML engines on the Go launcher) are real but the evidence says language is not the cause; signing + per-release submission is the documented fix for both Go and NativeAOT. Switching languages before signing risks doing the work twice, which is the owner's complaint.

What gets us out of the mess fastest for the launcher question: sign first, rescan, then decide with data.

Fable: not needed for this topic; it is a fact-finding and a one-day spike, no deep reasoning job.
