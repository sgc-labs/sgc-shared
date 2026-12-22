<!-- SPDX-License-Identifier: GPL-3.0-or-later
     Copyright (C) 2026 SGC Labs contributors -->

# Review checklist

Each line is a mistake made more than once. Go through it before a push. It is the same in every repository of the family; what is particular to one app is in that app's own docs.

## Words (anything the person reads)
- [ ] Every sentence is true to the code or the program it describes. Where a sentence states a fact about a program the app runs, that fact is in the app's own docs, with how it was checked.
- [ ] For beginners: a button for every fix. Never "start the Windows service", never open a file or run a command. No jargon (broker, bridge, NAT, relay, data folder).
- [ ] Plain Australian English. A problem that clears by itself says so; a problem the person cannot fix is not shown as one they can.
- [ ] Colour is never the only signal: the sentence, a shape and a screen-reader name say the same.

## Windows (a change to a window, dialog, tray menu or setup page)
- [ ] Looked at, not only tested: light, dark and high contrast, 100% and 150% display scale, and 225% text on a 1366 x 768 screen. Nothing clipped, nothing off the screen.
- [ ] A window takes its size from the screen it is on, also when screens have different scales.
- [ ] The tray, its tooltip and the window say the same state, from the same reading.
- [ ] A timer or animation stops while its window is hidden, minimised, locked away or closed.
- [ ] Everything works from the keyboard. Focus is never lost, Enter presses the main button and Esc closes.
- [ ] A screen reader hears a change once, politely, and every control has a name.
- [ ] The words fit the window's recorded word count.
- [ ] What was run and what was only read from the code is said: which Windows, which screen reader.

## Code
- [ ] No `async void` without a catch that cannot end the app (and `OperationCanceledException` handled for exit).
- [ ] File, process and network work runs off the UI thread; results come back on it.
- [ ] Every timer, handler and handle is stopped or disposed on exit; nothing runs after `Dispose`.
- [ ] A time limit covers the whole operation, not just the first part (headers and body, process and its pipes).
- [ ] A button cannot be pressed twice; what a press came to is shown at once and stays long enough to read; keyboard focus is kept.
- [ ] No path from an environment variable. No link followed. No elevated work from a folder others can change.
- [ ] A page, a Settings page or a file is opened with `Sgc.Core.AsThePerson.Start`, never `Process.Start`, so a copy with administrator rights does not pass them on. A new place that starts a program is added to the app's list (`ProgramStarts` in its tests), with what it is for.
- [ ] A new dependency: licence is in `THIRD-PARTY-NOTICES.md` at the version used.

## Tests
- [ ] Each test fails if the behaviour it names is removed (no `NotNull`-only asserts, no early `return` that makes it vacuous). Check it: break the behaviour, see the test fail, put it back.
- [ ] No test can touch a real service, a real tor, or a folder outside its own scratch folder under the profile (not AppData: a packaged host redirects it).
- [ ] A test may instead use a folder of its own under `%TEMP%` (`[IO.Path]::GetTempPath()`), with a unique name, deleted when it ends, for files that only the test and the programs it starts read. A file an elevated program, a service or another account reads stays in the scratch folder under the profile.
- [ ] An app change is smoke-run: start the real exe, confirm it stays up, close it.
- [ ] `dotnet test` on the repository's solution passes (`tests\check.ps1` runs it); with `-Ps` too, which parses every PowerShell file the repository tracks (a pass stamp needs it wherever there is one).
- [ ] **No test goes quietly** (`tools\Test-WeakenedTests.ps1`, in `tests\check.ps1` and the Build). A commit that leaves a test file with fewer cases says so in its message (`Tests-Removed: owner/repository#123 SomeTests.cs -4 now: OtherTests.cs`, or `none:` and the reason: the issue, the file and the number must match, and the file after `now:` must hold a test). The full check also compares how many tests really ran with the newest earlier commit that has a stamp.
  - Read its "To look at" list: tests with fewer asserts, tests whose name went, tests that may skip themselves, changed files that say what is checked. The guard cannot tell a weaker assert from a better one, a real test from an empty one in its place, or whether the file after `now:` tests the same thing: that is for the reader.
- [ ] While working, `tests\fast.ps1` gives a quick answer. `-Test <class>` builds only the test project that holds the class (Release, warnings as errors) and runs that one class; with no argument it makes the checks before the build that `tests\check.ps1` makes, the Release build with warnings as errors and every plain test (each project's tests not marked `[Trait("Tier", "Window")]` or `[Trait("Tier", "Slow")]`), and its last line says how many test methods it left to the full check. It never replaces the full check, writes no pass stamp and does not start while a full check of the same worktree is running.
- [ ] A test class that shows a window is marked `[Trait("Tier", "Window")]`: `tests\fast.ps1` leaves it out, and in the full check a project with such a class runs in a lane of its own. A guard test in each project that has window tests (`TierRulesTests`, on `tests\Sgc.TestSupport\TierRules.cs`) fails when a test file that shows a window is not marked.
- [ ] While working, `tests\check.ps1 -Quick` leaves out the tests marked `[Trait("Tier", "Slow")]` (and runs a project that `tests\check-parts.json` splits whole, not in its parts). The default run runs every test; `-Quick` given together with `-Push` is turned off (the script says so), so a push never rests on the quick set. Mark a new test `Slow` only when it takes several seconds: the full run and the push still run it, and `-Quick` is only for a look while working.
- [ ] A window test that makes up a screen (`ScrollAccess.UseWorkArea`) or whose answer depends on how big a window can get is marked `[Trait("Screen", "Size")]`. A guard test (`ScreenLimitsTests`) fails when a test file that makes up a screen or shows a window out of sight is neither marked nor listed in its `NotSizeDependent` (a file listed there was passed on the emulated screen and asserts no size).
  - Why: GitHub's runner (1024 x 768) has a smaller screen than the monitors the tests are written on, and tests that passed here failed there. `tests\check.ps1` runs the marked classes a second time with that screen emulated (`SGC_EMULATE_SMALL_SCREEN=1`, the shared library's `tests\Sgc.TestSupport\ScreenLimits.cs`); `-EmulateAll` runs every test of the solution that way, which takes longer.
  - What it changes: a window on the real screen is held to 1024 x 768 and the work area to 1024 x 720 (the 48 px taskbar, read from a run on the runner); a window on a made-up screen may be as big as the test says. The step also runs at the runner's 100% scaling, whatever the PC's is (`__COMPAT_LAYER=DPIUNAWARE`): window frames and rounding differ by a unit or two between 100% and 150%. What it does not change: the fonts and the text size.
  - What is asserted at a small screen: the tightest screen a window is checked on is 1366 x 768 (a 720 px work area), and the tests make that one up. 1024 wide is below it, and no document says it is supported: the emulation only keeps a test from asking for a size the runner cannot give, and says nothing about how the window looks at 1024 x 768 at 225% text.
  - A test that truly needs the real screen is `[RealScreenFact]` (skipped while emulating, with the reason in the skip text); one that checks the emulation itself is `[EmulatedScreenFact]`.
  - One class by hand: `$env:SGC_EMULATE_SMALL_SCREEN = '1'; $env:__COMPAT_LAYER = 'DPIUNAWARE'; dotnet test <the test project> --filter "FullyQualifiedName~<the class>"; Remove-Item Env:\SGC_EMULATE_SMALL_SCREEN, Env:\__COMPAT_LAYER`.
- [ ] **The push gate.** Nothing reaches `main` on GitHub unless the full local check passed on that exact commit, because a failed Actions run wastes time and shows nothing a local run would not have. `tests\check.ps1 -Ps -Publish` (never `-Quick` or `-NoSmoke`) writes a pass stamp, `<git common dir>\sgc-check\passed\<full commit id>` (the switches, start and end time and the counts), only when every step passed, the tree had no uncommitted or untracked-but-not-ignored changes at the start and the end, and HEAD did not move; `tests\fast.ps1` never writes one. `.githooks\pre-push` (POSIX sh, `git` only; each clone sets it once, `git config core.hooksPath .githooks`) refuses a push that updates `refs/heads/main` unless its tip has a stamp, with one line naming the commit and the command to run. Allowed without a stamp: a push where every commit changes only `docs\`, `*.md` or `design-inbox` and the tip says `[skip ci]`; other branches, tags and deleting a branch are not gated. Stamps live in the common git directory, so a pass in any worktree counts for that commit; a new commit id (an amend, a rebase) needs a new pass.
  - `-Publish` builds the programs the app ships that are not in the repository (`sgc-launcher.exe`, and any the app builds itself) when they are missing (each build script checks its pinned `SHA256SUMS`), and says so.
  - A run that does smoke runs takes a machine-wide lock (the mutex `Global\SgcLabsFullCheck`), because two at once fail the smoke run falsely (an app runs once per account). The second run says once which worktree holds it (`<git common dir>\sgc-check\lock-holder.txt`), waits, and gives up after 45 minutes. `-NoSmoke` runs do not take it.
  - The helpers are in `tests\Sgc-CheckGate.ps1`; `tests\Test-PushGate.ps1` (in the library on every run of `check.ps1`; in an app when the library, a shared file or a script changed since it last passed, or with `-All`) tests the hook against a throwaway repository and a local bare remote, never GitHub, the stamp, tree-state and lock helpers, and `check.ps1` itself on a stand-in repository: side by side and one at a time print the same lines, a step that left no result is a FAIL, and the small-screen setting reaches only its step.
- [ ] Window tests get a thread made ahead (the shared library's `tests\Sgc.TestSupport\StaSpares.cs`): on the hidden desktop the first text box on a new thread was observed to wait about two seconds (cause not found), and a test that made its own thread would pay that itself.

## Report (a reviewer's)
- [ ] Each finding says the file and line, what goes wrong and for whom, how it was checked, and how bad it is. Worst first. What was not looked at is named.

## Commit
- [ ] Conventional Commit, signed, issue number in the subject; the issue says "done when" and is closed by the commit or has a comment saying what is left.
