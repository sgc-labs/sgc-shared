# Review checklist

Written to first, checked by the reviewer second. Each line is something a strict review has flagged more than once.

## Words (anything the person reads)
- [ ] Every sentence is true to the code or the host it describes. Where a sentence states a fact about the proxy host, it is in `docs/proxy-host-facts.md`.
- [ ] For beginners: a button for every fix. Never "start the Windows service", never open a file or run a command. No jargon (broker, bridge, NAT, relay, data folder).
- [ ] Plain Australian English. A problem that clears by itself says so; a problem the person cannot fix is not shown as one they can.
- [ ] Colour is never the only signal: the sentence, a shape and a screen-reader name say the same.

## Code
- [ ] No `async void` without a catch that cannot end the app (and `OperationCanceledException` handled for exit).
- [ ] File, process and network work runs off the UI thread; results come back on it.
- [ ] Every timer, handler and handle is stopped or disposed on exit; nothing runs after `Dispose`.
- [ ] A time limit covers the whole operation, not just the first part (headers and body, process and its pipes).
- [ ] A button cannot be pressed twice; what a press came to is shown at once and stays long enough to read; keyboard focus is kept.
- [ ] No path from an environment variable. No link followed. No elevated work from a folder others can change.
- [ ] A new dependency: licence is in `THIRD-PARTY-NOTICES.md` at the version used.

## Tests
- [ ] Each test fails if the behaviour it names is removed (no `NotNull`-only asserts, no early `return` that makes it vacuous).
- [ ] No test can touch a real service, a real tor, or a folder outside its own scratch folder under the profile (not AppData: a packaged host redirects it).
- [ ] An app change is smoke-run: start the real exe, confirm it stays up, close it.
- [ ] `dotnet test` on the repository's solution passes (`tests\check.ps1` runs it); `tests\Test-Midway.ps1` too when PowerShell files changed, where the repository has it.
- [ ] While working, `tests\check.ps1 -Quick` leaves out the tests marked `[Trait("Tier", "Slow")]`: the text-size and screen matrix, the real publishes (`PublishLayoutTests`) and three other tests that take several seconds each (the word-budget button presses, the confirmation window's questions, the tray's look watcher). The whole check took 3 min 25 s against 5 min 44 s when it was measured. The default run runs every test; `-Quick` given together with `-Push` is turned off (the script says so), so a push never rests on the quick set. Mark a new test `Slow` only when it takes several seconds: the full run and the push still run it, and `-Quick` is only for a look while working.
- [ ] A window test that makes up a screen (`ScrollAccess.UseWorkArea`) or whose answer depends on how big a window can get is marked `[Trait("Screen", "Size")]` (a guard test fails when a file that makes up a screen is not). `tests\check.ps1` runs those classes a second time with the small screen of GitHub's runner emulated (`SGC_EMULATE_SMALL_SCREEN=1`, `tests\Sgc.TestSupport\ScreenLimits.cs`; run 47275847789 failed 20 tests that passed on the big monitors they were written on). The emulation holds a window on the real screen to 1024 x 768 and the work area to 1024 x 728 (the 40 px taskbar is assumed), while a window on a made-up screen may be as big as the test says. It does not change the DPI, the fonts or the text size, so the same figures are not expected: the check is that the assertions hold. A test that truly needs the real screen is `[RealScreenFact]` (skipped while emulating, with the reason in the skip text); one that checks the emulation itself is `[EmulatedScreenFact]`. To run one class by hand: `$env:SGC_EMULATE_SMALL_SCREEN = '1'; dotnet test tests\PuddleJumper.App.Tests --filter "FullyQualifiedName~WindowAccess"; Remove-Item Env:\SGC_EMULATE_SMALL_SCREEN`.
- [ ] Window tests get a thread made ahead (`tests\Sgc.TestSupport\StaSpares.cs`): on the hidden desktop the first text box on a new thread was observed to wait about two seconds (cause not found), and a test that made its own thread would pay that itself.

## Commit
- [ ] Conventional Commit, signed, issue number in the subject; the issue says "done when" and is closed by the commit or has a comment saying what is left.
