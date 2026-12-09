# The installer test (lifecycle record)

An app's release needs its installer test: install, repair, upgrade and removal passed in the test VMs on the exact setup
program that will be published (AGENTS.md section 7). `tools/Invoke-InstallerLifecycle.ps1` runs that test and writes the
record the release gate reads. Nobody writes or edits a record by hand: the gate re-derives every record from the evidence
it names and refuses one that does not match.

```powershell
# from an app's checkout, on the test PC, not elevated (Windows PowerShell 5.1 or PowerShell 7)
powershell -NoProfile -ExecutionPolicy Bypass -File lib/sgc-shared/tools/Invoke-InstallerLifecycle.ps1 `
    -Repo . -Installer artifacts/PuddleJumperSetup-0.9.0.exe
```

| Parameter | Meaning |
|---|---|
| `-Repo` | the app's checkout (a worktree works; the reports go to the main checkout's `docs/audit/reports/`) |
| `-Installer` | the setup program to test, byte for byte the file that will be published |
| `-Commit` | the commit the installer was built from (default `HEAD`); its committed `docs/audit/lifecycle.json` and version file are used, never the working copy |
| `-Previous` | the last public release, when it is already on this PC; otherwise it is downloaded from `previous.url` and kept in `%LOCALAPPDATA%\SGC Labs\lifecycle-cache\<sha256>\` |
| `-Vm` | only these of the configured VMs, for trying the tool out: the record then says FAIL for the others, so it never lets a release through |
| `-ReportsDir` | somewhere else for the evidence and the record (for trying the tool out) |

Exit code: **0** the record says PASS, **1** it says FAIL, **2** the run could not be made (nothing was tested, no record).

## The app's settings: `docs/audit/lifecycle.json`

Committed in each app that ships an installer (`"installer": true` in `docs/audit/release-gate.json`).

| Key | What it is |
|---|---|
| `displayName` | the name of the setup's entry in Windows' Apps list |
| `version.file`, `version.pattern` | the committed file holding the version and a regular expression whose first group is it; the installed entry must show this version |
| `vms` | the test VMs the release must pass in, by name from `tools/lifecycle/test-vms.json` |
| `setupProcess` | a regular expression matching the setup program's process names (its window is found by them) |
| `window.install`, `.repair`, `.update`, `.remove`, `.removeFromApps` | the buttons pressed in the setup window, in order, as `<AutomationId>=<regex of its name>` (`APrimary`, `ASecondary`, `ADanger`): what a person would press for that job, ending with the button that closes the window |
| `app.program`, `app.startSeconds` | the app's program, started after the first install; it must still be running after this many seconds (default 10) |
| `owns` | everything the app may put on a PC, all of which must be gone after a removal: `paths` (files and folders), `userPaths` (under each user profile), `registry`, `userRegistry` (under each user's hive), `runValuePattern` (Run values), `namePattern` (services, scheduled tasks, firewall rules, event sources, QoS policies, Apps entries), `processPathPattern` (running programs), `packageCachePattern` (the Package Cache), `upgradeCodes` (the MSI's Windows Installer upgrade codes) |
| `previous` | the last public release, when there is one: `version`, `kind` (`msi` or `exe`), `url` (https), `sha256`, `upgradeCode`, `session` (`sys` or `user`) |
| `windowSeconds`, `quietSeconds` | how long a window job and a quiet job may take (defaults 180 and 300) |

## What it does

In each VM, in phases. Each phase starts clean: whatever of the app is there (from before the run, or left by an earlier
failure) is removed first, recorded and not judged, so one failure does not spoil the routes after it.

| Phase | Steps |
|---|---|
| A | copy the installer in and check its SHA-256 inside the VM; check the VM is clean; install with the window; start the app; repair with the window; remove with the window |
| B | install quietly; repair quietly; remove from Windows' Apps list (the window it opens) |
| C | install quietly; remove quietly (the Apps entry's own command with `/quiet`) |
| D | install the previous release; update it with the window; remove quietly (only with `previous`) |
| E | install the previous release; update it quietly; remove from Windows' Apps list (only with `previous`) |

After every step the VM's state is taken: the Apps entries, everything in `owns`, the Windows Installer upgrade codes and the
app's processes (which are then ended, so nothing shares from a VM). A step passes only when:

- its program ended by itself with exit code 0 or 3010;
- after an install, a repair or an update: exactly one Apps entry named `displayName` from a setup program, at the version
  in the version file, and `app.program` is there; after an update, nothing of the previous release is registered;
- after a removal: nothing in `owns` is left.

The verdict is PASS only when every planned step passed in every configured VM: install, repair and uninstall pass, and
upgrade passes (or is n/a when `lifecycle.json` has no `previous`). A step without evidence fails.

### What it does to a VM

The VMs are the family's throwaway test VMs (`tools/lifecycle/test-vms.json`), reached through their drop share and guest
agent: a script put in `C:\drop\sys` runs as SYSTEM, one in `C:\drop\user` in the test account's session. For the run it
lets UAC elevate without a prompt (the window steps are driven by UI Automation, which cannot reach a prompt on the secure
desktop) and pauses the VM's reboot task; it keeps both settings as found and puts them back at the end, even after a
failure. It leaves the app removed. Hyper-V checkpoints are not used (they need elevation on the test PC): the run cleans the
VM itself, before each phase and at the end.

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
lifecycle record covering the commit and, with `Test-LifecycleRecord`:

- checks that `manifest.json` is the one the record names and that every evidence file is listed, unchanged and present;
- checks that `run.json` used the `lifecycle.json` committed at that commit and expected the version its version file says;
- works the record out again from the evidence and refuses it if any field differs;
- then needs PASS, and every `-Installer` file to have the SHA-256 that was tested.

A record that cannot be checked counts as a refusal. This stops mistakes: a record written or edited by hand, evidence
changed after the run, a test of another commit, config or installer. It does not stop forgery: someone who writes fake
evidence and runs the module over it gets a record the gate accepts. The records are trusted because only this tool writes
them, on the test PC, as AGENTS.md section 7 says.
