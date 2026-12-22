<!-- SPDX-License-Identifier: GPL-3.0-or-later
     Copyright (C) 2026 SGC Labs contributors -->

# The installer test (lifecycle record)

An app's release needs its installer test: install, repair, upgrade and removal passed in the test VMs on the exact setup
program that will be published (AGENTS.md section 7). `tools/Invoke-InstallerLifecycle.ps1` runs that test and writes the
record the release gate reads. Nobody writes or edits a record by hand: the gate re-derives every record from the evidence
it names and refuses one that does not match. The gate compares an installer's SHA-256 only for the files passed to it with
`-Installer`.

```powershell
# from an app's checkout, on the test PC, not elevated (Windows PowerShell 5.1 or PowerShell 7)
powershell -NoProfile -ExecutionPolicy Bypass -File lib/sgc-shared/tools/Invoke-InstallerLifecycle.ps1 `
    -Repo . -Installer artifacts/PuddleJumperSetup-0.9.0.exe
```

| Parameter | Meaning |
|---|---|
| `-Repo` | the app's checkout (a worktree works; the reports go to the main checkout's `docs/audit/reports/`) |
| `-Installer` | the setup program to test, byte for byte the file that will be published; a trial build (`-trial` in its name, or "Trial build, not for release" in the copyright line of its properties) is refused, here and by the gate |
| `-Commit` | the commit the installer was built from (default `HEAD`); its committed `docs/audit/lifecycle.json` and version file are used, never the working copy |
| `-Previous` | the last public release, when it is already on this PC; otherwise it is downloaded from `previous.url`, checked against `previous.sha256` and kept in `%LOCALAPPDATA%\SGC Labs\lifecycle-cache\<sha256>\` as `previous.msi` or `previous.exe`; a download that does not match is deleted |
| `-Vm` | only these of the configured VMs, for trying the tool out: the record then says FAIL for the others, so it never lets a release through |
| `-ReportsDir` | somewhere else for the evidence and the record (for trying the tool out) |

Exit code: **0** the record says PASS, **1** it says FAIL, **2** the run could not be made (nothing was tested, no record).

A record re-derives only with the `tools/SgcLifecycle.psm1` it was written with. After the library's judge changes (a
submodule bump), run the test again: the gate refuses an older record the new judge would read differently.

When `lifecycle.json` names no `previous` and an earlier release is already tagged, the run warns at the start: the gate
will refuse its record unless the maintainer signs it off (see below).

## The app's settings: `docs/audit/lifecycle.json`

Committed in each app that ships an installer (`"installer": true` in `docs/audit/release-gate.json`).

| Key | What it is |
|---|---|
| `displayName` | the name of the setup's entry in Windows' Apps list |
| `version.file`, `version.pattern` | the committed file holding the version and a regular expression whose first group is it; the installed entry must show this version |
| `vms` | the test VMs the release must pass in, by name from `$HOME\.sgc-labs\test-vms.json`, this PC's own list |
| `setupProcess` | a regular expression matching the setup program's process names (its window is found by them) |
| `window.install`, `.repair`, `.update`, `.remove`, `.removeFromApps` | the buttons pressed in the setup window, in order, as `<AutomationId>=<regex of its name>` (`APrimary`, `ASecondary`, `ADanger`): what a person would press for that job, ending with the button that closes the window |
| `window.cancelUpdate` | when set (it needs `app.openBefore` and `previous`), phase J: the buttons that start an update and cancel it while it runs, such as `["APrimary=^Update$", "working:ASecondary=^Cancel$", "APrimary\|ASecondary=^Close$"]`. A rule that starts with `working:` is pressed only while the window's progress bar (`ABar`) is on show, so the Cancel lands in the middle of the job and not on the page before it. Ids joined by `\|` are alternatives: the first enabled button among them whose name matches is pressed (a cancel that lands before the job began ends on a page whose Close is another button than one that lands after) |
| `window.updateOpen` | when set (it needs `app.openBefore` and `previous`, and must end with the Open button, such as `["APrimary=^Update$", "APrimary=^Open"]`, for a button named "Open" and the app's name): the update with the window in phase H, done with the app open, ends with the finished page's Open button instead of `window.update`, and the copy it starts is judged (see below) |
| `app.program`, `app.startSeconds` | the app's program, started after the first install; it must still be running after this many seconds (default 10). It is also what each repair must put back (see below) |
| `app.windowsFile` | the file the app keeps its window places in, under the profile, such as `AppData\Local\MyApp\windows.json`; it must be inside one of `owns.userPaths` and needs `app.program`. Before each removal the app is opened as the signed-in person and its window closed as a person closes it (the close message its system menu sends), and the file must then be written. A quiet removal, run as another account, may leave that file, in the profile it was just saved in and no other, and the folders that hold it, and nothing else under those `userPaths`; the person's own removal (the setup window, or Windows' Apps list) must delete it like everything else |
| `app.openBefore` | `true`: phases G, H and I, where the app is open when each update, repair and removal starts (needs `app.program` and `owns.processPathPattern`, which must match the program's process name as well as its path: a copy left running after Windows Installer moved its file aside no longer matches by path) |
| `app.otherSession` | `true`: before each of those jobs a second copy is also opened as SYSTEM, in session 0 (needs `app.openBefore`). This is another session, not a second signed-in person; an app that allows one copy per PC may close it at once, and then the opening fails |
| `owns` | everything the app may put on a PC, all of which must be gone after a removal: `paths` (files and folders), `userPaths` (under each user profile), `registry`, `userRegistry` (under each user's hive), `runValuePattern` (Run values), `namePattern` (services, scheduled tasks, firewall rules, event sources, QoS policies, Apps entries), `processPathPattern` (running programs, matched against each one's path and its process name, so it must match both), `packageCachePattern` (the Package Cache), `upgradeCodes` (the MSI's Windows Installer upgrade codes) |
| `previous` | the last public release, when there is one: `version`, `kind` (`msi` or `exe`), `url` (https), `sha256`, `upgradeCode`, `session` (`sys` or `user`); and, when the previous release leaves things in a person's profile once it is opened that the update must remove, `open` (what the person opens, such as its Start menu shortcut), `openSeconds` (default 20) and `userPaths` (those things, under the profile); and `userPathsKeptByQuiet` (`true` or `false`, default `false`; `true` needs `open` and `userPaths`): a quiet update, run as SYSTEM or an administrator, leaves `userPaths` in the profile by design, because only the setup window run as the person removes the previous release's per-user copy (`docs/decisions.md`, sgc-labs/PuddleJumper#141). A quiet update may then leave any of those paths; an update with the window must still remove them |
| `sharing` | when the app sets up a sharing program of its own (phase F): `block` (that program's path; a firewall rule must block it before sharing is set up), `processPattern` (the app's process names), `rules` (the app's buttons that set sharing up, as in `window`), `endTitle` (a regular expression matching the title of the app's window once setting up ends, done or not), `doneTitle` (the part of it that means done), `close` (the AutomationId of the button that closes that window), or, when setting up opens no window of its own, `started` in place of those three (`status`, the AutomationId of the text in the app's window that says what sharing is doing; `before`, a regular expression its words match just before the first button is pressed; `said`, one they match once sharing has started and not before; every service in `services` must be running then, and none before the press), `withInstall` (when the setup itself puts sharing on the PC: what every install, repair and update must leave there, as in `expect`), `expect` (what setting up must have put on the PC, as `<kind>=<regex>`, such as `service=^MySharing$`), `services` (the sharing program's services, stopped and deleted when a phase starts clean), `prove` (how sharing is shown to work: `status`, the AutomationId of the text in the app's window that says what sharing is doing; `ready`, a regular expression its words match once the app is sharing; `seconds`, how long that may take, 10 to 9999), `supportLog` (the full path of the log the app's elevated helper writes while setting sharing up, inside one of `owns.paths`, such as `C:\Program Files\MyApp\current\support\support.log`) |
| `windowSeconds`, `quietSeconds` | how long a window job and a quiet job may take (defaults 180 and 300) |

## What it does

In each VM, in phases. Each phase starts clean: whatever of the app is there (from before the run, or left by an earlier
failure, and anything of `previous.userPaths` in a profile) is removed first, recorded and not judged, so one failure does not spoil the routes after it.

| Phase | Steps |
|---|---|
| A | copy the installer in and check its SHA-256 inside the VM; check the VM is clean; install with the window; start the app; repair with the window; remove with the window |
| B | install quietly; repair quietly; remove from Windows' Apps list (the window it opens) |
| C | install quietly; remove quietly (the Apps entry's own command with `/quiet`) |
| D | install the previous release; open it as the signed-in person, then close it (only with `previous.open`); update it with the window; remove quietly (only with `previous`) |
| E | install the previous release; update it quietly; remove from Windows' Apps list (only with `previous`) |
| F | install quietly; prove the VM's network (before the install when the setup itself puts sharing there, `sharing.withInstall`); set up sharing as a person does, by the app's own buttons (`sharing.rules`) in the signed-in person's session; prove that it shares; remove from Windows' Apps list (only with `sharing`) |
| G | install quietly; open the app, then repair with the window; open it, then repair quietly; open it, then remove from Windows' Apps list (only with `app.openBefore`) |
| H | install the previous release; open it (by `previous.open` when set, otherwise `app.program`), then update with the window; open the app, then remove quietly (only with `app.openBefore` and `previous`) |
| I | install the previous release; open it, then update quietly; open the app, then remove with the window (only with `app.openBefore` and `previous`) |
| J | install the previous release; open it, then start an update with the window and cancel it while it runs (only with `window.cancelUpdate`) |

With `app.windowsFile`, every phase also opens the app and closes its window just before each removal (before the opening, for
a removal done with the app open; in phase F, right after the install, before sharing is set up).

"Open" is done as the signed-in person, who leaves the app running; with `app.otherSession` a second copy is then opened as
SYSTEM in session 0. Each opening records the app's processes in its own session, by name and process id.

Sharing is set up only once the VM has checked, as SYSTEM and just before, that an enabled Windows Firewall rule blocks
`sharing.block` from sending anything (outbound, to any address and port, on any network and interface, any protocol,
every profile and platform, for every user, service, app and package, whether or not the traffic is authenticated), and that
the firewall holds it (below); without both the step does nothing and fails. The rule must say Any for its profile and its
interface type: one that names Domain, Private and Public instead is refused. The test VMs keep such a rule of their own (matched by program, not name, so it never
counts as something the app left). Setting up lets nothing out: the block stays on what was set up, the step ends the
app's processes, and every phase starts with `sharing.services` stopped and deleted.

With `sharing.withInstall` the setup itself puts sharing on the PC, in every phase, with no check of its own just before. What
keeps it in is the check made before any step and, in phase F, where the install runs with the internet there, the check that
ends the network proof. The sharing program's own process, at `sharing.block`, is then noted and
left running after a step, held in by the block, and is no copy of the app left open; after a removal it counts as left behind.

Before any step, each VM is checked the same way, as SYSTEM: the VM's own rule must be there (an installer test's own
`LifecycleGuard-*` rules never count), no `LifecycleGuard-*` rule may be left from an earlier run that stopped part way, and
the firewall must hold it: every profile on, on for every interface (in force, in the PC's own settings and in Group Policy's) and taking the PC's own rules, the Windows Defender Firewall service running, and
no enabled rule that overrides block rules. A VM that fails this, or that cannot be checked, stops the whole run before any step is run in any VM (exit code 2, no record), and the record would fail
every step of a VM without this check in its evidence.

### Sharing is proved to work, through Cloudflare WARP only

A sharing program that is installed and set up may still share nothing, so phase F lets it out once and looks
(sgc-labs/sgc-shared#115). Sharing offers the connection to strangers, so the sharing program must never reach the
internet from this PC's own address: it is let out only through Cloudflare WARP, and only after the VM has shown that WARP
is its only way out. The rest of the VM is not held to WARP: while it has the internet, the WARP download, Cloudflare's
trace, the unblocked copy of the proof program (step 2) and whatever Windows does there go out directly.

1. The runner gives the VM a second network adapter on Hyper-V's "Default Switch" (`SgcLifecycle Internet`). It takes it
   away as soon as the sharing proof ends, as soon as a network proof fails, and also when the run stops part way.
2. **The network proof** (the step `prove-network`). The VM installs Cloudflare WARP when it has none (from Cloudflare's own
   address, only with Cloudflare's valid signature), connects it, and adds two firewall rules that block the program at
   `sharing.block` on every adapter but WARP's and loopback. A small program compiled from `tools/lifecycle/Probe.cs` is put
   at that very path, a second copy elsewhere where no rule names it, and both try the internet over TCP and UDP with WARP
   connected, disconnected and connected again. The proof holds only when the program at the sharing path gets out through
   WARP and is stopped every other way, while the copy gets out without WARP (so a block is a block, not a dead network).
   A try that was not made is a failure. The VM's own block on all of the program's traffic is back on when the step ends.
3. Sharing is set up as before, behind that block.
4. **The sharing proof** (`15-prove-sharing`), refused unless the network proof passed in this run. The VM turns its own
   all-traffic block off (the two WARP rules stay) and restarts `sharing.services`. Then, again and again: WARP, the rules
   and the firewall are checked, and that no program of the sharing program's name runs from anywhere else (the rules name
   one path); the app's window is read in the signed-in person's session, with a picture. It passes once
   `sharing.prove.status` says words matching `sharing.prove.ready`, with every service of `sharing.services` running and a
   process of the sharing program there, and the next check of the block still passes. A check that fails stops sharing at
   once. However it ends, the app's processes are ended, sharing is stopped, the block goes back on, a WARP the run installed
   is removed, and the services are started again behind the block. When the VM's own rule is not in force again, or the
   firewall would not hold it, the two WARP rules stay, the services stay stopped and the step fails.

No IP address is written to the evidence. The two proofs count under `uninstall` in the record, whose format is unchanged.

Before each repair (when `app.program` is set) the app is damaged: its processes are ended and `app.program` is deleted,
so the repair has something to put back. A repair done with the app open (phase G) is not damaged: the open app is what it
meets. After every step the VM's state is taken: the Apps entries, everything in `owns`,
the Windows Installer upgrade codes and their products, and the app's processes (which are then ended, so nothing shares
from a VM). A step passes only when:

- its program ended by itself with exit code 0 or 3010;
- a window step pressed every button its `window` rules name (a window that closed by itself before them fails);
- a repair was tried on the damaged app: the damage was done in that VM and `app.program` was really removed;
- the VM read its state in full (a part it could not read, such as a refused registry key, fails the step);
- after an install, a repair or an update: exactly one entry of the app in Windows' Apps list, the setup's, named
  `displayName`, at the version in the version file (and with its suffix, when the entry shows one), and `app.program` is
  there; after an update, no product of the previous release's upgrade code is at any other version, and nothing of
  `previous.userPaths` is left in any profile (with `previous.userPathsKeptByQuiet`, a quiet update may leave any of
  those paths);
- after the previous release is opened: it was running `openSeconds` later, it is still installed, and every one of
  `previous.userPaths` is in a profile (otherwise the update's removal of them would go untested);
- after sharing is set up: the block was checked in that VM, every button of `sharing.rules` was pressed, the app's window
  title then matched `sharing.doneTitle` (or its words matched `sharing.started`, before and after), everything in `sharing.expect` is there, and so is the file `sharing.supportLog`,
  written by the app's helper (otherwise the removal of them would go untested; the VM only looks for the log and never
  makes one);
- after the network proof: it was made for the program at `sharing.block`, every try is there, the program reached the
  internet through WARP and no other way, the address the internet saw through WARP was not the one without it, and the VM's
  block was on again. The gate judges the tries itself, with the same function the VM ran before it let sharing out;
- after the sharing proof: every check of WARP and the block while sharing was let out passed, the app said it was sharing
  between two of them with its services running, and afterwards sharing was off and the block on again. A step that did not
  run, was refused or left anything unread fails; there is no skipping it;
- after a removal: nothing in `owns` is left; after the removal in phase F, also the file `sharing.supportLog` was looked
  for and is gone (sgc-labs/sgc-shared#103). With `app.windowsFile`, the VM looked for it in each profile: after a quiet
  removal it and the folders that hold it may be left in the profile the step before saved it in, and in no other, with
  nothing beside it under those `userPaths`; after the removal by
  the setup window or Windows' Apps list it is gone (sgc-labs/sgc-shared#211);
- after the app is opened and its window closed (`app.windowsFile`): the window took the close message, and `app.windowsFile`
  was written in the person's profile after the opening;
- after an opening: it read no error, and the app was running in that session `app.startSeconds` later (with
  `app.otherSession`, in session 0 too);
- after a job done with the app open: its exit code is exactly 0 (3010, a restart needed, fails); it was opened just
  before; none of the processes the openings recorded is still running; it left the setup's own log (`<step>.log`, Burn's)
  with no line saying a restart is required or was begun (`restart: Required` or `Initiated`, `restarting: Yes`,
  `restart initiated: Yes`, `ba requested restart: Yes`, the setup window's `restart True`); and it left a Windows Installer log
  (`<step>_*.log`, which Burn writes beside its own) with no line that shows a file still in use, a restart, or a second
  closer: `Info 1603`, `Info 1902`, `Info 1903`, "is being held in use", "Scheduling reboot operation",
  `ReplacedInUseFiles`, or a Restart Manager line saying it shut down programs that held files in use, that they were
  restarted, that a program holds files in use, or that a reboot will be required or necessary. One line is passed over,
  because it is the designed path: "RESTART MANAGER: The user chose to go on with the installation, although a reboot will
  be required.", which Windows Installer logs when the setup window tells it to go on (`docs/decisions.md`, 11 Dec 2026). It
  only predicts a restart; a real one still fails the job by its exit code (3010), `Info 1903` or `ReplacedInUseFiles`, and a
  copy left running fails it as above. A second line is passed over only when the job proves no restart was needed: "RESTART
  MANAGER: Did detect that a critical application holds file[s] in use, so a reboot will be necessary." It is Restart
  Manager's prediction at InstallValidate, before the MSI's own closing step, when a copy it may not shut down (such as the
  one in session 0) holds a file; the kept runs of 11 Dec 2026 logged it in a repair, an update and two removals that then
  ended with 0, `restart: None` and no copy left. It is passed over only when all of these hold: exit code 0; the setup's
  log says "Apply complete, result: 0x0, restart: None" and "Exit code: 0x0, restarting: No"; no process of the app was
  running after the job (none in the state and none the state-taker stopped, so a copy started again with a new process id
  counts); and the state was read in full. Every other line above still fails the job beside it, and both lines are matched
  whole, in their case, with Windows Installer's prefix. Restart Manager shutting programs down fails on purpose: it is a second closer beside
  the MSI's own, which the setup window's answer no longer asks for, so a run made with the earlier answer (the update with
  the window of 10 Dec 2026, sgc-labs/PuddleJumper#139) fails this judge. After an update, the version check above shows the
  new release is the one installed. No process of the app is running after the job at all, opened before it or started
  again;
- after a job done with the app open, also (sgc-labs/sgc-shared#71): each copy the opening recorded ended before Windows
  Installer first removed or replaced `app.program` (the first `Executing op: FileRemove(...)` or `FileCopy(...)` line
  naming its file in the job's Windows Installer logs, which for an update from a release with other component ids is in the
  previous release's own removal). The job's own script holds each copy from before the setup starts and reads when it
  ended; both times are the VM's clock. A job with no such line fails, as does one where that time was not recorded. A
  setup window runs as the person and may not hold the copy in session 0 (`app.otherSession`): in a window job that copy is
  judged only on being gone after it. And no entry the job added to Windows' pending file renames
  (`PendingFileRenameOperations`, read before and after it) names a file of the app (`owns.paths`,
  `owns.processPathPattern`); a setup engine's own temporary file elsewhere is passed over;
- after the update with `window.updateOpen`: the Open button started a new copy of `app.program` in the person's session,
  whose file version is the new release's and whose program (by SHA-256) is not the one the open copy ran before the update.
  The job's script ends that copy once it has read it;
- after the cancelled update: its exit code is exactly 1602 (cancelled; 0 means it finished before the Cancel landed),
  every button of `window.cancelUpdate` was pressed, the previous release is still installed, and Windows' Apps list has no
  entry of the app at the new version. When the open copy ended, it ended before Windows Installer touched `app.program`,
  and the cancel left no file of the app in the pending file renames. A cancel that lands before Windows Installer touched
  the program leaves the app running, which passes, and so does the copy in session 0 (`app.otherSession`) after any cancel:
  the setup window cannot end it, the MSI's closing step that can never ran, and the rollback put back the file it runs from.

The verdict is PASS only when every planned step passed in every configured VM: install, repair and uninstall pass, and
upgrade passes (or is n/a when `lifecycle.json` has no `previous`). A step without evidence fails.

### What only a VM run shows

The tests in `tests/Lifecycle.Tests.ps1` check the plan and the judge on made-up evidence. They do not show that a real
installer behaves; only a run in the VMs does. In particular, until an app's run has passed with them:

- whether the app, open during an update, a repair or a removal, is closed and the job ends with 0 and no restart: this
  depends on the app and on its MSI's own closing step (`docs/decisions.md`, 11 Dec 2026; sgc-labs/sgc-shared#70);
- what the setup window does where Windows Installer reports files in use: the window answers by itself, and only a log of
  a real run shows which answer it gave;
- the "go on" answer (IDIGNORE) itself: the kept runs of 11 Dec 2026 show it in a quiet update and an update with the
  window (the go-on line, then exit 0 and `restart: None`), but only with this app and its MSI's own closing step, and
  Microsoft Learn says a restart will be required after IDIGNORE, so whether a run ends with 0 or with 3010 is known only
  from each run. Any other Restart Manager line about held files or a reboot fails the job until it is looked at;
- the sharing proof itself: it needs Cloudflare's download and WARP to connect from this PC's network, and the Tor Project's
  servers to answer the app. When they do not, the step fails, however good the installer is, and the run is made again;
- in a major upgrade, that the open app is closed before its files are touched: in the kept quiet update of 10 Dec 2026
  (sgc-labs/PuddleJumper#139) Windows Installer removed the previous release (`RemoveExistingProducts`), its program
  included, before the MSI's closing step ran and found the app still running. The job still ended with 0 and no copy was
  left, but the order is the app's MSI's to settle, and only a run shows it. The judge now fails such a run (the copy must
  end before the first line that removes or replaces the program). The update tested is from the previous release named in
  `previous`; an update between two releases that both close the app themselves is tested only once such a previous
  release is published;
- the second copy in session 0: whether the app's one-copy lock lets it run, and whether it is closed with the other. A
  second signed-in person (two people on one PC, each with the app open) is not tested: the VMs have one test account;
- the cancelled update: whether the Cancel lands while the update runs (a fast update may finish first, and the step
  fails), and what the window then says and offers (sgc-labs/sgc-shared#72);
- that a process id recorded at an opening was not reused by another program of the app before the state was taken.

Not tested at all: that the support log (`sharing.supportLog`) survives an update. Phase F proves only that a complete
removal deletes it. While `previous` is Puddle Jumper 0.8.0-beta, an update cannot keep the log: the beta's own removal,
which runs during the update, deletes the whole install folder, the log with it. That half is added once `previous` is
0.9.0 or later (sgc-labs/sgc-shared#104).

### What it does to a VM

The VMs are the family's throwaway test VMs, reached through their drop share and guest agent. `$HOME\.sgc-labs\test-vms.json`
lists them: their names, addresses, test accounts and where each saved credential is. That file belongs to the test PC and is
not committed; `tools/lifecycle/test-vms.example.json` shows its form, and `-VmList` names another. In a VM, a script
put in `C:\drop\sys` runs as SYSTEM, one in `C:\drop\user` in the test account's session.

For the run the test lets UAC elevate without a prompt (the window steps are driven by UI Automation, which cannot reach a
prompt on the secure desktop) and pauses the VM's reboot task; it keeps both settings as found and puts them back at the end, even after a
failure (a VM with no such reboot task has nothing to pause, and the run goes on without a word; a task that is there and cannot be paused fails the run). It leaves the app removed. The run cleans the VM itself, before each phase and at the end.

A VM may also name a Hyper-V checkpoint (`checkpoint` in that list, with its `vmName`), one made while the VM was clean. The
run then turns the VM off and puts it back to that checkpoint before the run (only when no other run can be using it, below),
starts it and waits for its drop share, and puts it back again after the run, however the run went. Everything done in the VM
since the checkpoint is thrown away. Hyper-V Administrators may do this without elevation. The run does not start when a
named checkpoint is not there, exactly once, under that name. After any trial by hand in a test VM, put the VM back to its
checkpoint: shutting it down is not enough, as a firewall rule or a setting it changed stays.

For phase F the runner also changes the VM's network adapters from this PC, so each VM in that list names its Hyper-V
VM (`vmName`) and the account that runs the test must be in Hyper-V Administrators. The run does not start without both.
While the adapter is there the whole VM has the internet; only the sharing program is held to WARP.

One run at a time in a VM: a run makes `lifecycle.lock` in the VM's drop share and leaves out a VM that already has one
(the record then fails that VM). A run that was killed leaves its lock; remove it by hand once no run is going. A run also
holds a lock on this PC for each of its VMs, by its Hyper-V name and by its address, from before anything is done to the VM
until the run ends, and leaves out a VM another run on this PC holds by either. Two entries in the list with the same Hyper-V
name or address are one VM, and a run that names both does not start. Write a VM's address the same way in every list: the lock
compares it as text. Before the checkpoint is put back, a VM that is running must have a drop share that can be read
and has no `lifecycle.lock`; a VM that is saved, paused or starting, or whose share cannot be read, is left out, as whether a
run is using it cannot then be seen: turn it off first.

## The record

Everything the VMs wrote (each state, each exit code, the setup's own logs, every page of its window as a picture) is copied
into `docs/audit/reports/<time>-lifecycle/`, with `run.json` (the commit, the committed `lifecycle.json`, the expected
version, the installer's name and SHA-256) and `manifest.json` (the SHA-256 of every evidence file). The record beside it,
`<time>-lifecycle.json`, is written from that folder alone by `tools/SgcLifecycle.psm1`:

```json
{ "kind": "lifecycle", "format": 1, "tool": "Invoke-InstallerLifecycle", "commit": "<full id>", "time": "<UTC>",
  "verdict": "PASS", "install": "pass", "repair": "pass", "upgrade": "pass", "uninstall": "pass",
  "expectedVersion": "0.9.0", "windows": ["10", "11"], "vms": ["PJTEST", "PJTEST10"],
  "installers": [ { "name": "PuddleJumperSetup-0.9.0.exe", "sha256": "<hex>" } ],
  "evidence": "<time>-lifecycle", "manifestSha256": "<hex>", "steps": [ { "vm": "...", "step": "03-install-window", "result": "pass", "why": "" } ] }
```

A failed step makes the record FAIL, and the record is written either way. Reports stay on the test PC (git-ignored).

## How the gate checks it

`tools/Test-ReleaseGate.ps1 -Stage Release` (the push hook for tags, the Claude Code hook for releases) takes the newest
lifecycle record of that exact commit (a record of an earlier commit tested another build, even when only the version
changed since) and, with `Test-LifecycleRecord`:

- checks that `manifest.json` is the one the record names and that every evidence file is listed, unchanged and present;
- checks that `run.json` used the `lifecycle.json` committed at that commit and expected the version its version file says;
- works the record out again from the evidence and refuses it if any field differs;
- then needs PASS, and at least one installer file, none of them a trial build, each with the SHA-256 that was tested: the `-Installer` files or, when
  none is given (a tag push), those named once in the repository's git settings with
  `git config --add sgc.releaseInstaller <path>`;
- needs the record to cover every Windows the app ships for: `installerWindows` in `release-gate.json` (`["10", "11"]`
  when it names none);
- takes upgrade `n/a` only for a first release: when a release is tagged before the commit, the record must have tested
  the upgrade from it, unless the maintainer's sign-off is recorded beside the record as `<record>.approved.md`.

A record that cannot be checked counts as a refusal. This stops mistakes: a record written or edited by hand, evidence
changed after the run, a test of another commit, config or installer. It does not stop forgery: someone who writes fake
evidence and runs the module over it gets a record the gate accepts. The records are trusted because only this tool writes
them, on the test PC, as AGENTS.md section 7 says.
