---
description: Run the pre-release gate (AGENTS.md section 7) on this repository, in order, and report the verdict
argument-hint: [what is being released, e.g. 0.9.0]
---

Run the pre-release gate for `$ARGUMENTS` on this repository, exactly as `AGENTS.md` section 7 says (`lib/sgc-shared/AGENTS.md` from an app). Read `docs/audit/agy-release-audit.md` in the library first. Do every step, in order, without asking:

1. **Verify.** List every change since the last tag (`git log --oneline <last tag>..HEAD`). Check each user-facing one against `DESIGN_SYSTEM.md`, the official documentation and established reference projects. Fix what does not hold, through the normal check and commit.
2. **Pictures.** Run `tools/Update-AuditScreens.ps1` where the repository has one. For installer pages, run the virtual-machine capture script, and ask the Product Owner only for a screen no script can capture (a UAC prompt). Commit, so the tree is clean.
3. **Audit.** Check `agy usage` first, and say so if the cycles left will not fit. Then run the release audit, adding nothing to the prompt:
   `pwsh -NoProfile -File <sgc-shared>/tools/Invoke-AgyAudit.ps1 -Repo . -Release -SinceRelease`
   It reads what changed since the last audited release. Leave out `-SinceRelease`, for the whole repository, when the release has a new first number (1.0.0: the gate refuses the version bump otherwise) or the runner refuses it: no release tag or no audits of that release on this PC, more than 1,200,000 bytes to read, three audits of changes in a row, or another audit since that release that lists a `BLOCKER` or `MAJOR` or cannot be read. The runner says which before anything is sent.
4. **Fix and audit again.** Check every finding against the code. Fix every `BLOCKER` and `MAJOR`, run the full check, commit, and confirm with a verify audit of the change since the audit before it. Do no other work in between:
   `pwsh -NoProfile -File <sgc-shared>/tools/Invoke-AgyAudit.ps1 -Repo . -Release -Verify`
   Leave `-Model` out: the runner chooses `gemini-4-neon-high`, or the model of the audit this release began with when the change touches the security boundary: a path on the family's own list (`Get-SensitivePaths` in `tools/SgcAudit.psm1`) or one `sensitivePaths` names in `docs/audit/release-gate.json`. There it refuses any other `-Model` unless the Product Owner has approved it (`-OwnerApprovedVerifyModel`). The runner refuses a verify past its limit (150 files or 6,000 changed lines, since the audit before it and since the one this release began with): audit the whole repository then (step 3 without `-SinceRelease`). The runner allows at most three release audits per release, verifies included.
   - Before a verify is relied on, the sgc-shared checkout that the Claude Code hook runs `tools/Test-ReleaseHook.ps1` from (the path in the Claude Code settings) must be at a commit with this same gate: the hook runs the `Test-ReleaseGate.ps1` beside it, and an older gate there may refuse a verify that this one takes.
   - When findings are still open after that, or a finding is disputed, stop and put both sides to the Product Owner. The Product Owner's sign-off goes in `<report>.approved.md`, recorded word for word as given and written from nothing else.
   - The gate reads that file line by line. Beside their words it must hold these, each on a line of its own that starts at the left margin, outside any code block or HTML comment:
     - `Report SHA-256: <the report file's SHA-256>`, once (`(Get-FileHash -LiteralPath <report>.md).Hash` gives it);
     - `Signed off: MAJOR <number>` (or `BLOCKER <number>`) for each finding they accept, by the severity and number the report heads it with;
     - `Signed off: earlier MAJOR <number>` for each finding its Earlier findings section calls `NOT FIXED` that they accept, one signed off beside an earlier audit included.
   - A sign-off covers only the findings it names: the gate refuses while any `BLOCKER` or `MAJOR` is not named. It also refuses a finding named twice or not in the report, and any other line that begins with `Signed off` or `Report SHA-256`.
5. **Report:**
   - the verdict;
   - the report's path;
   - each finding and what was done about it;
   - what changed;
   - for an app, whether the installer lifecycle record exists for the exact installer to be published (made by `<sgc-shared>/tools/Invoke-InstallerLifecycle.ps1 -Repo . -Installer <file>` in the test VMs; `docs/installer-lifecycle.md`).

Then confirm the gate passes: `powershell -NoProfile -File <sgc-shared>/tools/Test-ReleaseGate.ps1 -Repo . -Stage Release` (with `-Installer <file>` for an app). Never tag, publish, bump or build a final package before it says PASS. Never write or edit an audit or lifecycle record by hand.
