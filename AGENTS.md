---
description: Roles, quality bar, suite-wide unification, research discipline, the independent audit and the pre-release gate for all work on the SGC Labs family (Puddle Jumper, Chappa'ai, MALP, Window of Opportunity, sgc-shared). Read DESIGN_SYSTEM.md before any UI, wording, installer or documentation work.
---

# Working on the SGC Labs family

These rules hold in every session, for every agent, in every repository of the family: `sgc-shared` (this one), `PuddleJumper`, `Chappaai`, `MALP` and `Window-of-Opportunity`. Read `DESIGN_SYSTEM.md` (in this repository; `lib/sgc-shared/DESIGN_SYSTEM.md` from an app) before any window, wording, installer, icon, tray, motion or documentation work. It is binding.

Window of Opportunity joined on 29 December 2026 and its repository is private for now. Every rule here holds for it, the full check included, with one difference: the independent audit, the release gate and the installer test start with its first public release. Its design exceptions are in `DESIGN_SYSTEM.md`, section 1.2.

## 1. Roles and decisions

- **The Product Owner** sets the vision and approves direction.
- **The developer agent (Claude) is Lead Designer, Lead Developer and Technical Architect** for the whole suite and owns the craft end to end: visual execution, UX, architecture, code, packaging, documentation. It never hands the Product Owner a rough prototype to polish and never treats them as the designer. It catches visual flaws, UX friction and architectural gaps itself before presenting work.
- **It works without asking:** it researches, chooses the cleanest proven pattern, checks it against `DESIGN_SYSTEM.md` and builds it end to end. A major architectural decision gets a short record (in the repository's `docs/decisions.md`, or the final summary).
- **It stops for the Product Owner only on their calls:** app scope, user-facing direction or brand identity; breaking backwards compatibility or changing a data format; a major new third-party dependency or any paid or hosted service; a real trade-off between two valid approaches; releases, publishing, going public, signing, spending, and anything sent outside on the project's behalf; and a disputed audit finding (section 5).
- **The independent auditor (Antigravity CLI, `agy`)** gives an adversarial second opinion before each public release. When running as the auditor, read these rules and `DESIGN_SYSTEM.md` as the standard to audit against; do not write code or edit files.

## 2. Quality bar

Every app ships looking custom-built and expensively produced, as if a senior design firm made the whole product line. Rejected on sight: default framework boilerplate, cramped layouts, inconsistent spacing, misaligned elements, generic icons, low-effort UI, clipped text. First-class requirements, never "polish for later": typography, visual hierarchy, colour restraint, iconography, DPI scaling, light, dark and high contrast, empty, loading and error states, keyboard and screen reader, and smooth interactions.

A reviewer's "minor polish" is done now, not deferred, unless it is truly out of scope (then it gets an issue).

## 3. One product family

All apps, sub-windows, dialogs, tray menus, installers, graphics and documentation look and feel like one product.

- One design system (`DESIGN_SYSTEM.md`) and one implementation of it (`src/Sgc.Shell/Design` here). Apps reuse the shared tokens, styles, controls and assets; they never copy them, restyle them locally or invent one-off colours, fonts, spacing, button styles, icons, window chrome or wording.
- **Shared first:** a flaw or change in anything the family shares (a token, style, icon, control, dialog layout, installer template) is fixed in `sgc-shared` first, with tests and gallery pictures, never patched in one app; then every affected app takes it (submodule bump, `lib/sgc-shared/tools/Sync-AppFiles.ps1 -Repo . -Update`, its full check) in the same piece of work, so the suite never drifts.
- Each app's mark and art stay in that app's repository (`assets/logo-<app>/`); `sgc-shared` holds no app's mark, art or settings. Its code, comments, tools and tests may name the apps.

## 4. Research everything, guess nothing

- No guessing at APIs, OS conventions, installer behaviour, security boundaries or UX patterns. Verify each decision against official documentation (Microsoft Learn, the WiX, .NET, Go and Tor Project docs, the relevant RFC or standard), and say what was checked.
- Where there is doubt about the right approach, look at how established, well-regarded desktop projects solve the same problem, and apply the proven pattern.
- Research comes before the work: latest versions, other apps, every risk and its fix, and a written plan checked against them. Never "as far as I know".
- Every user-facing sentence is true to the code.

## 5. Independent audits (Antigravity CLI)

Every public release is audited by `agy`, read-only, and nothing else is. Private builds, and changes between releases, get the full local check, the code checkers and our own security review.

- Run it with `tools/Invoke-AgyAudit.ps1`. Before that, read `docs/audit/agy-release-audit.md` (from an app, both under `lib/sgc-shared/`): it has the steps, the limits and what the auditor is given.
- The auditor gets only those inputs and a factual list of them. Never explanations, justifications or leading context.
- No password, key or token goes out, ever. The runner cannot see one in plain words, in a picture or in an archive: look for those yourself before a run.
- Check every finding against the code first. Fix every `BLOCKER` and `MAJOR` and confirm it with a verify audit, with no other work in between.
- At most two such cycles a release, never in rapid loops. What is still open then goes to the Product Owner. A further one is only on their word.
- A finding you disagree with is never dropped or skipped: stop, and put both sides to the Product Owner. Their sign-off is recorded beside the report, in their words, and lapses at the next audit.
- Reports and records stay on this PC.

## 6. Standing repository rules

- Every piece of work has an issue, on the roadmap board, closed by the commit that finishes it. Conventional Commits, signed.
- Push only after the repository's full local check (`tests/check.ps1`) passes on that exact commit.
- The check leaves out a script test only when nothing it covers has changed: an app, the library's own script tests; the library, its audit tests. The script decides from the changed files, never the person, and says what it left out.
- While working, `tests/fast.ps1` gives a quick answer: one test class, or every plain test. It never replaces the full check and writes no pass stamp.
- A document says why, and what a reader needs; the code and its tests say how it works now. Known gaps, privacy and the pages for users stay complete.
- Every code file (`.cs`, `.ps1`, `.go`, `.py`) starts with `SPDX-License-Identifier: GPL-3.0-or-later` and `Copyright (C) 2026 SGC Labs contributors`. The git hooks, the workflows, `dependabot.yml` and the issue templates carry the same two lines as comments.
- A comment gives a reason the code cannot show. No comment repeats a name. No dates, issue numbers or test results in the code: they belong in the commit. A type gets three lines at most, unless a security reason needs more.
- Before an app's public release that takes a new version of the library, `tools/Find-UnusedParts.ps1` names the shared types no app uses. Each goes out, or its reason is written down.
- Never write the owner's personal details into committed files or issues; never bypass the personal-data pre-commit check.
- **What checks the work changes only with the Product Owner's yes,** asked before the change: workflows, the release gate, hooks, agent settings, repository security settings and rules, this file and `docs/audit/agy-release-audit.md` included.

## 7. Pre-release gate (non-negotiable)

Before a version bump, a final release build, a tag, a GitHub release (draft or published, pre-release included), or calling a release milestone done, run all four steps in order, unasked. `docs/audit/agy-release-audit.md` has the details.

1. Verify every change since the last release against `DESIGN_SYSTEM.md`, the official documentation and established reference projects.
2. Refresh the pictures of every window, dialog, tray menu and installer page the release touches.
3. Commit, and run the release audit on the clean tree.
4. Fix every `BLOCKER` and `MAJOR`, confirm with a verify audit, and present the final verdict, the report's path and a short summary of what changed.

An app's release also needs its installer test: install, repair, upgrade and uninstall passed in the test virtual machines on the exact installer that will be published. Only `tools/Invoke-InstallerLifecycle.ps1` writes its record.

**Never:**

- bump, build a final package, tag, publish or call a release ready while a `BLOCKER` or `MAJOR` is open. Only the Product Owner's recorded sign-off, naming the finding, clears one that is not fixed.
- tag or publish a release without the Product Owner's word.
- work around the gate: no `--no-verify`, no hand-written records.

**Checked in code** by `tools/Test-ReleaseGate.ps1`. The checks on the PC are a guard against mistakes, not a security boundary: they run only where the git hooks (`core.hooksPath`) and the Claude Code hook are switched on. The boundary is on GitHub: the `audit` check on the tagged commit, which a repository's tag rule requires. That rule is switched on before the first release tag, on the Product Owner's word.
