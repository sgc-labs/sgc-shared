<!-- SPDX-License-Identifier: GPL-3.0-or-later
     Copyright (C) 2026 SGC Labs contributors -->

# The elevated helper

How an app of the family does the few things that need administrator rights, who checks whom, and what is still open. What each app's helper can do is in that app's repository: for Puddle Jumper, `docs/elevated-operations.md`.

## What it is for
An app runs as the person and needs no administrator rights itself. Work that needs administrator rights is done by the app's helper: a small program with no window, started with `runas`. The person sees Windows' own prompt and the app's progress window (`ElevatedFlow`). The library is made for every app, and Puddle Jumper is the only app with such runs so far.

| Part | Where |
|---|---|
| The launcher, the program Windows' prompt is for | `src/Sgc.Launcher`, in Go |
| The helper's whole `Main`, its host, its checks and its runner | `ElevatedEntry`, `ElevatedHost`, `ElevatedPeers`, `ElevatedRunner` |
| The app's side | `ElevatedLauncher` |
| What every helper project imports | `src/Sgc.Elevated.props`, `src/Elevated.manifest` |
| An app's own helper | that import, and a `Program.cs` that gives the list of its operations and nothing else |

`ElevatedHelperProject` and `ElevatedHelperChecks` (`Sgc.TestSupport`) hold each app's helper to that. The helper is published with its own copy of .NET, or with the app's, in the install folder. It never uses one from `DOTNET_ROOT`, the `PATH` or the person's profile, and startup hooks are off.

## Starting it
**The app checks first,** off the window's thread, and shows no prompt when a check fails. It names one problem, in this order:

1. The helper's file is missing, as after an antivirus took it (`program-not-as-built`).
2. The install is not safe (`AdminOnly.CheckInstall`). The program, and every file and folder beside it, must be owned by Administrators, SYSTEM or TrustedInstaller and changeable by no one else. Folders above it may let others add items, but not delete or rename what is inside, change its permissions or take it over. No links, a fixed drive only, at most 32 folders deep and 20,000 items: more is refused, not skipped. A hard disk plugged in by USB, Thunderbolt or eSATA counts as fixed to Windows and is not refused.
3. The person has a standard account. Another account's password at the prompt would run the helper as that account, which the pipe's checks refuse.
4. Windows' administrator protection is on ("Gaps that remain").
5. The account is one the helper does not act for: only local, Microsoft and domain accounts (`S-1-5-21-…`) are. Work or school accounts signed in through Microsoft Entra (`S-1-12-1-…`) are not supported (#17).
6. Another program holds a file of the install so that Windows could not load it (`file-in-use`), after a second's wait.

**Then:**

1. The app makes a pipe with a random name. Only the person's account and SYSTEM may connect, never from the network. It is the first and only pipe of that name.
2. It starts the launcher with `--pipe <name> --op <operation>`, and `--support-log off` when the person keeps no logs. Nothing else goes on the command line. The launcher starts the helper.
3. The helper checks its command line, its own folder (again) and administrator rights. Then it opens the support log. Then it checks that it runs as a real person's account on this PC, makes its own folder the current one, and looks for files in use.
4. It takes the lock ("One helper at a time") and connects. When another helper holds the lock, this one still checks the app and reads its request, and then answers `busy`.
5. The helper checks the app before it reads or says anything. The pipe's server must be the one program named in the helper's `Program.cs`, in the helper's own folder, running as the same account. The helper switches on no privilege to find out: a process it cannot look at as things stand is refused. `SeDebugPrivilege` must not come back for this (#29). It is used in two other places: to end what a stopped service left running (`ServiceProcessEnder`), and to close the app in another account's session at a removal (`InstalledAppEnder`). Chappa'ai's helper also opens tor's transport with it. It is on for one thread only, while processes are opened and ended (`DebugRight`), so a program started meanwhile does not get it. .NET also switches it on by itself, for the whole helper, when it first looks at any process. Waiting for the first sc.exe does that. The whole helper then has the right until that wait is over and `ScExe` switches it off again. It is switched off before every program the helper starts too, so none of them gets it. A helper that Windows Installer starts does not have it. It connects as an anonymous client, so nothing at the other end can act with its rights.
6. The app checks the helper. The process that connected must be the one it started, or the helper's own file with the started launcher as its parent and older than it. With no process id to compare, the app answers nobody.

A failed check ends the helper with an exit code and no window:

| Code | Meaning |
|---|---|
| 0 | It worked |
| 1 | It failed |
| 2 | Refused. The app does not say "try again", because the same run would be refused the same way |
| 3 | From the launcher: it refused to start the helper, could not start it, or could not wait for it or read its exit code. In rare cases the helper then goes on alone; the app has stopped waiting and sends no request, so nothing changes |
| 4 | It ran as another account than the app |
| 5 | A file of the install was in use |

Go's own runtime also ends with 2 when it gives up before the launcher's `main`. The app cannot tell that apart. It reads the exit code only when the process ends before the helper has connected.

**Time limits.** The app gives the helper 30 seconds to connect, and sees at once when it ends before that. The helper gives the app 30 seconds for each read of the request and each write. The app stops waiting after ten minutes without a message. An account is looked up for at most 5 seconds, so an unreachable domain cannot hold an administrator process.

## Messages
One JSON object a line, UTF-8, at most 64 KB.

- **App to helper, once:** `{"op":"<name>","args":{...},"id":"<guid>"}`. The operation must be on the helper's list and be the one on the command line. Arguments are checked against that operation's ranges, and anything it does not know is refused.
- **Helper to app, while it works:** `{"step":3,"of":8,"say":"Setting how fast it can send"}`. The sentence comes from the operation's code. One that is empty, over 200 characters, or has a control character or a backslash in it is refused.
- **Helper to app, at the end:** `{"done":true}`, or `{"done":false,"reason":"<sentence>","undone":true}`. `undone` says whether every step taken was put back. A check that refused adds `"why":"<name>"`.

A key given twice anywhere, or text that is not valid Unicode, refuses the whole message, so nobody reads another value than the one that was checked.

## Reasons
A check that refuses sends a name from a closed list, never text made from an error, a path or a name. The app says its own sentence for that name. A name it does not know makes the whole result unbelievable, and so does a name without `undone: true`, because every one of these sentences says that nothing was changed.

A new reason goes at the end of the list, and no name or number changes. An older app does not believe a result with a newer name. The helper and the app are built and installed together, so that should not happen.

When a check that only looks refuses, the runner passes its reason on. Once something was changed, the result says what was put back instead. The list (`ElevatedWhy`):

| Group | Numbers | Names, in order |
| --- | --- | --- |
| Sharing | 1 to 18 | `proxy-exists`, `folder-in-the-way`, `name-in-use`, `folder-not-safe`, `program-not-as-built`, `tor-bridge-not-confirmed`, `other-proxy`, `speed-limit-in-the-way`, `not-this-proxy`, `proxy-busy`, `no-proxy`, `lists-missing`, `busy`, `settings-not-usable`, `could-not-check-pc`, `tor-bridge-found`, `tor-found-not-checked`, `shared-folder-blocks` |
| Windows Firewall | 19 to 20 | `firewall-not-running`, `firewall-service-stopped` |
| Chappa'ai's Tor relay | 21 to 40 | `relay-not-found`, `relay-not-recognised`, `relay-not-protected`, `relay-settings-not-read`, `relay-busy`, `relay-not-running`, `relay-switched-off`, `relay-paused`, `relay-needs-restart`, `relay-settings-not-accepted`, `relay-port-taken`, `relay-folders-not-protected`, `relay-files-not-opened`, `relay-needs-windows-restart`, `relay-firewall-managed`, `relay-firewall-blocks-all`, `relay-firewall-rule-in-the-way`, `relay-no-figures-yet`, `relay-no-bridge-line-yet`, `relay-download-not-taken` |
| Files and accounts | 41 to 42 | `file-in-use`, `another-account-has-settings` |
| Chappa'ai's bridge, and a busy Tor | 43 to 47 | `relay-other-tor`, `relay-bridge-already`, `relay-old-bridge-left`, `relay-folder-taken`, `relay-not-answering` |

`firewall-not-running` means that Windows Firewall is off for this kind of network, and `firewall-service-stopped` that its service is not running.

A button that comes with a refusal is made by the app's side (`ElevatedFix`), from a fixed list of kinds. The firewall button opens one fixed address; two others open the app's own download page or hand over to its installed copy; the last has the app do the same job once more. The helper cannot ask for one.

## One helper at a time
The helper holds `support\helper.lock` in its own folder until it ends. A second helper that cannot have it within about a second answers `busy` and changes nothing. A `Global\` mutex would not do: any account could make one of that name first and keep every helper out.

Other accounts may look at the lock file's properties but not open it for data, so they cannot hold it closed. A program that looks may ask Windows to be told before the file is opened for more than its attributes (an oplock). The helper does not wait for its answer to take the lock, because it never reads or writes the file. A folder that fails the check always ends the helper with 2, and so does a lock that cannot be made in a run from the app. In the installer's runs a lock that cannot be made changes nothing and ends with 0, or with 1 for a named step.

## Rules
- **One operation, then exit.** The helper trusts nothing from the pipe that it can check itself.
- **Files are opened by handle** (`SafeFs`), each name relative to the folder above it. A link is never followed, and a link in the way is a refusal. No path comes from an environment variable.
- **`userSid` in a request** is accepted only when it is the account the helper runs as. A request for anyone else's account is refused before a thing is changed.
- **`sc.exe` and `netsh.exe`** are run from System32 by full path, with the backup, restore and take-ownership rights off. In a helper started without the launcher, a program of the person's could end `sc.exe` early with an exit code of its choosing. So a result counts only when the exit code and what was printed agree. Labels are never read, since Windows translates them. A service's state, process, start type and command line come from Windows' service functions, with at most 15 seconds for each read.
- **A check that refuses changes nothing.** The result gives its reason's sentence. A check with no reason on the list gives "It could not go ahead, so nothing was changed" (`ElevatedRunner.CouldNotGoAhead`).
- **A step that fails undoes the steps before it,** newest first, and the result says so. A repair that was made and is left in place on purpose is said as well (`ElevatedStep.Kept`): "Everything but repairs was undone", with `undone: false`. When a service's program could not be ended, the sentence asks for a restart of Windows, and only when no undo failed (`ElevatedNotClosedException`).
- **A step that cannot be undone** changes what a stop means. Once one has begun, a closed pipe no longer ends the run, so a removal is not left half done. If it fails, the run still ends there, what can be undone is undone, and the result says it could not finish. The same operation run again must finish the rest.
- **A step may let the run go on past its failure** (`ElevatedStep.GoesOn`). It and every step after it must be irreversible, and no step of that plan may have an undo. A plan that breaks this is refused before anything is done.
- **When the app closes the pipe,** the helper finishes the step it is in and undoes what it can. It notices at the next step, so a run whose last step has begun is finished and kept.
- **A prompt answered with no is not an error.** The app says "Nothing was changed."

## The launcher
**Why it exists.** Windows gives an elevated program the person's own variables from `HKCU\Environment`, which any program of theirs can set. .NET reads some of them before any code of ours runs. In a test on 4 Dec 2026 (Windows 11, build 26100) `CORECLR_PROFILER_PATH` made the installed helper load a library from the person's folder as administrator. No setting inside a .NET program can close all of them. With the launcher in front, and the same variables set, no library was loaded and no file was written.

It is one small Go program that uses only `syscall` and `unsafe`. Its toolchain is pinned, and its build gives the same bytes each time (`src/Sgc.Launcher/build.ps1`, `SHA256SUMS`). An app's publish fails without exactly that file. It is installed as `<App>.Elevated.exe`, with the helper beside it as `<App>.Elevated.Helper.exe`. The launcher carries the helper's file properties and icon, and there is one prompt.

**What it does:**

- Elevated, it checks its own folder first, by the rule of `AdminOnly.CheckInstall` and in three points stricter: an allow entry for an object, an audit or alarm entry, and a name that is not the folder's own are refused. .NET loads libraries and settings from that folder before the helper can check anything. Not elevated, it checks no permissions; the app's check of the pipe refuses that helper.
- It checks no hash of the helper. A hash would cover one file and not what .NET loads beside it, and the launcher is one build for every app.
- It starts only `<its own name>.Helper.exe` in its own folder, by full path, and passes on its command line unchanged.
- It starts nothing unless that line begins with `--pipe`, `--remove-for-uninstall` or `--ready-for-install`. The .NET host takes options of its own from the front of the line (`--depsfile` and others), and those could name a folder the person can write to.
- It gives the helper a fixed environment, made from what Windows' functions say: `ComSpec`, `PATH` (System32 and the Windows folder), `PATHEXT`, `SystemDrive`, `SystemRoot`, `TEMP`, `TMP` and `windir`. It adds `DOTNET_EnableDiagnostics=0`, which also closes the pipe that debuggers and profilers attach by. The helper inherits no handle.
- It ends with 5 when a file of the install is in use, except for a removal, which has no second try and goes on.
- It switches on Windows' protections against extension points, code from a network share and code that a low-integrity program could write, and has System32 searched first.
- It sets permissions so that no program of the person's can end, write to or control the helper, the programs the helper starts, or their threads. The person's sign-in may wait on the helper and read its name, which the app's check needs, and wait on the rest. If Windows refuses the setting, the launcher ends with 3 and starts nothing. SYSTEM may have no sign-in id when Windows Installer runs it (not verified); that entry is then left out.
- It keeps only a handle to wait on the helper and read its exit code, and puts it in no job. Ending the launcher does not end the helper.

**The app's check through it.** The app holds the started process open, so its id cannot pass to another. It holds it with only the rights to wait and to read its name, since any program of the person's can copy a handle the app has. A program of the person's can start the helper's file and write code into it, but it cannot make the elevated launcher its parent.

## Support log
A short record of what the helper did, for a person to send to whoever helps them.

**What it holds.** Fixed words and numbers: the operation, each step, the kind of failure, how the run ended, why a check refused, the exit code, how long things took, and the date and minute (UTC). For example `step 3/8 MakeService AccessDenied 41` and `end Refused exit=1 40 why=ProxyExists`. No path, account, SID, computer name, address or port can get in, because the log's methods take only members of closed lists, numbers and times (`ISupportLog`, `SupportVocabulary`). An error's own message is never kept, and neither is which settings were asked for. That is the cost.

**Reading is as strict.** A line that is not exactly one of the known shapes is dropped, so an edited file cannot carry text into a later write or into what the person sends. An older version drops lines with outcomes it does not know, and when it then writes to the log, they are gone for good.

**Where.** `support\support.log` in the helper's own folder, which is already checked. Administrators and SYSTEM may change it. Every account may read it, so the app needs no prompt to show it, and there is nothing private in it to read. The app reads it only when no one but administrators and SYSTEM could have written it. When the log's own checks fail there is no log, and the helper still runs. A helper refused for its command line, its folder or missing administrator rights leaves no trace. Later refusals are logged.

**Off means off.** With `--support-log off` the file is not made, opened, read or written, not even for a refusal. One from before stays until the person has it deleted. That option is exactly those two words, in that place.

**Size.** At most 32 KB, about 50 runs. The oldest runs are dropped whole, and never the newest line. The file is written after each event, so a run that was killed leaves its trail. A write that fails turns the log off for that run and never stops the operation.

**Two writers.** The running helper and one refused as busy may both write. Each line is added under `support\support.lock`. A helper that cannot have that within about a second drops the line. Other accounts may not open that file for data either.

What an app adds to the file the person saves is on the app's own page.

## Removal by the installer
`<App>.Elevated.exe --remove-for-uninstall`, started by Windows Installer as LocalSystem for a complete removal, not for an update or a repair (`ElevatedUninstall.cs`). A helper whose app gives no such job refuses the argument.

**Who may start it.** LocalSystem, or an administrator with a real account on this PC. That gives an administrator nothing they lack: they can delete any service with `sc.exe`. The helper cannot prove that Windows Installer started it. Its folder must pass `CheckInstall`. Otherwise it ends with 2, with no log and nothing changed. The mode takes no other argument, opens no pipe and reads no input.

**What it does, in order:**

1. It takes the lock, waiting up to 60 seconds for another helper. If that one is still at work, this run logs `Busy`, changes nothing and ends with 0.
2. It ends the app if it is still open, within 8 seconds: only processes whose full path is the app's file beside the helper, in any session, through the same handle the path was read from. The installer has normally closed the app already.
3. It runs the app's one removal operation, with that operation's own checks.
4. It deletes the app's sign-in entry, only when that starts this app's own file, and the values the app keeps for a person, from each account that is signed in. Only names given by the program are used, no registry link is followed, no account's registry is loaded for this, and nothing is written. These stay when the service could not be seen gone (`IRemovalOperation.AppCanGo`), since the app may then stay too.
5. It closes the log and deletes the lock, the log, the log's guard and then the `support` folder if it is empty. A helper that did not get the lock deletes nothing.

**Limits.** The operation's own waits may add up to 35 seconds. An `sc.exe` call, of up to 15 seconds, is not cut off by that. After 50 seconds, counted from step 2, the helper leaves the removal behind and ends; the lock and the log then stay. If step 2 used up the time, the removal is not started. The first checks and step 4 are not in the 50 seconds. No limit for a custom action is documented. These are our own, and were not checked against Windows Installer.

**It never fails the removal.** Once its checks have passed, the exit code is 0 whatever happens. What must not stay on is not left to the helper: the installer stops and deletes the service itself afterwards, and the removal fails only when it cannot.

**Steps whose result counts** (`ElevatedUninstallStep`). An app may have the installer run named steps before the removal: `--remove-for-uninstall <step>`, as LocalSystem only, with the same checks and the same lock. Such a step ends with 0 only when it did everything or found nothing to do. The MSI's action is marked "check" when the removal must stop there and be rolled back, or "ignore". A step does not end the app, so the package closes it before the first one. Its time limit must be longer than its operation's waits and what it takes to put things back.

**The support log** is written only when there already is one and the person's settings say that logs are kept. Settings that are missing, cannot be read, or do not answer within five seconds mean no log.

Whoever can change the MSI before it is installed can make it start anything. That is true of every MSI, and is what signing is for.

## Getting ready at the install
`<App>.Elevated.exe --ready-for-install [UserSID]`, started by Windows Installer as LocalSystem once an install or an update has succeeded, and never for a repair (`ElevatedInstall.cs`). It runs the one operation the app gave for it, with no pipe, window or prompt.

**Who may start it.** Only LocalSystem. An administrator is refused here, because the command line says who the operation acts for. An administrator has the app's own button. The other checks are the removal's.

**The account.** `UserSID` is whoever the setup program runs as, which is not always the person at the desk. The helper passes it on only when it is a person's account, spelt as Windows spells it, known to Windows as a user of this PC, and signed in now. Each question gets five seconds. Anything else counts as no account, and the operation must then take the safe side. For some installs that is the ordinary case, not an error. The MSI must write exactly `--ready-for-install [UserSID]`, and the app's package check must hold it to that text, its type and its condition.

**It never fails the install.** Once its checks have passed, the helper ends with 0 whatever happens, and what it could not do is left for the app's own button. When a file of the install is in use, nothing is changed; the launcher may then end with 5, so the package must ignore the result.

**The support log** is written when the person keeps one, and made if it is not there yet. Settings that do not answer within five seconds mean no log.

Windows Installer does not run this action at all when rollback is switched off (Microsoft Learn, "Commit Custom Actions").

**Limits.** It waits up to 60 seconds for another helper, then logs `Busy`, changes nothing and ends with 0. A slow run is carried through, because stopping it half way takes as long as finishing it. After five minutes it is left behind as a power cut would leave it, and the lock is kept until the process has ended. An operation given to this mode must therefore be safe to cut short at any step, and its waits together must stay well inside that. The five minutes are our own bound, not checked against Windows Installer.

**Seen on Windows 10 (19045) and Windows 11 (26300):** on 24 Dec 2026 with Puddle Jumper 0.9.2's published setup, sharing was ready and off after an install. On 22 Dec 2026, with a small test package, the action ran at an install and an update and not at a repair or a removal. `UserSID` was the signed-in administrator who ran setup, or the system's own when the system ran it.

**Not seen:** which account `UserSID` is after a real approval prompt, after an administrator's password typed for a standard account, or under administrator protection; that the system can read who is signed in from inside an install; and how long the setup window waits.

## What was tested, and where
The tests that need administrator rights are marked `[ElevatedFact]`.

| Where | What ran |
|---|---|
| GitHub's Windows Server 2025 machine, which runs tests as an administrator | The library's at every build. On 24 Dec 2026, commit `9e06abb9`: 2,116 passed, none failed |
| Windows 10 (19045) and Windows 11 (26300), test machines | Puddle Jumper's, 21 Dec 2026, commit `455dffe`: 1,671 passed, 8 skipped, none failed, on each |
| A Windows 11 PC | Puddle Jumper's, 5 Dec 2026: 1,032 passed, 4 skipped, none failed |
| Windows 10 and Windows 11, test machines | For Puddle Jumper 0.9.3, 29 Dec 2026, commit `c0e51ae6`: 45 of its own and 22 of the library's passed, none failed, on each |

Run the library's own with `tests/Run-ElevatedTests.ps1`, which takes only a .NET SDK installed in Program Files.

## Gaps that remain
- **The helper can be started without the launcher.** Any program of the person's may ask Windows to run `<App>.Elevated.Helper.exe` as administrator. The person's variables then reach it, and so do the .NET host's own options, such as `--depsfile`, which can make it load a library from a folder of theirs. The prompt names that file, where the app's own names `<App>.Elevated.exe`, but it can come just when the person expects one: a program of theirs can write code into the app. No check inside the helper can prevent this.
- **So nothing is signed until sgc-labs/PuddleJumper#13 is decided:** not the app, the launcher or the helper. Unsigned, such a start gives a program nothing that a prompt for a file of its own would not. Signed, its code would run behind our verified name. The app has the same problem, as a .NET program. The choice there is to accept and document it, or to put a native program in front. This was shown without administrator rights and not tried with them.
- **A command in `HKCU\Software\Classes\exefile\shell\runas\command`** takes over the app's own request. In a test machine the person's command ran elevated, the launcher never started, and the app said that nothing was changed. What the prompt names then was not seen.
- **The launcher can be ended, and its token opened,** by a program of the person's (to read, duplicate or impersonate it). The helper's cannot. Whether an ordinary account can do anything with a copy of the launcher's token was not tried; impersonating it needs a right that ordinary accounts lack. Nothing depends on the launcher once the helper runs.
- **The launcher itself** still reads five variables of Go's runtime (`GODEBUG`, `GOGC`, `GOMEMLIMIT`, `GOMAXPROCS`, `GOTRACEBACK`). None names a file or a library, but they can make it slow or make it end. Windows' compatibility settings for the person (`AppCompatFlags`) were not examined.
- **Not measured:** the environment on Windows 10, after an approval with another account's password, or when an elevated program starts the launcher. That last one hands on its own environment, and is an administrator's own doing.
- **The pipe's name** can be read from the helper's command line. A program of the person's can use it to make the run fail, again and again, and gains nothing else.
- **The app does not check that the process it started is elevated.** It answers only that process, or the helper it started.
- **Signing out, a restart or a power cut** ends the helper at whatever step it is in. Any program of the person's can sign them out or restart the PC. What is left is what a crash leaves, and each operation must be able to go on from there. A sign-out in the middle of a write has not been seen in a test machine (sgc-labs/PuddleJumper#7).
- **Rights the person has on a service** (start, stop and pause, given on purpose) let a program of theirs stop it during a step. The step then fails and is put back, never reported as done.
- **An administrator** can end anything, for example from an elevated Task Manager.
- **Administrator protection is not supported** (sgc-labs/PuddleJumper#5). It runs the helper as a separate account, which the pipe's checks refuse. The app reads the policy and says so before any prompt, and never sends anyone to switch a security setting off. Between a change of that policy and the restart it needs, the app can be wrong either way: it may refuse a run that would have worked, or refuse only after the password (`ApprovedByAnother`, which says to restart the PC).
- **A service Windows still holds after a removal** (error 1072) is not explained to the person.
- **`TEMP` is `C:\Windows\SystemTemp`,** and whether that folder exists is not checked. Windows 10 1607 has none. There, set-up, a settings change, a removal and an uninstall all finished on 17 Dec 2026, and nothing asked for a temporary folder.
- **Never tried or measured:** how long the check of a whole install folder takes, the lookup limit against a domain that does not answer, the check for a standard account on a real one, and the log read by a standard account.
- **Seen only in test machines:** the lock in a real install folder, and the peer checks with a really elevated helper.
- **The removal** has not been started by an administrator by hand, and its refusal of a standard account was not seen as a real process. It has not been seen with a service that is slow to stop, or cut short by its time limits in a real uninstall. The helper's own ending of an open app has not been seen in a test machine, and neither has the environment Windows Installer's service gives the launcher been tested.
