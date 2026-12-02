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

## Operations (first set, from the issues that need them)
`snowflake-setup`, `snowflake-remove`, `snowflake-settings` (people at once, data cap and day, speed limit, pause on battery, on or off), then Midway's own (`relay-restart`, `key-backup`, `torrc-edit`). Each is a C# class with its checks and its undo list, tested with a fake service manager.

## Open questions
- Does progress go through a `Midway.Shell` window class every app reuses (preferred), or does each app draw its own?
- The helper's install location once the apps are split into repositories (#80): one shared helper installed by whichever app is installed first, or one per app.
- Whether the existing PowerShell tools stay as the implementation of the three Snowflake operations for the first release (called by the helper) or are ported at once. Preferred: wrap first, port later, so the elevated tests that pass today keep passing.