<!-- SPDX-License-Identifier: GPL-3.0-or-later
     Copyright (C) 2026 SGC Labs contributors -->

# The release audit and the gate

The steps behind sections 5 and 7 of [AGENTS.md](../../AGENTS.md), read whenever that gate applies: a version bump, a final build, a tag, a release. Both bind: the rules are there, the steps, limits and conditions here. `.claude/commands/release-gate.md` runs the same steps, and has the lines a sign-off must hold.

## Before the audit

- Check `agy usage`, and say so when the release's cycles will not fit.
- Refresh the pictures with the app's `tools/Update-AuditScreens.ps1`. It draws the windows, dialogs and states (light, dark, high contrast; 100% and 150%; text size up to 225%) into `docs/audit/screenshots/rendered/`, and `-Release` runs it first.
- Pictures are made by the tooling, never by hand. Installer pages are captured by script in the test virtual machines. Ask the Product Owner for a picture only when no script can take it reliably (a UAC prompt on the secure desktop).
- An `INDEX.md` beside the pictures says what each one is, and nothing more. When the app commits `docs/audit/layouts.json`, the auditor gets a chosen set: the runner builds it and its index from that file, and the full set stays on this PC.
- Look for passwords in plain words, and for text inside pictures and archives.

## The audit

`tools/Invoke-AgyAudit.ps1` (from an app: `lib/sgc-shared/tools/Invoke-AgyAudit.ps1`) runs `agy` in read-only plan mode, effort high unless `-Model` names a model and level, with the saved prompt `docs/audit/agy-audit-prompt.md`, `DESIGN_SYSTEM.md` and the pictures in `<repo>/docs/audit/screenshots/`.

| Run | Reads |
|---|---|
| `-Repo <repo> -Release -SinceRelease` | what changed since the last audited release. Changed tests are only listed, unless they are part of the check itself, and each changed product file on the security boundary is sent in full |
| `-Repo <repo> -Release` | the whole repository |
| `-Repo <repo> -Release -Verify` | the change since the audit before it, and whether each open `BLOCKER` and `MAJOR` is fixed |

- The usual run is `-SinceRelease`. Audit the whole repository at 1.0.0 and any new first number, after three audits of changes in a row, and when the runner refuses `-SinceRelease`: more than 1,200,000 bytes to read, or another reason, which it gives.
- `-Release` needs a clean tree and mounts the family beside the repository. The runner can also read a diff (`-Base`) or the whole repository outside a release (`-Baseline`); there `-AddDir` mounts the family.
- The runner hands over an export of the committed files, never the working folder: each file at `HEAD` as git stores it, and `sgc-shared` at the commit the app pins. The pictures, and the diff of a run with `-Base`, do come from the working tree.
- Just before `agy` starts, it tests the name and content of every file against a list of secret file names and of key and token formats. On a match it sends nothing.
- Every run records the tokens it used. Reports and records go to `<repo>/docs/audit/reports/`, which git ignores.

## Fixing

- A verify audit has every `BLOCKER` and `MAJOR` still open named as fixed or not, signed off or not, and reports new problems in the change like any finding. Until it has, the work is not presented as done.
- A change of more than 150 files or 6,000 lines, since the audit before it or since the one this release began with, needs an audit of the whole repository.
- A verify chooses its own model, so leave `-Model` out unless the runner asks for it. `-OwnerApprovedVerifyModel` is used only on the Product Owner's word.
- The runner counts the release audits on this PC and refuses a fourth without `-OwnerApprovedExtraCycle`. That is a plain switch, used only on the Product Owner's word.
- Give the Product Owner a clear breakdown of what is still open. A sign-off is `<report>.approved.md`.

## The installer test

Only `tools/Invoke-InstallerLifecycle.ps1` writes the lifecycle record, from the virtual machines' evidence, into `docs/audit/reports/` ([the installer test](../installer-lifecycle.md)). The app's `docs/audit/lifecycle.json` says what it tests.

## What the gate accepts

`tools/Test-ReleaseGate.ps1` is set up per repository in `docs/audit/release-gate.json`. It looks at the newest release audit of the commit, or of the commit just before a version-only bump.

- The audit says `PASS` and lists no `BLOCKER` or `MAJOR`, or the Product Owner's sign-off names every one in it, whatever its verdict.
- A sign-off covers only the findings it names, and a finding only until the next audit. One still not fixed there is signed off again.
- An audit of a change counts only on an unbroken line of audits back to one of the whole repository: each change within its limit, no audit passed over, and every `BLOCKER` and `MAJOR` on the way fixed or signed off.
- An audit of the whole repository counts only when every other release audit of the same commit passed or is signed off.
- A tag or a release also needs the lifecycle record, and a release may have only the installer files it tested.

## What the hooks refuse

They run only where they are switched on, and whoever uses the PC can switch them off. Without an accepted audit:

- the commit hook refuses a version bump;
- the push hook refuses a tag;
- an app's release scripts refuse a final build;
- the Claude Code hook (`tools/Test-ReleaseHook.ps1`) refuses version edits, and the commands it recognises as making a git tag, or as making, uploading to or editing a GitHub release.

One exception, in the Claude Code hook only: a `gh release edit` that changes nothing but the notes (`--notes`, `-n`, `--notes-file`, `-F`, with `-R`). It needs the audit, or the sign-off, of the commit of every tag it names, but not the installer test. Only plain or single-quoted values count. Any other flag, verb or quoting, a chained release command, or text the hook cannot read with certainty is held as a release.

## On GitHub

The records stay on this PC. Once the gate passes on the tip of `main`, `tools/Start-ReleaseAttestation.ps1` pushes a branch named `attest/<commit>-<verdict>`. That starts the Audit workflow (`audit.yml`), which only reads the repository and checks what it can see: the same commit, the audited commit being that one or an ancestor of it, and only version lines changed since. Where the tag rule is switched on, it requires that workflow's passing `audit` check on the commit.
