# Contributing

- Open an issue first, so we can agree on the change before you spend time on it. A change here reaches Chappa'ai, MALP, Puddle Jumper and Window of Opportunity, so say which of them needs it.
- An app's own logo, words and settings stay in its repository.
- Add a test that fails without your change. `tests\check.ps1` runs the checks, and the build treats warnings as errors.
- The check also runs four code checkers. Get them once with PowerShell 7: `pwsh tools\checkers\Get-CodeCheckers.ps1 -Repo .`. They go into `.sgc-labs` in your user folder.
- While you work, `tests\fast.ps1 -Test <class>` runs one test class, and `tests\fast.ps1` every test not marked as a window or slow test. Neither replaces the full check.
- Keep names, addresses, IP addresses, keys and paths out of code, tests and issues. The check stops an e-mail address, a `C:\Users\<you>` path or a public IP address. The rest is up to you.
- Security problems go through [SECURITY.md](SECURITY.md), not a public issue.

Your change comes in under GPL-3.0-or-later, like the rest. There is nothing to sign. Start each new code file (`.cs`, `.ps1`, `.go`, `.py`) with the two licence lines the others have.

## Taking a test away

A commit that removes tests or test rows says so in its message, one line a file, with an issue and what tests it now. The check (`tools\Test-WeakenedTests.ps1`) stops without it:

```
Tests-Removed: sgc-labs/sgc-shared#123 SomeTests.cs -4 now: OtherTests.cs
```

If nothing has to test it now, write `none:` and why. A `Skip` names an issue in its text, and a warning is switched off only with the reason beside it.

## Commit messages

Start with `fix:`, `feat:`, `docs:`, `test:`, `refactor:`, `chore:`, `ci:` or `build:`. Say why, not only what.
