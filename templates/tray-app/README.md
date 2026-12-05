# Tray app template

A starting point for a new Chappa'ai-family tray app (Chappa'ai's and MALP's `.exe`). Copy this folder to `src\<Name>.App\`, then:

1. Rename every `AppName` in the files (drop the `.tmpl` ending) to the app's name; the namespace is the project name.
2. Put the app's own icon at `assets\logo-<name>\png\icon-32.png` and point the csproj's `EmbeddedResource` at it. Each app has its own logos and assets; nothing is shared but code.
3. Add the project to `Chappaai.sln` (`dotnet sln add`), give it a test project of its own, `tests\<Name>.App.Tests`, the way `tests\MALP.App.Tests` is (it references its own app, `Sgc.TestSupport` and no other app; `DependencyRuleTests` fails otherwise), and add the app to `tests\check.ps1`'s smoke list.
4. Write the sentences in `docs\` first and check them against `docs/review-checklist.md`: for beginners, a button for every fix, no jargon, true to the code.
5. Add the app's libraries to `THIRD-PARTY-NOTICES.md` at the version used.
6. Replace the `Describe` method in `MainWindow.xaml.cs` with the app's own state-to-sentence logic (put it in the app's own core project, with tests, as `SnowflakeSummary` is in `PuddleJumper.Core`; the shared `Sgc.Core` holds no one app's code, and a test fails if it does, issue sgc-labs/Chappaai#208).

What you get: one copy at a time (a second copy wakes the first), a tray icon with a health mark whose shape and colour follow the state, closing the window hides it to the tray, Close in the tray menu ends the app, log-off is never held up.

Not here on purpose: the app's own settings (they go through the elevated helper, sgc-labs/Chappaai#165) and its About window (each app has its own mark).