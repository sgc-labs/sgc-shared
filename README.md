<!-- SPDX-License-Identifier: GPL-3.0-or-later
     Copyright (C) 2026 SGC Labs contributors -->

# sgc-shared

The shared library of the SGC Labs family of Windows apps. It holds what the apps have in common: one design, one set of
controls, one setup window and one set of tools for testing and releasing them. It is not an app and has no download: each
app takes it as a git submodule.

## The apps

| App | What it is |
|---|---|
| [Puddle Jumper](https://github.com/sgc-labs/PuddleJumper) | Lends a little of your PC's internet to people whose own is censored, as a volunteer in the Tor Project's Snowflake network |
| Chappa'ai | Sets up a Tor relay on your PC and shows how it is doing (in development: no download yet) |
| [MALP](https://github.com/sgc-labs/MALP) | An internet speed monitor for Windows (just started: no download yet) |

Puddle Jumper and Chappa'ai run software made by the Tor Project. They are not made by the Tor Project.

## What it holds

| Part | What it is |
|---|---|
| `src/Sgc.Core` | Settings, the support log, the elevated-helper protocol and runner, folder and file safety, the privacy switch, and measuring a connection's quality and the data it uses |
| `src/Sgc.Shell` | The WPF pieces the apps share: the design tokens, styles and controls, dialogs, the progress window, text size, contrast, motion, window placement and the tray |
| `src/Sgc.Setup` | The setup window: the family's own window for an app's setup program (WiX), from install to removal |
| `src/Sgc.Launcher` | The elevated launcher (Go, `sgc-launcher.exe`): what Windows' administrator prompt starts, which then starts an app's helper |
| `tests/Sgc.TestSupport` | Checks the apps share: their build output, their assets and how their windows look |
| `tools/` | Among others: the release gate, the installer test in the test VMs, the independent audit runner and the personal-data check |

[DESIGN_SYSTEM.md](DESIGN_SYSTEM.md) is the family's design rulebook and [AGENTS.md](AGENTS.md) how work on the family is done.
[docs/installer-lifecycle.md](docs/installer-lifecycle.md) explains the installer test, and
[docs/elevated-helper.md](docs/elevated-helper.md) the elevated helper.

> Status: early development. It changes whenever an app needs it to, and there are no stable versions.

## Build and test

Needs Windows, and the .NET SDK named in `global.json`. The full check looks for that SDK installed for your account, in
`%LOCALAPPDATA%\Microsoft\dotnet`, where Microsoft's `dotnet-install.ps1` puts it.

```powershell
dotnet build Sgc.sln -c Release -warnaserror
```

The full check builds the solution and runs its tests, except those that need administrator rights
(`tests\Run-ElevatedTests.ps1` runs those) and the launcher's Go tests (`src\Sgc.Launcher\build.ps1` runs those). Each
change must pass it before it is pushed:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tests\check.ps1
```

Change a file an app keeps a copy of and the app's build says so: run its `tools\Sync-Shared.ps1 -Update`.

## Taking part

[CONTRIBUTING.md](CONTRIBUTING.md) for changes and problems; [SECURITY.md](SECURITY.md) for a security problem, reported
privately. [How SGC Labs apps are built](docs/how-apps-are-built.md) says who writes the code and how it is checked.

## Licence

Free software under the GNU General Public License, version 3 or later (GPL-3.0-or-later): see [LICENSE](LICENSE). It comes
with no warranty. The setup window carries part of the WiX Toolset and the elevated launcher Go's runtime; see
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
