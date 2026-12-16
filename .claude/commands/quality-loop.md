---
description: Build a feature or component, then run up to 4 strict-reviewer passes, fixing every FAIL item between passes
argument-hint: <feature or component to build or review>
---

Build `$ARGUMENTS`. If it already exists, skip the build and review it as it is.
After building, run an iterative quality loop (max 4 passes):

1. Run the build, tests, and a Windows CPU/memory + leak check script.
   - Use PowerShell syntax (Windows PowerShell 5.1 if the target is 5.1).
   - For a PowerShell project with no build step, "build" means parsing every
     changed .ps1 with `[System.Management.Automation.Language.Parser]::ParseFile`
     and getting zero errors.
   - If the project has no tests or no leak-check script, write them first
     (under `tests/` and `tools/`) and say so.
   - Tests: `tests\check.ps1` (exit code = failures), with `-Ps` where the repository has `tests\Test-Chappaai.ps1`.
   - CPU/memory/leak check: `tools\Audit-App.ps1`, which writes `.audit\metrics.json`
     and `.audit\ui-snapshot.png`. For Chappa'ai:
     `tools\Audit-App.ps1 -ExePath powershell.exe -ArgumentList '-NoProfile -ExecutionPolicy Bypass -File Chappaai.ps1' -WindowTitle "Chappa'ai" -WarmupSec 8 -SoakSec 120`
     Stop any running Chappa'ai first so only one instance is measured.
2. Dispatch `strict-reviewer` in a fresh subagent context (no fork). Give it only
   the target files, the check and profiler results, and how to reach the running
   app: its URL, or for a desktop app its process ID and window title.
3. If `strict-reviewer` returns `FAIL`, fix every item in its prioritised list,
   re-run the checks, and re-score with a new fresh reviewer.
   - A fix that would change behaviour set by a product decision, or touch anything outside
     the project (services, ACLs, other folders), is reported, not applied.
4. Stop when all categories score 9 or higher, or after 4 passes, and print a
   summary table of scores per iteration:

   | Pass | Architecture | Security | CPU/Memory/Leaks | UI/UX & A11y | Verdict | Fixed this pass |

A clean pass here is not release readiness. A version bump, final build, tag or release also needs the pre-release gate (`AGENTS.md` section 7, `/release-gate`).
