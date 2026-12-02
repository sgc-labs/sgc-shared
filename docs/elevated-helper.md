# Elevated helper: protocol (#165)

Status: built and tested without administrator rights (fakes, pipes, the Windows-container runner). The real-PC tests that need administrator rights are in `[ElevatedFact]` files and are run with `tests\Run-ElevatedTests.ps1`. Puddle Jumper's settings (#171) and Midway's and MALP's settings share one helper design instead of three.

## What it is for
An app runs as the person, never elevated. Anything that needs administrator rights (set up or remove the proxy, change its settings, restart tor, back up keys) is done by the app's elevated helper, a console-less WinExe the app starts with `runas`. The person sees only Windows' own approval prompt and the app's own progress window; the helper shows nothing itself.

## One shared helper, thin per app
- `Midway.Core` holds the helper's whole `Main` (`ElevatedEntry.RunAsync`), the host (`ElevatedHost`), the checks on who is at the other end (`ElevatedPeers`), the runner and every operation.
- `src\Midway.Elevated\Midway.Elevated.props` is what every helper project imports: `WinExe` (no console), the one shared manifest (`app.manifest`, `asInvoker`, `uiAccess=false`: the app starts the helper with `runas`, and the helper refuses to do anything without administrator rights), no WPF or WinForms, a reference to `Midway.Core` and nothing downloaded, and `StartupHookSupport=false`.
- A helper's own project (`Midway.Elevated`, `PuddleJumper.Elevated`, later MALP's) is that import and a `Program.cs` that supplies its allowlist and nothing else: `ElevatedEntry.RunAsync(args, folder => <allowlist>)`. `ElevatedHelperProjectsTests` reads the projects and fails a helper that sets anything of its own, holds other code, or touches the console, files, registry or environment in `Program.cs`; `ElevatedHelperProgramTests` runs the built programs and checks the subsystem, the manifest and that a helper started by anything but its app does nothing and says nothing (exit code 2).

## Starting it
1. The app checks the helper's folder and every parent with `AdminOnly.CheckChain` (admin-only install, no links). If that fails it refuses and says so in a sentence; it does not start the helper.
2. It creates a pipe name (a GUID) and starts the helper with `runas`, by full path under the admin-only install folder, with exactly `--pipe <name> --op <operation>`. Everything else goes over the pipe.
3. The app is the pipe server. It makes the pipe with an ACL that lets only the starting user and SYSTEM connect and denies the network, with `FILE_FLAG_FIRST_PIPE_INSTANCE`, one instance, local only. The helper connects as an anonymous client, so the app (or anything standing in for it) cannot act with the helper's administrator token.
4. Before the helper reads or says anything, it checks the other end (`AppPeerRule`): the process that made the pipe is a program inside the helper's own admin-only folder (by its image path, compared with `GetNamedPipeServerProcessId`), running as the same account the helper runs as. If not, it exits quietly (code 2) and sends nothing.
5. The app checks too (`ElevatedLauncher`): the process that connected is the helper program it started, by path. A peer Windows cannot describe is let through, because the helper's own checks, the pipe's ACL and the one-instance rule already limit who can be there.

Before step 3 the helper has checked itself (`ElevatedEntry`): it runs from a folder others cannot change, with administrator rights, as a real account on this PC (a user SID Windows can translate to a name, not a service or an account Windows does not know). It sets its current folder to its own, so nothing is looked up in the folder the app started it from, and it never catches its own failure with a window: whatever goes wrong ends with an exit code (0 worked, 1 failed, 2 refused).

## Messages (JSON lines, UTF-8, one per line, each at most 64 KB)
- app to helper: `{"op":"<name>","args":{...},"id":"<guid>"}` once, right after connecting. `op` must be on the helper's allowlist and be the one named on the command line; `args` are checked against that operation's ranges. A key given twice anywhere in a message (also in `args`, and in what the helper sends back) refuses the whole message, so nobody reads a different value than the checker did. Anything else is refused.
- helper to app, any number: `{"step":3,"of":8,"say":"Setting the speed limit"}`. The text is a plain sentence for the progress window, never a path, name or error code.
- helper to app, once at the end: `{"done":true}` or `{"done":false,"reason":"<one plain sentence>","undone":true}` where `undone` says whether every step already taken was put back.

Time limits: the helper gives the app 30 seconds for each read of the request and each write it makes (a silent or stuck app does not hold an administrator process for ever), and the app gives the helper ten minutes of silence between messages before it stops waiting and says so.

## Rules
- The helper does one operation and exits. It trusts nothing from the pipe it can check itself: it re-checks its own folder (`CheckChain`), opens everything by handle (`SafeFs`), reads no environment variable for a path, never follows a link, and runs `sc.exe` and `netsh.exe` from System32 by full path.
- `userSid` in a request is only ever accepted when it is the account the helper itself runs as (the person who approved the prompt). A request for anyone else's account is refused before a thing is changed.
- A step that fails undoes the steps already done, newest first, and says so. A check that fails before any change gives "could not go ahead" and changes nothing.
- Irreversible steps (a removal's) cannot be undone. Once one has begun, a later failure or a closed pipe does not stop the operation: the helper carries on with the rest so nothing is left half removed, and the result says what could not be done. The same operation run again finishes what is left (removing is resumable).
- If the app closes the pipe, the helper finishes the step it is in, undoes what it can (or, after an irreversible step has begun, carries on, as above) and exits.
- The approval prompt cancelled by the person is not an error: the app says "Nothing was changed."

## Operations written (in `Midway.Core`, listed in `SnowflakeOperations.Allowlist`)
Each is a C# class with its checks first and its undo list, tested against `tests\Midway.Core.Tests\Support\FakePc.cs` (a service manager, event log, folder and proxy in memory). Arguments are exactly these keys, nothing else; anything else is refused before a thing is changed.
- `snowflake-setup`: `userSid` (the helper's own account, see Rules), `capacity` (0 to 200), `capGB` (0 to 999999), `capDay` (1 to 28), `pauseOnBattery` (true or false), optionally `torWarningAccepted` (true, only after the person was warned about a Tor bridge on this PC), and optionally `rateMbit` (0 to 10000, a speed limit as a Windows QoS policy for the proxy's program, made through Windows' management interface in the PC's own policy store; 0 or none means no limit). Steps: check the PC (no service, folder or event log source of this name; the folder above is admin-only; the program is the pinned one), make the service, the event log source, the folder with its permissions set at creation, let the person start/stop/pause/continue, start it and wait until its own status page answers. When the setup fails, the folder above the proxy's (`ProgramDataMidway`) is taken away again if this setup made it and it is empty.
- `snowflake-remove`: no arguments. Checks first (the speed limit (if any) is for this proxy's program, folder admin-only all the way up, marker names this service and `kind=snowflake`, the service runs exactly this folder's program, the event log source carries Midway's mark); then removes the service, the source, the speed limit and the folder, and the empty folder above it (never when anything else is in it, when others can change it, or when it is a link). Its steps cannot be undone, so a failure says not everything could be put back; see the carry-on rule above.
- `snowflake-settings`: any of `capacity`, `capGB`, `capDay`, `pauseOnBattery`, `enabled`, `rateMbit` (a limit is made, changed or taken away; one for another program is refused). Rewrites the settings file, asks the running proxy to read it, and counts it done only when the proxy's status page shows the new file's SHA-256 (and the cap) without the service's process changing; `enabled=false` stops it and stops it starting with Windows, `enabled=true` the reverse.
- Speed limits: only the program path and the rate are read and put back. A limit of Midway's name with other conditions (ports, user, DSCP) would lose them if setup undoes its removal, and a limit that names another program stops a removal (fails closed, nothing changed; the stale limit has to be removed in Windows).
- The status-page check needs a loopback-only listener on the port, the proxy's own page answering, and the listener owned by the service's own process (read from Windows' TCP tables, v4 and v6), as the PowerShell did.
- Then Midway's own (`relay-restart`, `key-backup`, `torrc-edit`): not written.
- Not ported from the PowerShell: the GeoIP files (#178) and the PowerShell's test-run mode. Setup stops where a Tor bridge (or a torrc that cannot be read in full) is unless the request carries `torWarningAccepted`, refuses beside another Snowflake proxy, and keeps off the ports tor relays and other proxies use (`TorOnPc`, `IPcInventory`).

## Gaps closed
- `userSid` was trusted from the request: it must now be the helper's own account, and the helper only runs for a real account on this PC (tests: `ElevatedEntryTests`, `ElevatedHostSafetyTests`, `SnowflakeSetup` tests).
- A parent folder left by a failed setup: taken away again (tests: `SnowflakeParentFolderTests`, the `[ElevatedFact]`s in `SnowflakeWindowsTests`).
- A closed pipe stopped a removal after its irreversible steps began: the removal carries on and is resumable (tests: `ElevatedRunnerTests`).
- The helper accepted a pipe made by any program of the same user: it now checks the server's program and account, and connects anonymously (tests: `ElevatedPeersTests`).
- The app now checks that the process that connected is the helper it started (`ElevatedLauncherTests`).
- No limit on a silent peer on either side (`ElevatedHostSafetyTests`, `ElevatedLauncherTests`).
- A key given twice in a message (`ElevatedMessageStrictnessTests`).
- The status check did not look up the owner of the port: it now does (`ProxyListenersTests`).
- A helper started with a made-up `DOTNET_STARTUP_HOOKS` (the person's environment can set it; it loads any library) crashed on it: the shared build sets `StartupHookSupport=false` and the helper refuses and exits 2. Checked by hand against a build without the setting.
- Each app's helper was its own program with its own checks: now one `Main` and one set of build settings (above).

## Gaps that remain
- `DOTNET_ROOT` is not closed. A helper built with a framework-dependent apphost looks for .NET where the person's environment says first, and the person (any program running as them) can set it for the approval prompt's child. The setting that fixes it (`AppHostDotNetSearch`) only changes a published apphost, and nothing in the build publishes the helper yet. The fix is to ship the helper self-contained (or published with that setting) in the installer; until then, the helper's own folder check does not cover where .NET is loaded from.
- No log: #165 asks for a masked log of what the helper did (no paths, names or addresses) to help with support. Not written.
- The helper is not packaged yet: nothing puts it beside an app in an admin-only folder, so the apps' buttons do not call it until the installer does (#177).
- Midway's and MALP's own operations are not written (above); `Midway.Elevated`'s allowlist is empty (it refuses every operation) and `PuddleJumper.Elevated`'s is the Snowflake operations.
- The admin-only real tests (`[ElevatedFact]`) have not been run on a Windows PC with administrator rights by me; they are run with `tests\Run-ElevatedTests.ps1`.

## Open questions
- Does progress go through a `Midway.Shell` window class every app reuses (preferred), or does each app draw its own?
- The helper's install location once the apps are split into repositories (#80): one shared helper installed by whichever app is installed first, or one per app.
