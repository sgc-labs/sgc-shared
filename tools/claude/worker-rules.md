# Rules for the coding worker

These rules are given to every coding job (#11). They are the project's standing rules, cut down to what a single change needs.

## Never
- Never write a person's name, e-mail address or Windows user folder into any file. A pre-commit check blocks identifiers that contain a first name: pick another word.
- Never restart, stop or reconfigure a Tor bridge, a Windows service or the firewall, and never write code that does so in a test. Tests never listen beyond loopback, never touch a real service or a real tor, and leave real state as they found it.
- Never weaken security: no paths from environment variables, no following links, no elevated work from a folder others can change, no secrets in files.
- Never add a dependency without its licence in `THIRD-PARTY-NOTICES.md` at the version used.

## Files
- `.ps1`, `.md` and `.txt` files are CRLF; Go files and `SHA256SUMS` are LF. Keep each file's existing line endings.
- Product text says Chappa'ai (straight apostrophe); file and folder names say Chappaai. The old name Midway is gone except where text deliberately talks about moving from it.
- Never use the trademark "Stargate" in product text.
- The shared library is the submodule `lib/sgc-shared`: do not change it here; say in the hand-over what it would need.

## Words a person reads
- Plain Australian English for beginners. A button for every fix; never tell them to start a Windows service, open a file or run a command. No jargon (broker, bridge, NAT, relay, data folder, service, port).
- Every sentence is true to the code. A problem that clears by itself says so.
- Colour is never the only signal.

## Code and tests
- Follow `docs/review-checklist.md` (or `lib/sgc-shared/docs/review-checklist.md`): no `async void` without a safe catch; file, process and network work off the UI thread; everything disposed on exit; time limits cover the whole operation; a button cannot be pressed twice.
- Each test must fail if the behaviour it names is removed. Window tests that depend on screen size are marked `[Trait("Screen", "Size")]`.
- You cannot build or run tests in this job. Name in the hand-over the tests that cover the change and the exact commands the reviewer should run (`dotnet test <project> --filter ...`, then the full check, `tests\check.ps1`).
