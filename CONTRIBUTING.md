# Contributing

Thank you for wanting to help. The shared library is free software under the GNU General Public License, version 3 or later, and always will be.

- **Licence:** by sending a change you agree it comes in under GPL-3.0-or-later, as the rest of the code does. There is no agreement to sign. Every code file (`.cs`, `.ps1`, `.go`, `.py`) starts with the SPDX line and the copyright line the other files use.
- **Start with an issue.** Say what is wrong or missing in plain words, so we can agree on it before you spend time on code.
- **Every app uses this.** A change here changes Chappa'ai, MALP and Puddle Jumper, so say in the issue which of them needs it.
- **Nothing of one app lives here.** An app's own logo, words and settings stay in its repository.
- **Tests:** a change comes with a test that fails without it. `tests\check.ps1` runs the checks; the build treats warnings as errors. While you work, `tests\fast.ps1 -Test <class>` runs one test class, and `tests\fast.ps1` every test not marked as a window or slow test; neither replaces the full check. A commit that takes tests or test rows away says so in its own message, one line a file, with an issue and what tests it now: `Tests-Removed: sgc-labs/sgc-shared#123 SomeTests.cs -4 now: OtherTests.cs`, or `none:` and why nothing has to. Without it the check stops (`tools\Test-WeakenedTests.ps1`). A `Skip` names an issue in its text, and a warning is switched off only with the reason beside it.
- **Commit messages** start with `fix:`, `feat:`, `docs:`, `test:`, `refactor:`, `chore:`, `ci:` or `build:`, and say why, not only what.
- **Privacy:** never put a real name, address, IP address, key or path of yours in code, tests or issues. `tests\check.ps1` and the build on GitHub fail a change that holds an e-mail address, a `C:\Users\<you>` path or a public IP address (`tools\Test-PersonalData.ps1`); the rest is up to you.
- **Security problems** go through the private route in `SECURITY.md`, not a public issue.

Be kind. People here are volunteers, and many users are in places where the internet is not free.
