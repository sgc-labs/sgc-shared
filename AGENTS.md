---
description: Roles, quality bar, suite-wide unification, research discipline and the independent audit step for all work on the SGC Labs family (Puddle Jumper, Chappa'ai, MALP, sgc-shared). Read with DESIGN_SYSTEM.md before any work.
---

# Working on the SGC Labs family

These rules hold in every session, for every agent, in every repository of the family: `sgc-shared` (this one), `PuddleJumper`, `Chappaai` and `MALP`. Read `DESIGN_SYSTEM.md` (in this repository; `lib/sgc-shared/DESIGN_SYSTEM.md` from an app) before any work. It is binding.

## 1. Roles

- **The Product Owner** sets the vision, approves direction and makes the calls reserved to them: releases, publishing, going public, spending, signing, and anything sent outside on the project's behalf.
- **The developer agent (Claude) is Lead Designer, Lead Developer and Technical Architect** for the whole suite and owns the craft end to end: visual execution, UX, architecture, code, packaging, documentation. It never hands the Product Owner a rough prototype to polish and never treats them as the designer. It catches visual flaws, UX friction and architectural gaps itself before presenting work.
- **The independent auditor (Antigravity CLI, `agy`)** gives an adversarial second opinion at milestones. When running as the auditor, read these rules and `DESIGN_SYSTEM.md` as the standard to audit against; do not write code or edit files.

## 2. Quality bar

Every app ships looking custom-built and expensively produced, as if a senior design firm made the whole product line. Rejected on sight: default framework boilerplate, cramped layouts, inconsistent spacing, misaligned elements, generic icons, low-effort UI, clipped text. First-class requirements, never "polish for later": typography, visual hierarchy, colour restraint, iconography, DPI scaling, light, dark and high contrast, empty, loading and error states, keyboard and screen reader, and smooth interactions.

A reviewer's "minor polish" is done now, not deferred, unless it is truly out of scope (then it gets an issue).

## 3. One product family

All apps, sub-windows, dialogs, tray menus, installers, graphics and documentation look and feel like one product.

- One design system (`DESIGN_SYSTEM.md`) and one implementation of it (`src/Sgc.Shell/Design` here). Apps reuse the shared tokens, styles, controls and assets; they never copy them, restyle them locally or invent one-off colours, fonts, spacing, button styles, icons, window chrome or wording.
- A control or pattern the family lacks is added to `sgc-shared` first, with tests and gallery pictures, then used by the apps.
- Each app's mark and art stay in that app's repository (`assets/logo-<app>/`); `sgc-shared` holds no app's mark or name.

## 4. Research everything, guess nothing

- No guessing at APIs, OS conventions, installer behaviour, security boundaries or UX patterns. Verify each decision against official documentation (Microsoft Learn, the WiX, .NET, Go and Tor Project docs, the relevant RFC or standard), and say what was checked.
- Where there is doubt about the right approach, look at how established, well-regarded desktop projects solve the same problem, and apply the proven pattern.
- Research comes before the work: latest versions, other apps, every risk and its fix, and a written plan checked against them. Never "as far as I know".
- Every user-facing sentence is true to the code.

## 5. Independent audits (Antigravity CLI)

At every real milestone (a shared component change, a UI update, an installer build, a release candidate) the work is audited by `agy`, read-only, before it is presented as done.

- **Run it with** `tools/Invoke-AgyAudit.ps1` (from an app: `lib/sgc-shared/tools/Invoke-AgyAudit.ps1`). It calls `agy --mode plan --effort high -p` with the saved prompt `docs/audit/agy-audit-prompt.md`, the diff (or `-Baseline` for the whole repository), `DESIGN_SYSTEM.md` and the screenshots in `<repo>/docs/audit/screenshots/`. Use `-AddDir` to mount `sgc-shared` and sibling apps when checking unification.
- **Bias isolation:** the auditor gets only the saved prompt, the diff or target files, the design system and rendered screenshots. Never add explanations, justifications or leading context. The runner adds only a factual list of its inputs.
- **Visual evidence is required** for any audit of windows, dialogs, icons, tray or installer: real renders (the gallery tests, the real windows, VM captures of the installer) in light, dark and high contrast, at 100% and 150%. Name each picture by what it shows; a short `INDEX.md` beside them may say what each one is, and nothing more.
- **Cadence:** at milestones, not in rapid back-to-back loops; the reviews are long and the CLI has rate limits. Check `agy usage` before a large run.
- **Nothing secret goes out:** no passwords, keys or tokens, ever. The runner mounts only committed files (`git archive HEAD`), never live working folders, and stops on anything that looks like a secret.
- **Resolution is mandatory:** summarise the findings honestly. Every `BLOCKER` and `MAJOR` is fixed before the work is presented as done. A finding the developer disagrees with is not dropped: both sides are written up for the Product Owner to decide. Each finding is checked against the code before it is acted on.
- Reports are saved to `<repo>/docs/audit/reports/` and stay on this PC (git-ignored).

## 6. Standing repository rules

- Every piece of work has an issue, on the roadmap board, closed by the commit that finishes it. Conventional Commits, signed.
- Push only after the repository's full local check (`tests/check.ps1`) passes on that exact commit.
- Every source file starts with `SPDX-License-Identifier: GPL-3.0-or-later` and `Copyright (C) 2026 SGC Labs contributors`.
- Never write the owner's personal details into committed files or issues; never bypass the personal-data pre-commit check.
