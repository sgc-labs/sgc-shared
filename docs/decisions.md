# Decisions

The family's design and architecture decisions, newest first. Each says what was decided, by whom, and why. A decision here is changed only by a newer one below the date it replaces.

## 9 Dec 2026

**The setup window runs on .NET Framework 4.8, and an app may share one runtime with its helper** (Product Owner, on two measured trials; issue #60, sgc-labs/PuddleJumper#130). Puddle Jumper's setup program was 151 MB because it carried three copies of .NET: the app's, the elevated helper's and the setup window's. Together the two changes make it 58.6 MB (measured: 59,960 KB).
- The setup window (`Sgc.Setup`, and the part of `Sgc.Shell` it uses) builds for `net48` as well as `net11.0-windows`, and a setup program ships the 4.8 build. Windows 10 2004 and later and Windows 11 have .NET Framework 4.8 built in, and the apps already need Windows 10 2004 or later. WiX's setup window API supports .NET Framework (WiX's own tool ships a .NET Framework 4.7.2 build). It is the same source built twice, so the look, the motion and the words cannot drift. The build makes both; the tests run on .NET 11 and check that the 4.8 build needs nothing Windows lacks (`Net48BuildTests`).
- On 4.8, WPF has no heading levels for screen readers (they came in 4.8.1) and no keyboard-focus tooltip, so the setup window has neither. The Product Owner accepted the loss of headings in the setup window ("i don't really care about screen-reader loss"). The tooltip is used only by the stat tile (a figure too long for its tile shows whole on keyboard focus), which a setup window does not show. Headings are set with `Heading.Level`, which sets the heading level on .NET 11, so the apps keep theirs.
- No third-party polyfill package: `Compat\Net48.cs`, compiled for 4.8 only, gives the few newer calls the shared code uses, each as plain as the .NET 11 one.
- `Release.Publish.props` gains `SgcSharedRuntimeLayout`: an app that opts in publishes its app and helper as ordinary self-contained programs beside one shared copy of .NET in its install folder, instead of two single files. Still self-contained, nothing unpacked elsewhere; the install folder, which only administrators can change, stays the boundary, and an app that opts in checks every file in it before it starts its helper as administrator. Microsoft's debugger and dump files stay in, because Microsoft's documentation does not say they can be left out.
- Considered and not taken: .NET 11 framework-dependent (a person would have to install .NET first), trimming (WPF does not support it), and a native setup window (the family's look is WPF).

**Windows reopen where they were last left** (Product Owner). `DESIGN_SYSTEM.md` §5 said only that windows open at their designed size. Primary and Secondary windows now reopen where the person last left them, on that screen if it is still there, and a resizable one at the size they gave it. Otherwise they open at their designed place and size. Questions and progress keep opening centred on the window that asked: each is about what is happening now, and one that turns up where some other window was once left is easy to miss. This follows Microsoft's window guidance (Learn, Windows UX guidelines, "Window management", Persistence): keep a window's monitor, size, place and maximised state, but not where people would want to start over. If the last place is no longer visible, it falls back to the default place. The research and the plan are in #58, built for 0.9.2.

**The family keeps Segoe UI Variable: no display typeface** (Product Owner, on the side-by-side in `docs/research/display-typeface.md`). Sora, Geist and Space Grotesk were drawn in Puddle Jumper's real main window: the band, the hero and the tile figures, in light, dark and high contrast. Next to Segoe UI Variable Display the difference was too small to notice ("I don't notice much of a difference anyway"). A bundled font would cost 91 to 128 KB in every app and installer, a licence notice, and a fallback to Segoe UI for scripts it lacks, so §3 stays as it is. The custom look comes from the ring, the glyphs and the motion (§1.1), not from type.

**Motion follows Fluent, in short transitions, with one signature moment per app** (Product Owner). `DESIGN_SYSTEM.md` §9 was "one motion only" (the breath, and since 8 Dec the mark in About). It is now a motion system based on Windows' own:
- everyday controls move in 167 or 250 ms with Fluent's easing: the switch knob slides, hover and press, the hero crossfading between states, Learn more opening, the progress bar easing to its value, and a subtle entrance for dialogs;
- each app has one signature moment, the ring locking in on connect or when an install finishes, up to about one second, played once;
- the breath and the mark in About stay. No bouncing, no spinners, no other loops.

Every motion follows Windows' animation setting, Remote Desktop, and whether the window can be seen, as the breath does. Checked against Microsoft Learn, "Timing and easing" and "Motion in Windows" (read 9 Dec 2026). Built in `Sgc.Shell` first, with tests and pictures, then taken by every app.

**The ring is the family's signature motif, with a restrained sci-fi feel** (Product Owner). The apps and their installers look custom-made and expensive: instrument-grade detail, the family's own glyphs, the installer as a showpiece. Nothing cheesy, and nothing from any film or series. Written into `DESIGN_SYSTEM.md` §1.1. The full suite is for 1.0.0 (sgc-labs/Chappaai#268); the installer's part comes in 0.9.0 with the setup window (sgc-labs/PuddleJumper#109, #42). A custom display typeface is proposed separately, with its licence and size cost, for the Product Owner to decide. Until then §3 stands: Segoe UI Variable only.

**The high contrast title bar was checked in the test VMs** (Windows 11 and Windows 10). Above a band, the title bar shows no title and no icon in every theme. This holds when contrast is switched on or off while the window is open, and when a window starts in contrast (comment on #48).

**The installer research notes moved into this repository** (`docs/research/installer/`). Notes about the people behind the project were left out, because the repository is public.

## 8 Dec 2026

**The About mark keeps moving** (Product Owner, on the first full audit's finding 12). `DESIGN_SYSTEM.md` §9 allows an app's About window to show its mark in a slow loop, with the same stop rules as the breath (#49).

**`Subtitle` is Semibold** (developer's call, left to it by the Product Owner, on the audit's finding 10). The tokens already said Semibold and the document said Regular. A step in progress is set in `Subtitle` (16 px) above `Body` (14 px). At Regular weight the two sizes alone barely separate the step from the line under it; Semibold makes the step read first, as `Title` does in a dialog. The tokens are the source of truth, so the document was changed to match them.

**Finding 2 of the first full audit is MAJOR** (Product Owner). The finding: on Windows 10 the title bar repeated the app's name above the band. It was fixed, not disputed. The title bar above a band now hides its title and icon on every Windows and in high contrast (#48, 79549ef). No sign-off record is needed.
