# Elevated helper: protocol (draft for #165)

Status: design, not built. Written so Puddle Jumper's settings (#171) and Midway's and MALP's settings can share one helper instead of three.

## What it is for
An app runs as the person, never elevated. Anything that needs administrator rights (set up or remove the proxy, change its settings, restart tor, back up keys) is done by `Midway.Elevated`, a console-less WinExe the app starts with `runas`. The person sees only Windows' own approval prompt and the app's own progress window; the helper shows nothing itself.

## Starting it
1. The app checks the helper's folder and every parent with `AdminOnly.CheckChain` (admin-only install, no links). If that fails it refuses and says so in a sentence; it does not start the helper.
2. It creates a pipe name (a GUID) and starts `Midway.Elevated.exe --pipe <name> --op <operation>` with `runas`, by full path under the admin-only install folder. No other arguments: everything else goes over the pipe.
3. The helper opens the pipe as a client. The app made it with an ACL that lets only the starting user and SYSTEM connect (`SafeFs`-style: ACL set at creation, `FILE_FLAG_FIRST_PIPE_INSTANCE`, one instance, local only).

## Messages (JSON lines, UTF-8, one per line, each at most 64 KB)
- app to helper: `{"op":"<name>","args":{...},"id":"<guid>"}` once, right after connecting. `op` must be on the helper's allowlist; `args` are checked against that operation's ranges (the same ranges as `MidwaySnowflake.ps1`'s today). Anything else is refused.
- helper to app, any number: `{"step":3,"of":8,"say":"Setting the speed limit"}`. The text is a plain sentence for the progress window, never a path, name or error code.
- helper to app, once at the end: `{"done":true}` or `{"done":false,"reason":"<one plain sentence>","undone":true}` where `undone` says whether every step already taken was put back.

## Rules
- The helper does one operation and exits. It trusts nothing from the pipe it can check itself: it re-checks its own folder (`CheckChain`), opens everything by handle (`SafeFs`), reads no environment variable for a path, runs `sc.exe` and `netsh.exe` from System32 by full path.
- A step that fails undoes the steps already done, newest first, and says so (as `Snowflake-Settings.ps1` does today).
- If the app closes the pipe, the helper finishes the step it is in, undoes what it can and exits; it never leaves a half-made change.
- The approval prompt cancelled by the person is not an error: the app says "Nothing was changed."

## Operations written (3 Dec 2026, in `Midway.Core`, listed in `SnowflakeOperations.Allowlist`)
Each is a C# class with its checks first and its undo list, tested against `tests\Midway.Core.Tests\Support\FakePc.cs` (a service manager, event log, folder and proxy in memory). Arguments are exactly these keys, nothing else; anything else is refused before a thing is changed.
- `snowflake-setup`: `userSid` (a local or domain account, `S-1-5-21` and four numbers), `capacity` (0 to 200), `capGB` (0 to 999999), `capDay` (1 to 28), `pauseOnBattery` (true or false), optionally `torWarningAccepted` (true, only after the person was warned about a Tor bridge on this PC), and optionally `rateMbit` (0 to 10000, a speed limit as a Windows QoS policy for the proxy's program, made through Windows' management interface in the PC's own policy store; 0 or none means no limit). Steps: check the PC (no service, folder or event log source of this name; the folder above is admin-only; the program is the pinned one), make the service, the event log source, the folder with its permissions set at creation, let the person start/stop/pause/continue, start it and wait until its own status page answers.
- `snowflake-remove`: no arguments. Checks first (the speed limit (if any) is for this proxy's program, folder admin-only all the way up, marker names this service and `kind=snowflake`, the service runs exactly this folder's program, the event log source carries Midway's mark); then removes the service, the source, the speed limit and the folder. Its steps cannot be undone, so a failure says not everything could be put back.
- `snowflake-settings`: any of `capacity`, `capGB`, `capDay`, `pauseOnBattery`, `enabled`, `rateMbit` (a limit is made, changed or taken away; one for another program is refused). Rewrites the settings file, asks the running proxy to read it, and counts it done only when the proxy's status page shows the new file's SHA-256 (and the cap) without the service's process changing; `enabled=false` stops it and stops it starting with Windows, `enabled=true` the reverse.
- Speed limits: only the program path and the rate are read and put back. A limit of Midway's name with other conditions (ports, user, DSCP) would lose them if setup undoes its removal, and a limit that names another program stops a removal (fails closed, nothing changed; the stale limit has to be removed in Windows). The PowerShell had the same limits.
- Then Midway's own (`relay-restart`, `key-backup`, `torrc-edit`).
- Not ported from the PowerShell yet: the GeoIP files, and the PowerShell's test-run mode. Done since: setup stops where a Tor bridge (or a torrc that cannot be read in full) is unless the request carries `torWarningAccepted` (the app shows a warning first, saying why not to, and the person may go ahead to try the app), refuses beside another Snowflake proxy, and keeps off the ports tor relays and other proxies are set to use (`TorOnPc`, `IPcInventory`).
- `userSid` is trusted from the request, as the PowerShell did: only software already running as the person can send it (the pipe's permissions), and it could also approve the administrator prompt. Deriving it from the pipe client is a possible hardening.
- The parent folder (`ProgramDataMidway`) a failed setup made is left (empty, admin-only). A closed pipe stops a removal after its irreversible steps began; the next removal finishes what is left.
- The status-page check differs from the PowerShell's: it needs a loopback-only listener on the port and the proxy's own page answering, but does not look up which process owns the port.

## Open questions
- Does progress go through a `Midway.Shell` window class every app reuses (preferred), or does each app draw its own?
- The helper's install location once the apps are split into repositories (#80): one shared helper installed by whichever app is installed first, or one per app.
- Whether the existing PowerShell tools stay as the implementation of the three Snowflake operations for the first release (called by the helper) or are ported at once. Preferred: wrap first, port later, so the elevated tests that pass today keep passing.