<!-- SPDX-License-Identifier: GPL-3.0-or-later
     Copyright (C) 2026 SGC Labs contributors -->

# Tray app template

A starting point for a new tray app in the family. Copy this folder to `src\<Name>.App\`, then:

1. Rename every `AppName` in the files (drop the `.tmpl` ending) to the app's name; the namespace is the project name.
2. Put the app's own icon at `assets\logo-<name>\png\icon-32.png` and point the csproj's `EmbeddedResource` at it. Each app has its own logos and assets; nothing is shared but code.
3. Add the project to the app repository's solution (`dotnet sln add`), give it a test project of its own, `tests\<Name>.App.Tests` (it references its own app, `Sgc.TestSupport` and no other app; `DependencyRuleTests` fails otherwise), and add the app to the smoke list in `tests\check.ps1` (change it in `sgc-shared`: the apps take copies).
4. Write the sentences in `docs\` first and check them against `docs/review-checklist.md`: for beginners, a button for every fix, no jargon, true to the code.
5. Add the app's libraries to `THIRD-PARTY-NOTICES.md` at the version used. Copy `LICENSE-EXCEPTION.md` from `sgc-shared`, and install it beside `LICENSE`.
6. Write the app's state-to-sentence logic for `MainWindow` (put it in the app's own core project, with tests, as `SnowflakeSummary` is in `PuddleJumper.Core`; the shared `Sgc.Core` holds no one app's code, and a test fails if it does).
7. Build the tray icon: a `TrayHost` like `PuddleJumper.App`'s, with a health mark whose shape and colour follow the state, and Close in its menu to end the app.

What the template gives you: one copy at a time (a second copy wakes the first), closing the window hides it, and log-off is never held up. It has no tray icon or menu until you build them (step 7).

Not here on purpose: the app's own settings (they go through the elevated helper) and its About window (each app has its own mark).