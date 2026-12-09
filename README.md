# sgc-shared

The shared library of SGC Labs' Windows apps. It is not an app and has no download: the apps take it as a git submodule.

| Project | What it holds |
|---|---|
| `Sgc.Core` | Settings, the support log, the elevated-helper protocol and runner, folder and file safety, the privacy switch and the meter code |
| `Sgc.Shell` | The WPF pieces the apps share: the design tokens and styles, dialogs, the progress window, text size and contrast, the tray |
| `Sgc.Setup` | The setup window: the family's own window for an app's setup program (WiX), from install to removal |
| `Sgc.Launcher` | The elevated launcher (Go, `sgc-launcher.exe`): what Windows' administrator prompt starts, which then starts an app's helper |
| `Sgc.TestSupport` | Checks each app runs on what it builds |

The apps are Chappa'ai (a Tor relay for Windows), MALP (a network meter) and Puddle Jumper (helps people get past internet
censorship). Each has a repository of its own.

> Status: early development. It changes whenever an app needs it to, and there are no stable versions.

## Build and test

Needs Windows, and the .NET SDK named in `global.json`.

```powershell
dotnet build Sgc.sln -c Release -warnaserror
```
```powershell
dotnet test tests\Sgc.Core.Tests -c Release --no-build -m:1
```
```powershell
dotnet test tests\Sgc.Shell.Tests -c Release --no-build -m:1
```

Change a file an app keeps a copy of and the app's build says so: run its `tools\Sync-Shared.ps1 -Update`.

## Taking part

[CONTRIBUTING.md](CONTRIBUTING.md) for changes and problems, [SECURITY.md](SECURITY.md) for a security problem (private, please).

## Licence

Free software under the GNU General Public License, version 3 or later (GPL-3.0-or-later): see [LICENSE](LICENSE). It comes
with no warranty. It contains no third-party code; see [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
