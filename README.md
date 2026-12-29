<!-- SPDX-License-Identifier: GPL-3.0-or-later
     Copyright (C) 2026 SGC Labs contributors -->

# sgc-shared

The library SGC Labs' Windows apps share: one design, one set of controls, one setup window, and the tools that test and
release them. It is not an app and has no download: each app takes it as a git submodule.

## The apps

| App | What it is |
|---|---|
| [Puddle Jumper](https://github.com/sgc-labs/PuddleJumper) | Shares some of your PC's internet with people whose own is censored |
| Chappa'ai | Sets up a Tor relay and shows how it is doing (in development) |
| [MALP](https://github.com/sgc-labs/MALP) | An internet speed monitor for Windows (in development) |
| Window of Opportunity | Shows what is left of your AI quotas and credits, and how much to use each day (in development) |

None of them is made by the Tor Project.

## What it holds

| Part | What it is |
|---|---|
| `src/Sgc.Core` | Settings, logs, safe file handling, the elevated helper and connection checks |
| `src/Sgc.Shell` | The design as WPF styles, controls and dialogs, with motion, contrast, text size and the tray |
| `src/Sgc.Tray` | An icon by the clock that an app can take up |
| `src/Sgc.Setup` | The setup window, on WiX |
| `src/Sgc.Launcher` | The small program Windows' administrator prompt starts (Go) |
| `tests/Sgc.TestSupport` | Tests the apps share |
| `tools` | The release gate, the installer test, the audit runner and the personal-data check |

Some parts, such as the chart of data both ways, are not in a released app yet.

- [DESIGN_SYSTEM.md](DESIGN_SYSTEM.md): the design rules
- [AGENTS.md](AGENTS.md): how work on the family is done
- [The installer test](docs/installer-lifecycle.md) and [the elevated helper](docs/elevated-helper.md)

> Early development: it changes whenever an app needs it to, and has no stable versions.

## Build and test

On Windows, with the .NET SDK named in `global.json`:

```powershell
dotnet build Sgc.sln -c Release -warnaserror
```

Each change must pass the full check. It looks for the SDK in `%LOCALAPPDATA%\Microsoft\dotnet`, and needs Python 3.11 or
later with the `py` launcher, for the tests of the tools in `tools/claude`:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tests\check.ps1
```

It leaves out the tests that need administrator rights (`tests\Run-ElevatedTests.ps1`) and the launcher's own
(`src\Sgc.Launcher\build.ps1`). If you change a file the apps keep a copy of, run `lib\sgc-shared\tools\Sync-AppFiles.ps1 -Repo . -Update` in each app.

## Taking part

- [CONTRIBUTING.md](CONTRIBUTING.md): changes and problems
- [SECURITY.md](SECURITY.md): security problems, in private
- [How SGC Labs apps are built](docs/how-apps-are-built.md): who writes the code and how it is checked

## Licence

Free software under [GPL-3.0-or-later](LICENSE), with no warranty. An [extra permission](LICENSE-EXCEPTION.md) allows shipping it with Microsoft's .NET files.
It carries H.NotifyIcon, part of the WiX Toolset and Go's runtime: see
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
