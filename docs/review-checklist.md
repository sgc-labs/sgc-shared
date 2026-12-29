<!-- SPDX-License-Identifier: GPL-3.0-or-later
     Copyright (C) 2026 SGC Labs contributors -->

# Review checklist

Each line is a mistake made more than once. Go through it before a push. It is the same in every repository of the family; what is particular to one app is in that app's own docs.

## Words (anything the person reads)
- [ ] Every sentence is true to the code or the program it describes. A fact about a program the app runs is in the app's own docs, with how it was checked.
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
- [ ] A new dependency: its licence is in `THIRD-PARTY-NOTICES.md` at the version used.

## Tests
- [ ] Each test fails if the behaviour it names is removed: no `NotNull`-only asserts, no early `return` that makes it empty. Check it: break the behaviour, see the test fail, put it back.
- [ ] No test can touch a real service, a real tor, or a folder outside its own scratch folder under the profile (not AppData: a packaged host redirects it). A folder of its own under `%TEMP%`, with a unique name and deleted at the end, is fine for files that only the test and the programs it starts read. A file that an elevated program, a service or another account reads stays in the scratch folder.
- [ ] An app change is smoke-run: start the real exe, confirm it stays up, close it.
- [ ] A test taken away is named in the commit ([CONTRIBUTING.md](../CONTRIBUTING.md), "Taking a test away"). Read the "To look at" list of `tools\Test-WeakenedTests.ps1`: it cannot tell a weaker assert from a better one, a real test from an empty one in its place, or whether the test named instead tests the same thing.
- [ ] A test is marked for what it does. Guard tests fail when a window or screen mark is missing.

  | Mark | For | Effect |
  |---|---|---|
  | `[Trait("Tier", "Window")]` | a class that shows a window | `fast.ps1` leaves it out; the full check runs its project in a lane of its own |
  | `[Trait("Tier", "Slow")]` | a test of several seconds, and only then | `fast.ps1` and `check.ps1 -Quick` leave it out; the full check and a push run it |
  | `[Trait("Screen", "Size")]` | a window test that makes up a screen, or whose answer depends on how big a window can get | the full check runs it a second time as on GitHub's runner: 1024 x 768 at 100% |

  GitHub's screen is smaller than the ones the tests are written on, and tests that passed here failed there. The second run says nothing about how a window looks at that size: the tightest screen a window is checked on is 1366 x 768. `tests\Sgc.TestSupport\ScreenLimits.cs` has the details.

## The push gate
- [ ] Nothing reaches `main` unless the full check passed on that exact commit: `tests\check.ps1 -Ps -Publish`, never with `-Quick` or `-NoSmoke`. It writes a pass stamp only when every step passed on a clean tree, and `.githooks\pre-push` refuses a push of `main` without one. A pass in any worktree counts for that commit. A new commit id (an amend, a rebase) needs a new one.
  - The hook runs only where it is switched on, once in each clone: `git config core.hooksPath .githooks`.
  - No stamp is needed for a push where every commit changes only `docs\`, `*.md` or `design-inbox` and the tip says `[skip ci]`. Other branches, tags and deleting a branch are not held.
  - Two full checks at once would fail each other's smoke run, so the second waits, up to 45 minutes.
  - `tests\fast.ps1` gives a quick answer while working. It never replaces the full check and writes no stamp.

## Report (a reviewer's)
- [ ] Each finding says the file and line, what goes wrong and for whom, how it was checked, and how bad it is. Worst first. What was not looked at is named.

## Commit
- [ ] Conventional Commit, signed, with no issue number in the title. The issue says "done when". The commit that finishes an issue closes it in its body; otherwise a comment on the issue says what is left.
