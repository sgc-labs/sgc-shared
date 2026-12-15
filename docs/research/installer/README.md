<!-- SPDX-License-Identifier: GPL-3.0-or-later
     Copyright (C) 2026 SGC Labs contributors -->

# Installer research (8 Dec 2026)

The notes behind the family's installer: one setup `.exe` (a WiX v7 Burn bundle with our own WPF window) carrying one MSI, and how it will be signed. They are a record of what was read and measured on 8 Dec 2026, not the current rules: where they and `DESIGN_SYSTEM.md` or an issue disagree, the rules and the issue win.

What was decided from them:

- The installer: WiX v7 with the family's own setup window, no Velopack (sgc-labs/PuddleJumper#109, sgc-labs/sgc-shared#42).
- Signing: 0.9.x ships unsigned; signing comes later through the SignPath Foundation, once the project has a public footprint (sgc-labs/PuddleJumper#110).

| File | What it covers |
|---|---|
| `installer-plan.md` | the plan, its risks and its review notes |
| `burn-risks.md` | what can go wrong with a Burn bundle and a WPF setup window, and each fix |
| `antivirus.md` | Smart App Control, SmartScreen and antivirus false alarms |
| `binaries.md` | the launcher, the helper and the proxy program, and what each one needs |
| `other-apps.md`, `research-apps.md` | how other desktop apps install and sign |
| `reuse.md` | what the three apps can share |
| `updates.md`, `versions.md` | updates and the versions of the tools |
| `signing.md`, `signpath.md`, `research-signpath.md` | the signing routes |
| `signpath-burn/` | whether SignPath signs a Burn bundle, and precedents |
| `wix-gpl/` | WiX's licences and GPL-3.0 |
| `indie/` | how small open-source Windows apps ship, signed or not |

Notes about the people behind the project and their own circumstances were left out.
