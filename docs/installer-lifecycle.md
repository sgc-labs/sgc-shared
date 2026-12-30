<!-- SPDX-License-Identifier: GPL-3.0-or-later
     Copyright (C) 2026 SGC Labs contributors -->

# The installer test (lifecycle record)

An app's release needs its installer test: install, repair, upgrade and removal passed in the test machines, on the exact setup program that will be published ([`AGENTS.md`](../AGENTS.md), section 7). `tools/Invoke-InstallerLifecycle.ps1` runs it and writes the record the release gate reads. Nobody writes or edits a record by hand.

## Run it

From an app's checkout, on the test PC, not elevated:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File lib/sgc-shared/tools/Invoke-InstallerLifecycle.ps1 -Repo . -Installer <setup program>
```

| Parameter | Meaning |
|---|---|
| `-Repo` | the app's checkout. Reports go to the main checkout's `docs/audit/reports/` |
| `-Installer` | the file that will be published, byte for byte. A trial build is refused, here and by the gate: `-trial` in its name, or "Trial build, not for release" in the copyright line of its properties |
| `-Commit` | the commit it was built from (default `HEAD`). Its committed settings and version are used, never the working copy |
| `-Previous` | the last public release, when it is on this PC. Otherwise it is downloaded and checked against `previous.sha256` |
| `-Vm`, `-ReportsDir` | for trying the tool out. A run with `-Vm` fails the machines it leaves out |

Exit code **0**: the record says PASS. **1**: it says FAIL. **2**: nothing was tested, and there is no record.

A record can be checked only with the `tools/SgcLifecycle.psm1` it was written with. After that file changes, run the test again.

## The app's settings: `docs/audit/lifecycle.json`

Committed in each app that ships an installer.

| Key | What it is |
|---|---|
| `displayName` | the app's name in Windows' list of apps |
| `version.file`, `version.pattern` | the file with the version, and a regular expression whose first group is it |
| `vms` | the test machines, by name from `$HOME\.sgc-labs\test-vms.json` |
| `setupProcess` | a regular expression for the setup program's process names |
| `window.install`, `.repair`, `.update`, `.remove`, `.removeFromApps` | the buttons to press, in order, as `<AutomationId>=<regex of its name>`. `in[<regex>]:` before a button looks only in the window whose title matches and in the windows it owns. A rule in any other form is refused before a machine starts |
| `window.cancelUpdate` | the buttons that start an update and cancel it. `working:` before a button waits until the progress bar shows. Ids joined by `\|` are alternatives |
| `window.updateOpen` | the buttons of an update that ends with the finished page's Open |
| `window.removeThenKeep`, `window.removeThenDelete` | the buttons of a removal that asks about the person's files afterwards: one answers Keep, the other Delete. Both need `personal` |
| `personal` | the files that question is about. `folder`: where they are, under the profile. `files`: those of them to look at, none of them in `owns.userPaths`. `alwaysGo`: the ones a removal takes unasked. Needs both lists above. A part no one reads stops the run |
| `app.program`, `app.startSeconds` | the program, and how long it must stay up (default 10) |
| `app.windowsFile` | the file the app keeps its window places in, under the profile and inside one of `owns.userPaths`. Needs `app.program` |
| `app.openBefore` | `true`: also test each job with the app open. `owns.processPathPattern` must then match the process name as well as the path |
| `app.updatesItselfSince` | the first release whose app downloads and starts its own update, such as `1.2.3` (an ending such as `-beta` does not count). Needs `app.openBefore`. From the release after it the test does not start without `previous.updateCommand`. It never changes once released: a test in the app's repository holds it |
| `app.otherSession` | `true`: open a second copy as SYSTEM, in session 0 |
| `owns` | everything the app may put on a PC, all of which must be gone after a removal: `paths`, `userPaths` (in every account's profile, wherever Windows keeps it), `registry`, `userRegistry`, `runValuePattern`, `namePattern` (services, tasks, firewall rules, event sources, QoS policies, Apps entries), `processPathPattern`, `packageCachePattern`, `upgradeCodes` |
| `previous` | the last public release: `version`, `kind` (`msi` or `exe`), `url`, `sha256`, `upgradeCode`, `session` (`sys` or `user`). When it leaves things in a person's profile: `open`, `openSeconds` (default 20) and `userPaths`. `userPathsKeptByQuiet`: a quiet update may leave them. `updateCommand`: the switch that release's app gives the setup it starts |
| `sharing` | for an app with a sharing program: the next table |
| `windowSeconds`, `quietSeconds` | how long a job may take (180 and 300) |

| Key in `sharing` | What it is |
|---|---|
| `block` | the sharing program's path |
| `processPattern` | a regular expression for the process |
| `rules` | the buttons that start sharing. `on:` before a switch turns it on, and only one that was off and then reads as on counts |
| `endTitle`, `doneTitle`, `close` | for a start that opens a window of its own |
| `started` | in place of those three when none opens. `status`: where the app's window says what sharing is doing. `before` and `said`: its words before the press and once sharing has started |
| `withInstall` | when the setup itself puts sharing on the PC: what every install, repair and update must leave there |
| `expect` | what must be there once sharing has started, as `<kind>=<regex>` |
| `services` | the services that must run |
| `prove` | `status`, `ready`, `seconds`: where the window says that it is sharing, the words, and how long it may take |
| `supportLog` | the helper's log |

## What it does

Before any step, each machine's firewall is checked as SYSTEM. It must be on for every profile and interface and have no rule that overrides a block. The machine's own rule that blocks the sharing program must be there, with no `LifecycleGuard-*` rule left from an earlier run. If one machine fails this, the whole run stops: exit code 2, no record.

Each phase starts clean: whatever of the app is there is removed first. That is recorded and not judged.

| Phase | Steps |
|---|---|
| A | check the installer's SHA-256 in the machine; install with the window; start the app; repair and remove with the window |
| B | install and repair quietly; remove from Windows' list of apps |
| C | install and remove quietly |
| D | install the previous release and open it; update with the window; remove quietly |
| E | install the previous release; update quietly; remove from Windows' list |
| F | install quietly; prove the network (first, with `sharing.withInstall`); start sharing by the app's own buttons; prove that it shares; remove |
| G | with the app open each time: repair with the window, repair quietly, remove from Windows' list |
| H | with the app open: update the previous release with the window; remove quietly |
| I | with the app open: update the previous release quietly; remove with the window |
| J | with the app open: start an update with the window and cancel it |
| K | with the app open: start the setup with `previous.updateCommand`, as the previous release's own app does, and press nothing |
| L | install quietly; put the person's files there; remove with administrator rights and answer Keep |
| M | the same, and answer Delete |

A phase runs only when the settings name what it needs. Before a repair in A or B, the app's program is deleted, so that the repair has something to put back. With `app.windowsFile`, the app is also opened, and its window closed as a person closes it, before each removal in A to I.

L and M are for an app that asks what becomes of the person's files (`personal`). Windows' Settings starts a removal with administrator rights. Such a removal leaves the files alone, and a second setup asks about them with the person's own rights. The other phases remove the app quietly, or start the removal without administrator rights, so they never see that question.

### When a step passes

- **Every step:** exit code 0 or 3010, every named button pressed, and the machine's state read in full. A step without evidence fails, and so does one with a profile that could not be read.
- **Installed, repaired or updated:** one entry in Windows' list, with the right name and version, and the program there. After an update, nothing of the previous release is left.
- **Removed:** nothing in `owns` is left, nor the helper's log after phase F. One exception (#211): a quiet removal may leave `app.windowsFile` and its folders in the profile where it was just saved. The person's own removal deletes it.
- **Window closed before a removal:** it took the close message, and `app.windowsFile` was written after the app was opened.
- **Previous release opened:** everything in `previous.userPaths` is there, or its removal would go untested.
- **Sharing started:** the block was checked, every button was pressed, and everything in `sharing.expect` and the helper's log are there. The window's title says done, or with `started` its words changed as named and the services run that did not before.
- **Done with the app open:**
  - the exit code is 0, not 3010, and no process of the app is left;
  - each copy had ended before Windows Installer first touched the program. A copy in session 0 is judged only on being gone after a job with the window;
  - no file of the app is waiting for a restart;
  - the logs have no line about a file in use, a restart, or Restart Manager closing programs.
- **Ended with Open:** the copy it started is the new release.
- **Started by the app:** the setup was given that command, no button was pressed, and it opened the new release by itself.
- **The person's files put there:** the app was closed, and every file in `personal` is there with its SHA-256.
- **Removed, then asked:** as for every removal, and:
  - the exit code is 0, not 3010, and no setup program is left running;
  - the removal had administrator rights, and its log says that the second setup was started as the person and came up;
  - every button after the first was pressed in a window without those rights;
  - after Keep, every file in `files` has the SHA-256 it had before. After Delete, they and their folder are gone. Those in `alwaysGo` are gone after both.
- **Cancelled:** exit code 1602, the previous release still installed, and no entry of the new one.

With `app.updatesItselfSince`, the record also has `updateCommand`: `pass`, `fail`, or `nothing to run yet` while no earlier release updates itself. The last is not a pass. The run says so; the release gate does not.

Two Restart Manager lines are passed over. "The user chose to go on with the installation" is the designed path. "Did detect that a critical application holds file[s] in use" is a prediction made before the MSI closes the app. It is passed over only when the exit code, the setup's log and the machine's state all show that no restart was needed.

### Sharing is proved through Cloudflare WARP only

A sharing program that is installed may still share nothing, so phase F lets it out once and looks (#115). It must never reach the internet from this PC's own address.

1. The run gives the machine a network adapter, and takes it away as soon as the proof ends, fails or stops.
2. **The network proof.** The machine installs WARP from Cloudflare, with its valid signature, and blocks the sharing program on every adapter but WARP's. A small test program at that same path then tries TCP and UDP with WARP on, off and on again. A second copy elsewhere shows that the network works without WARP. The proof holds only when the first gets out through WARP and no other way.
3. Sharing is started behind a firewall rule that blocks all of its traffic. Without that rule, or when the firewall does not hold it, the step does nothing and fails. The rule must say Any for its profile and its interface type. With `sharing.withInstall`, every install puts sharing there with no such check of its own. The check before the run holds it in, and in phase F the one that ends the network proof. The sharing program may then run on after a step, behind the block, but not after a removal.
4. **The sharing proof.** That rule is lifted, and WARP's rules stay. WARP and the block are checked again and again while the app's window is read. It passes when the window says that it is sharing, with the services running, and the next check still holds. A failed check stops sharing at once. If the block cannot be put back afterwards, WARP's rules stay, sharing stays stopped, and the step fails.

The rest of the machine is not held to WARP while it has the internet. No IP address is written to the evidence. When Cloudflare or the Tor Project's servers do not answer, the step fails however good the installer is: run it again.

### What it does to a test machine

The machines are thrown-away ones, listed in `$HOME\.sgc-labs\test-vms.json` on the test PC (`tools/lifecycle/test-vms.example.json` shows the form). The account that runs the test must be in Hyper-V Administrators.

- For the run, Windows' permission prompt is answered by itself, since a script cannot reach it, and the machine's restart task is paused. Both are put back, also after a failure.
- The app is left removed.
- **A checkpoint.** A machine may name a Hyper-V `checkpoint` made while it was clean. The run puts the machine back to it before and after, and everything done since is lost. The run does not start when there is not exactly one of that name.
- **After a trial by hand,** put the machine back to its checkpoint. Shutting it down is not enough: a rule or setting that was changed stays.
- **One run at a time in a machine.** `lifecycle.lock` in its drop share marks it, and so does a lock on the test PC. A run that was killed leaves the first: remove it by hand.
- The lock on the test PC compares addresses as text, so write a machine's address the same way in every list.
- A machine that is saved, paused or starting, or whose share cannot be read, is left out: nobody can see whether a run is using it. Turn it off first.

### What it does not test

- Two people signed in at once, each with the app open. The second copy is in session 0.
- The previous release's app itself downloading and checking its update. Phase K gives the setup the command named in `lifecycle.json`, with a log file added; that it is the one the release really uses, a test in the app's repository holds.
- An update between two releases that both close the app themselves, until `previous` is such a release.
- The click on Uninstall in Windows' Settings itself. Phases L and M start the same command with the same rights.
- The question when an ordinary account removes the app with an administrator's password, and whether another person's files stay.
- The exit code of the second setup, and files of the app that `personal.files` does not name, after Keep in phase L.
- Real files of the app in phases L and M, when it has saved none: the test writes some under the same names.
- That the helper's log survives an update. The 0.8.0 beta's own removal deletes it, so this is added once `previous` is 0.9.0 or later (#104).

`tests/Lifecycle.Tests.ps1` checks the plan and the judge on made-up evidence. Only a run in the machines shows how a real installer behaves.

## The record, and how the gate checks it

Everything the machines wrote is copied into `docs/audit/reports/<time>-lifecycle/`: each state, exit code and log, and a picture of every page. `run.json` names the commit, the settings and the installer. `manifest.json` has the SHA-256 of every file. The record, `<time>-lifecycle.json`, is worked out from that folder alone, for a failed run too. All of it stays on the test PC.

`tools/Test-ReleaseGate.ps1 -Stage Release` takes the newest record of that exact commit. It refuses unless:

- the manifest is the one the record names, and every file is there and unchanged;
- the run used the settings committed at that commit, and expected its version;
- working the record out again gives the same one, and it says PASS;
- each installer to publish has the SHA-256 that was tested, and none is a trial build. For a tag, name them with `git config --add sgc.releaseInstaller <path>`;
- it covers every Windows in `installerWindows` (Windows 10 and 11 when none is named);
- it tested the upgrade, when an earlier release is tagged. Otherwise the maintainer's sign-off must be beside it, as `<record>.approved.md`.

This stops mistakes and not forgery: someone who writes false evidence and runs the module over it gets a record the gate accepts.
