---
description: The one design system of the SGC Labs family (Puddle Jumper, Chappa'ai, MALP, Window of Opportunity): palette, type, spacing, window chrome, icons, tray, installer, tone, accessibility. Every window, dialog, tray menu, installer screen, picture and document follows it.
---

<!-- SPDX-License-Identifier: GPL-3.0-or-later
     Copyright (C) 2026 SGC Labs contributors -->

# SGC Labs design system

One product family: **Puddle Jumper**, **Chappa'ai**, **MALP** and **Window of Opportunity**. They share one look, one set of controls and one voice, and differ only by their mark and their words. This document is the rulebook. It is strict on purpose: a rule here is not a suggestion, and a window that breaks one is not finished.

**Where the truth lives.**

| What | Source of truth | This document |
|---|---|---|
| Colours, type sizes, spacing, radius | `src/Sgc.Shell/Design/Brand*.xaml` (tokens) | copies the values for reading; if they differ, the tokens win and this file is fixed in the same commit |
| Controls and styles | `src/Sgc.Shell/Design/BrandStyles.xaml`, one file for each control (`StatusHero.cs`), `BrandTheme.cs`, `BrandTitleBar.cs`, `BrandMotion.cs` | names them |
| Contrast pairs | `BrandContrast.Pairings`, checked by `BrandTokenTests` | states the rule |
| Each app's mark | `assets/logo-<app>/` in the app's own repository (never here) | states the rules every mark follows |
| How Puddle Jumper applies it, window by window | `docs/design/puddle-jumper-design.md` in the PuddleJumper repository | the reference application |

The shared library holds no app's mark or name. Apps reference the library; they never copy a token, a style or a control into their own code.

## 1. Character

Calm, capable, kind. Well-made infrastructure: not a toy, not a security product, not a dashboard.

| Is | Is not |
|---|---|
| One clear thing to look at per window | Every state shouting |
| A title bar in the colour of what is under it, a quiet page, one lit ring | Neon, gradients everywhere, glass, a glow on anything but the ring |
| Plain words a beginner knows | Jargon (broker, NAT, relay internals, "the service", "the proxy") |
| Honest: the full story one click away | Hiding a consequence to look friendly |
| Quiet motion: short Windows-like transitions, one signature moment | Spinners, pulsing, bouncing, loops |

### 1.1 Signature: the ring

The apps and their installers look custom-made, with a restrained sci-fi feel: a precise instrument, not a spectacle. Nothing cheesy, and nothing that recalls any film or series in shape or sound. The names are a nod to science fiction, the look is our own.

- **The ring is the family's motif.** Every mark but Window of Opportunity's (§1.2) is built on one (§7). It is in the picture in the main window (§2.5), the About window's moving mark (§9.4) and the tray mark, and it is the shape arrival takes: the signature moment is the ring lighting up (§9.3).
- **Instrument-grade detail.** Hairlines sit on whole device pixels at every scale; one stroke weight per size; figures are tabular; shapes are centred optically, not just by their boxes; nothing is approximate.
- **Our own glyphs.** The few glyphs the family uses (the info glyph, the disclosure chevron) are drawn for it, in the ring's stroke weight, instead of taken from a system icon font. The signs in the family's title bar (§5) are drawn to the measure of Windows' own.
- **The installer is the showpiece.** It is the first thing a person sees, and it is one of the family's small windows, with the app's own picture in it (§10). The largest mark stays the About window's moving one (96, `Brand.Size.Mark.About`, §9.4).

The full set is for 1.0.0. The installer's part comes in 0.9.0, with the setup window (sgc-labs/PuddleJumper#109, #42). The glyphs came first, in 0.9.2 (§7, sgc-shared#147). Type stays Segoe UI (§3): a display typeface was tried and not adopted (`docs/decisions.md`, 9 Dec 2026).

### 1.2 Window of Opportunity's exceptions

Window of Opportunity has seven exceptions of its own. No other app takes them up, and nothing in the shared library changes for them:

- a main window with a band, a list on a card and a footer bar, which opens wider than the family's and can be resized, in place of the picture, the statement and the 420 width (§5). It has no signature moment (§9.3);
- its mark: a tall, tapered cell in greys and amber, not a ring (§7);
- a small still bar beside a figure, in two of the theme's greys and outlined in high contrast, that shows what is left. The shared progress bar means work in progress;
- art in the main window's band: stars, and the top of its mark. In a wide window also stars beside or below the list, in the dark theme only, and with enough room at both sides one ring and one small ship;
- the colours of that art: three star tints, the ring's blue, the greys of the ship, and the greys and amber of its mark. They are used in its art and nowhere else;
- larger text and controls when the window has room for the whole list at that size;
- tick boxes in Settings where the person picks which of a service's limits the list shows. They are in the service's details: one line for each group, with its limits beside or under it, or only the limits where there are no groups. They are the shared tick box, and take effect at once. The service itself, and any other on/off setting, is a switch.

The art in the band and around the list never moves, never stands behind words or buttons, is not drawn in high contrast, is not announced by a screen reader, and gives way before any figure or word does.

## 2. Colour

All colour comes from tokens (`Brand.<Name>`), referenced as `DynamicResource`. **No colour literal appears in any app's XAML or C#**, except the mark's own pixel maps in `assets/logo-<app>/` and the code that draws the mark from the files there, held to them by a test, and Window of Opportunity's art (§1.2). Three sets with identical keys: light, dark, high contrast. `BrandTheme.Follow` swaps them live.

### 2.1 Core tokens

| Token | Light | Dark | High contrast | Use |
|---|---|---|---|---|
| `Window` | #F3F5F8 | #14171B | Window | the page |
| `Card` | #FFFFFF | #1D2127 | Window | raised cards, tiles, footer |
| `Well` | #E9EDF2 | #0F1215 | Window | sunken areas, disabled boxes |
| `Header` | #E1E9F3 | #1E2227 | Window | About's band, as light as the picture's sky in light |
| `TitleBar` | #F3F5F8 | #1E2227 | Window | the title bar over a page |
| `TitleBarSky` | #E1E9F3 | #1E2227 | Window | the title bar over the picture and over About's band |
| `TitleBarText` | #14181D | #F2F4F6 | WindowText | the window's name and the buttons' icons in it |
| `TitleBarMuted` | #5B6675 | #A3A9AF | WindowText | the name while another window is in use |
| `TitleBarInactive` | #5B6675 | #8B9299 | WindowText | the icons then |
| `TitleBarButtonHover` | #1414181D | #2B3037 | Highlight | a title bar button with the pointer on it (see-through in light: one colour for both surfaces) |
| `TitleBarButtonPressed` | #2414181D | #383E47 | Highlight | the same, pressed, and while its menu is open |
| `OnTitleBarButton` | #14181D | #F2F4F6 | HighlightText | the icon on both of them |
| `OnTitleBarClose` | #FFFFFF | #F2F4F6 | HighlightText | Close's icon on its red |
| `FocusOnTitleBar` | #1B66C9 | #79B6FF | Highlight | the keyboard ring in the title bar |
| `TitleBarTile` | #1E2227 | clear | clear | behind the mark in the title bar, whose light parts do not show on a light one |
| `TitleBarLine` | #D9DFE6 | clear | clear | the line under the title bar while the page under it is scrolled |
| `HeaderCloseHover` | #C42B1C | #C42B1C | Highlight | Close in the title bar with the pointer on it: Windows' own red |
| `HeaderClosePressed` | #B42A1D | #B42A1D | Highlight | Close in the title bar, pressed |
| `Text` | #14181D | #F2F4F6 | WindowText | what a person reads |
| `TextSecondary` | #3D4753 | #B8C0CA | WindowText | notes, units |
| `TextDisabled` | #7C8591 | #79818B | GrayText | off things only |
| `Accent` | #1B66C9 | #4C9AF2 | Highlight | the one primary button, switches |
| `AccentText` | #165CB8 | #6AADF5 | HotTrack | quiet and link buttons, Learn more |
| `DangerText` | #B42828 | #FF8D8D | WindowText | removal buttons |
| `Focus` | #1B66C9 | #79B6FF | Highlight | 2 px keyboard ring |
| `Border` | #D9DFE6 | #2D333B | WindowText | card edges, dividers (decoration only) |
| `BorderDisabled` | #D9DFE6 | #2D333B | GrayText | the edge of a button or box that is off |
| `Ring` | clear | clear | WindowText | the edge of Learn more and of a link, so each has one in high contrast |
| `QuietEdge` | #165CB8 | #6AADF5 | WindowText | the 1 px outline of a quiet button, in its label's colour, so it reads as a button and not as plain text |
| `RingDisabled` | clear | clear | GrayText | the edge of a quiet button, a link or Learn more that is off |
| `BorderControl` | #7A8594 | #7C8591 | WindowText | edges of controls a person uses, and the ring of a menu's highlighted row |
| `Pressed` | #D9DFE6 | #2D333B | Window | a secondary or quiet button, a link or Learn more while it is pressed (high contrast shows the press by its ring) |
| `ChartUse` | #1F5FBF | #3D8BFF | Highlight | the history charts' bars |
| `ChartLimit` | #9A7000 | #F2C230 | WindowText | an allowance line in a chart, which none draws today (dashed in high contrast); blue and yellow stay apart for red-green colour blindness |
| `ChartSecond` | #C2500F | #E76624 | WindowText | the upload line of MALP's live graph, beside `ChartUse` for download (dashed in high contrast) |

### 2.2 State colours

Exactly four states, in every app, everywhere a state is shown (window, tray, notification, installer result):

| State | Token light / dark | Shape | Meaning |
|---|---|---|---|
| Good | `Good` #1C7C45 / #3DBB78 | filled circle | working |
| Paused | `Paused` #5B6675 / #9AA5B4 | ring | off on purpose, or not started |
| Warning | `Warning` #9A5B00 / #E8A93A | triangle | working, with something to look at |
| Problem | `Problem` #C23030 / #FF7B7B | diamond | not working |

A state is never colour alone: it always has its shape and a word. In high contrast all four are `WindowText` and differ by shape and word.

On the band (`Header`) a state mark uses `GoodOnHeader`, `PausedOnHeader`, `WarningOnHeader` and `ProblemOnHeader`: the state's own colour, `WindowText` in high contrast. `StateMark` takes them when `OnHeader` is set.

### 2.3 The brand pair

`Blue` #338CED and `Orange` #E76624 are the family's colours (taken from the marks). They are seen in two places only: the **ring** with its light and the craft's path along it (blue alone, never blue-to-orange), in the picture and in About's moving mark, and the **craft's engine** in the picture (orange). The picture and the mark have them in colours of their own (§2.5); nothing draws with these two tokens. Nowhere else: not on buttons, text, icons, lines, progress bars or backgrounds. The progress bar's fill is `Accent`, plain. `ChartSecond` has the same value as `Orange` in dark, and is a token of its own for the graph's line only.

### 2.4 Contrast

Text 4.5:1, any shape or edge a person must see 3:1 (WCAG 2.2 AA), in light and dark, against every surface it sits on. Every pair is listed in `BrandContrast.Pairings` and tested. A new pair is added there before it is used.

In high contrast the colours are Windows' own, so the same pairs are tested on the four Windows contrast themes (the colours in `C:\Windows\Resources\Ease of Access Themes`). `ContrastTableTests` prints every pair's ratio in light, dark and each theme to the test output and writes it to `contrast-table.md` in the test output folder; a pair below its least ratio fails it, and so does a colour of words that no text pair covers.

### 2.5 The picture

The picture (`RingPicture`) shows the state in shapes: the ring lit and the craft coming through while the app's work is under way; the ring lit and the craft parked while it is ready and nobody has come yet; the ring dark and the craft parked in every other state. It is decoration to a screen reader: the statement says the same in words. The state's shape stands small (14) beside the headline.

The craft and its colours belong to its app, which hands them in (`RingPicture.Craft`); the ring, the sky, the ground, the stars and the way they move are the family's. Its colours are tokens of their own, used nowhere else:

| Token (`Brand.Picture…`) | Light | Dark | High contrast | Part |
|---|---|---|---|---|
| `Sky` | #E1E9F3 | #0A0D12 | Window | the sky; the near ground is the page itself |
| `FarGround` | #EBF0F7 | #10151C | Window | the far ground |
| `Star` | #8FA2B9 | #C9D6E6 | clear | the stars |
| `RingLit` | #2F84E3 | #C4E1FF, #4C9AF2, #1D5FB8 | WindowText | the ring, lit |
| `RingDark` | #7A8594 | #7C8591 | WindowText | the ring, dark |
| `InsideLit` | #C3DAF6 | #17365C | clear | inside the lit ring |
| `InsideDark` | #EDF1F7 | #0D1014 | clear | inside the dark ring |
| `EdgeLit` | clear | #D6EAFF at 50% | clear | the lit ring's inner edge |
| `EdgeDark` | clear | #566273 at 70% | clear | the dark ring's inner edge |
| `Glow`, `Bloom` | clear | #338CED, at most 30% and 6% | clear | the light round the lit ring |
| `Runner` | #338CED | #FFFFFF | WindowText | the light that runs round the ring as it lights |
| `Path` | #338CED, fading in | #338CED, fading in | WindowText | the craft's path |

In high contrast the lit ring is drawn heavy and the dark one thin, so the two differ by shape.

## 3. Type

Segoe UI Variable (Text and Display) on Windows 11, Segoe UI on Windows 10. No other typeface, no web font, no bundled font. Sizes at 100%; every style hands size and line height to `TextScale`, so all text follows Windows' Text size setting.

| Style (`Brand.Style.Text.*`) | Size / line | Weight | Use |
|---|---|---|---|
| `Hero` | 28 / 34, Display | Semibold | the one statement of a window |
| `Numeric` | 32 / 36, Display | Semibold, tabular figures | a figure in a tile |
| `Title` | 20 / 26 | Semibold | a dialog's question, a window's title |
| `Subtitle` | 16 / 22 | Semibold | a step in progress |
| `Body` | 14 / 20 | Regular | what a person reads first |
| `Secondary` | 13 / 18 | Regular | notes, units, what Learn more opens |
| `Caption` | 12 / 16 | Regular | timestamps, legal lines |
| `Section` | 13 / 18 | Semibold | a group's small heading |

Rules: sentence case everywhere; no all capitals; no italics; no underline except a real link; at most one `Hero` per window; at most four sizes on one page, besides the figure and the words in a tile; numbers that change use tabular figures.

## 4. Space, size, radius, elevation

- **Grid:** 4 px. Spacing tokens `Brand.Space.1`–`7` = 4, 8, 12, 16, 24, 32, 48. No other spacing value. A control's own inner geometry (where a switch's knob sits, a ring's inset, a 2 px optical nudge) is not spacing; each case is named, with its reason, in `GridAndScaleTests`, which fails on any other value off the grid.
- **Gutter:** 28 px each side of a window (`Brand.Gutter`), and the scroll bar lies in the right one (`ScrollAccess.BarOver`), so nothing moves sideways as a page starts to scroll; 20 px inside a card's rows; 16 px around the footer's buttons.
- **Control height:** 36 px minimum (`Brand.Size.Control`), the links in a main window's bottom bar included; "Learn more", "Options" and a link button, links in secondary type inside the text, and a tick box's row, at least 32 px; touch targets 44 px for glyph buttons.
- **Alignment:** within a card, labels share one left edge, number boxes share one left edge, units share one left edge, glyphs share one right edge. A nested option's words start where its parent switch's words start (past the switch and its gap, at every text size), and its own box sits on the parent's column. A note under a switch starts where that switch's words start (`UnderSwitch`).
- **Radius:** 6 small (tooltip, a tick box, a row in a menu, the outline of a link, the line inside a removal button, the keyboard ring inside a title bar button or a row, and the thin progress and scroll bars, whose ends it rounds fully), 8 control, 12 card/tile/menu, pill for switches. Nothing else.
- **Elevation:** 0 page; 1 card (1 px `Border` + soft shadow, opacity 0.10 light / 0.35 dark / 0 high contrast); 2 menu/tooltip. Windows draw their own shadow.

## 5. Window chrome

Every top-level window of every app is one of six kinds. Nothing else.

| Kind | Examples | Chrome |
|---|---|---|
| **Main** | the app's main window | the family's title bar with the corner button, the notice strip while there is a notice, the picture (or the app's live graph), one statement with one line, the action, and a bar at the bottom: today's figure at the left, Settings and About at the right. No band, no cards, no footer bar |
| **Primary** | About | the family's title bar with the corner button, the **band** with the app's moving mark, then the page and a footer bar |
| **Secondary** | Settings, Connections, a long form | the family's title bar with the corner button, `Title` heading on the page, cards, footer bar |
| **Question / progress** | confirm dialogs, the elevated helper's progress | the family's title bar with Close only, the question or step, one line, Learn more, footer bar |
| **Setup** | the installer's own window | the family's title bar with Minimise and Close, the still picture, one headline, one line, one row of links, footer bar |
| **Desk widget** | MALP's live meter | no title bar, band or footer: one card with its own edge |

- **Links side by side** on a band, in a row of links or in the bottom bar have at least 8 px (`Brand.Space.2`) between their outlines, so in high contrast, where each is boxed, two never touch. A link button's outline stands 4 px outside its words, so the words of two are 16 px apart. Links that wrap keep 8 px down as well. `HeaderButtonPictureTests` and `LinkButtonTests` pin it and draw them.
- **A picture of a window** shows what the window draws itself, its title bar included, and no edge added to it: in high contrast it has its own 2 px edge on all four sides (`Brand.WindowEdge`).
- **The family's title bar:** `WindowBar.Give(window, mark)`, one call for each window, the same on Windows 10 and 11: 32 high, in the colour of what is under it (`BarOver`: a page, the picture, or About's band), the app's mark (16, on a dark tile in light mode) and the window's name in `Caption`, then Move window (§6), Minimise and Close, each 46 × 32. The family draws the buttons, in Windows' signs, sizes and red Close, because Windows cannot show Minimise and Close without a grey Maximise. Maximise is there only where the window can be resized. No line under it, but while the page that touches it is scrolled a 1 px `TitleBarLine` in light; in high contrast a 1 px line in window text, or the bar and the page would run together. The bar grows with the text; its mark and buttons stop at one and a half times. While another window is in use the name and icons are quieter and the mark is at 60%. Moving the window, a right click, Alt+Space, Alt+F4 and Windows with the arrows stay Windows' own work. The buttons for Minimise, Maximise and Close are not Tab stops and have those names for a screen reader; Move window is the window's last Tab stop. A question, a progress window and setup have no Move window. A window with no button in the taskbar (Settings, About, Connections) is minimised with its owner, and comes back with it. A window without the call keeps Windows' own bar (below), which is the way back should a PC show a fault. Puddle Jumper's windows and every setup have it from 0.9.3 (sgc-shared#290).
- **Windows' own title bar:** `BrandTitleBar.Apply` colours it as what is under it (Windows 11): `Header` in dark; in light the page's colour, or the band's over a band. Windows draws its buttons. Above a band it draws no title and no icon, on every Windows and in high contrast, so the band says the name once. On Windows 10 it is Windows' own, light or dark with the theme (see gaps, §13).
- **Desk widget:** small, moved by dragging it, and not in the taskbar. Its menu opens on a right-click, the menu key and Shift+F10, so everything in it can be reached from the keyboard. It reopens where it was left (`Placement`). MALP's live graph is drawn in MALP, from the shared tokens: no other app draws one.
- **Footer bar:** every window that has buttons keeps them in a footer bar that is always in view; content scrolls above it. Buttons right-aligned, the safe or primary one rightmost, in a wrapping row (`ButtonRow`), 8 px apart across and down, so wrapped buttons never touch.
- **A main window has no footer bar.** Its action is one button straight under the statement. A second button stands to the left of it, as wide as its words, and under it where the two no longer fit side by side, as with large text (`ButtonPair`). Start is blue, Stop is outlined. Nothing scrolls, so both are always in view. An app with nothing to start or stop has no button there.
- **Widths:** Main, About, Connections, questions and setup are 420 wide as seen, so they meet edge to edge as one column. Settings is 512. From 150% text the 420 ones are 630. MALP's meter follows them, and is wider only at the largest text sizes, where its graph's label would be cut short.
- **Notices:** one strip under the title bar (`NoticeStrip`), one notice at a time, one sentence and at most two links (`NoticeLine`). It takes its room from the picture: the statement and the button never move. What stops or hinders the app's work is a state, said by the statement, never a notice.
- **Learn more in a main window** opens its text where the picture was: the picture goes while it is open, the button and the bar stay where they are, and a text longer than that room scrolls, the statement with it. It then ends 16 above the button, with a line there while more follows (`ScrollAccess.Foot`).
- **About's banner** goes on in its colour behind the scroll bar, to the window's edge (`ScrolledBand`); beside the banner the bar has its thumb and no track.
- **When room is short the picture gives way first,** down to 52 (46 in setup), then the page scrolls (setup), with the buttons outside the part that scrolls and the scroll bar in view.
- **One primary button per window**, and it is the safe or expected choice. Removal is never primary.
- **A window's action button follows what it does:** an action that removes or deletes something ("Remove Puddle Jumper…", "Delete logs…") is the quiet-danger button, never the filled blue one, and the safe way out stays the main button where there is one; every other action is the blue button. An app dresses its footer action with `ActionButton.Dress(button, removes)`, which gives the style a removal can never be mistaken for the main button with.
- **A button the state asks for leads:** while a window shows a button that is what its state asks for more than the footer action (a window that belongs to an older copy), that button is the blue one (`ActionButton.Lead`) and the footer action gives way to the secondary button (`ActionButton.Dress(button, removes, givesWay: true)`), so the window still has one main button. When that button goes, the footer action is the blue one again. On a main window the big button always turns the app's work on or off; a waiting update is a link in the notice strip and never takes its place. Where the state needs something put right in Windows, the button for that stands beside it and is the blue one.
- **A question puts the action in the main place when the action is the expected choice** (an update, a put-back, a save): the action is the blue button, rightmost, with Enter and the keyboard, and the way out ("Not now", "Do not save") is the edged button before it, which Esc presses (`ConfirmCopy.GoesAheadIsMain`). When going ahead is risky, or removes something, the way out stays the main button and has the keyboard, as in a Windows message box, and a removal is never the main button.
- **Size and place:** windows open at their designed size at 100% and are pulled fully on-screen (`ScreenFollower`), up to the edge a person sees, not the invisible border Windows adds for resizing. As text size grows they grow with it, up to 92% of the screen they are on, never past it. The 92% limit holds only while a window grows: at 100% a window is its designed size, however small the screen, so a designed size fits within 92% of the smallest screen the family checks windows on, a 1366 x 768 screen at 100% with its 720-unit work area: at most 1256 units wide and 662 tall. Resizable windows have a sensible minimum, which grows with text size too; content reflows, never clips.
- **Where windows reopen:** Primary and Secondary windows reopen where the person last left them, on that screen if it is still there, and a resizable one at the size they gave it; otherwise at their designed place and size. One left maximised reopens maximised, and goes back to the place and size it had before; one snapped to a part of the screen reopens there as an ordinary window. Wherever a window opens, all of it is on one screen, at that screen's scale. Questions and progress always open centred on the window that asked (on the screen when the app is in the tray). A window says so with `Placement.Remembers` (`Sgc.Shell`), and the app starts it with `Placement.Use`. The places are in one small file of the person's own (`%LOCALAPPDATA%\SGC Labs\<app>\windows.json`), which setup deletes for the person who removes the app (not when setup itself was started as administrator or by the system: nobody's own files are touched then); an app that setup asks to close saves no places as it closes, so the file is not made again behind a removal; the app's privacy page says so.
- **Windows meet edge to edge:** a Primary or Secondary window, or the desk widget, that the person drops within 10 px of another window of the family, or of an edge of the screen's usable area, moves itself flush against it, so the apps read as parts of one product. Side by side, their tops line up when they are already close; stacked, their left sides do. Only the dropped window moves, once: nothing is resized, no window follows another, and nothing is shown or announced. Alt held while letting go (or with the Enter that ends a move by keyboard) turns it off for that drop, and a window that Windows Snap or FancyZones placed is left alone. The edge that counts is the one a person sees. A window says so with `WindowSnap.Snaps` (`Sgc.Shell`); `WindowSnapWindowTests` draws a snapped pair.
- **Sent to a corner:** a window can be sent to one of the four corners of the usable area of its screen, or to the middle of it, at its own size (`WindowCorner`, `Sgc.Shell`). When a window of the family can be seen in that corner the new one goes flush after it along the same side of the screen, beside it when there is no room that way, and on top only when there is none there either; no other window moves. The person does it with the Move window button (§6): flush with the screen's edges and the taskbar, no gap. Where the taskbar hides itself, a window sent to a corner, pulled back inside, snapped or reopened there leaves two pixels free at that edge (`HiddenTaskbar`, `Sgc.Shell`), and so does one kept in front when it grows or is let go of flush with the right or the bottom: it would otherwise stop the taskbar from coming out. A window as large as the usable area has no such room to leave. The button is for the windows a person keeps open (main window, Settings, About), not for a question, a progress window or setup. Puddle Jumper has the button from 0.9.3 (sgc-shared#164).

## 6. Controls

Only the family's controls, from `Sgc.Shell`: window, title bar (`WindowBar`, §5), banner (the band of About), picture (`RingPicture`, §2.5), state line (`StateLine`: the state's shape, 14, the headline in `Hero` and one line with "Learn more" beside it, which opens its text in place, under the line, and then reads "Show less"; no shape while the app is still checking), bottom bar (`BottomBar`: a figure that is a link to what it counts at the left, Settings and About at the right, on one base line; Settings wears Windows' shield where opening it always asks), notice strip (`NoticeStrip`: a notice line on the card colour, with a 2 px edge in `Accent` along its foot while something downloads), pair of equal buttons (`ButtonPair`: one has the whole width; two have half each, or the main one has all that the other leaves), chart by day (`DayChart`: the last 30 days as bars, each row with its scale ("0–150"), one day at a time said in words under them; one Tab stop, the arrows a day, Page Up and Page Down a week), tray state line and card (`TrayState`, `TrayCard`, §8), stat tile (a row of them shares row heights, so the figures stand level), card, notice, notice line (`NoticeLine`: one centred sentence and at most two links after it, below it where they do not fit; the words and what a press does come from an `INotice`, such as `UpdateNotice` for an app's update), state mark, primary/secondary/quiet/quiet-danger/header buttons (a quiet button has a 1 px outline in its label's colour, `Brand.QuietEdge`; a header link is at full text strength and is underlined while the pointer is on it, the keyboard is on it or it is pressed, `LinkCue`), the edged header button (something to press on the band, such as a newer version under the version in About) and the band's primary button (`Brand.Style.Button.Header.Primary`: the blue one with an edge, since blue alone is too close to the band in light, and the band's own focus ring), switch (a setting in a window, which takes effect at once, or with Save in a window that has it, as where Windows asks before settings are changed; never a bare check box there), tick box (for setup's Options only, §10: what is ticked takes effect when the person presses Install), link button (below), Move window (`MoveWindowButton`: the title bar button that sends its window to a corner or the middle of its screen (§5), 46 x 32 as Windows' own beside it, square and edge to edge, lit with `TitleBarButtonHover` and `TitleBarButtonPressed`, its keyboard ring 2 px inside its edge, in the icon's colour while the button is lit; it opens a menu of the five places, right edge on right edge, each row with a small screen that shows the place; Enter, Space or Down opens it on the first row, and a screen reader is told the place once the window is there), choice of several (`ChoiceButton`, below), number box, progress bar, disclosure ("Learn more"), info glyph, scroll area (`Brand.Style.ScrollViewer`: a thin thumb on `BorderControl` over a thin track in `Well` with a `Border` edge, so how much there is and where the person is stays visible at large text; no arrow buttons), footer bar and its button row, divider, menu, tooltip. An app that needs a control the family lacks adds it to `Sgc.Shell` with tests and gallery pictures first; it never styles one inside an app.

A control that cannot be used is drawn in the disabled colours and never keeps the accent: a switch or tick box that is on and greyed out is filled with `TextDisabled`.

**A choice of several.** One of three or more, or of two that are not on and off, is a `ChoiceButton`: a secondary button that says what is chosen, with a chevron, and opens the family's menu under it (above it where the screen ends), right edge on right edge, as wide as its words need and never narrower than the button, with a tick on the one in use. It stands at the right end of its row. On or off is a switch. The words beside the button say what the choice is about and are its `Label`; all are the same width, so a column of them lines up, and words too long for it are whole in its tooltip. Commands in the same shape ("Move to a corner") keep one word on the button and tick nothing. There is no other drop-down list.

**Links.** A link button (`Brand.Style.Button.Link`) is underlined at rest, as a link inside text is. In high contrast it has a 1 px outline, dimmed when it is off. It is filled while the pointer is on it and more strongly while it is pressed; in high contrast the outline says both, 2 px and 3 px. It is as high as its words need. It stands in five places: the notice strip, a main window's bottom bar, the state line (Learn more, with the one link beside it), About, and setup's row of links. In About, every way out of a part that opens is a link. Every other action is a button (`WindowRules.LinksElsewhere`).

**Buttons that ask Windows for permission.** A button whose action always ends in Windows' permission prompt wears the UAC shield before its label (Microsoft Learn, "User Account Control", Windows app design guidelines, read 20 Dec 2026: the shield marks a command that needs immediate elevation, and the prompt comes after any confirmation, so the "yes" of a confirmation window wears it). It is one shared piece, `UacShield`, which draws the system's own stock shield and leaves it off where Windows gives none. `ConfirmCopy.AsksForPermission` puts it on the confirmation window's "yes"; `ActionButton.Dress(button, removes, asksForPermission)` or `ActionButton.Shield` puts it on a button in a window or footer, and takes it off again when the action changes. The label stays the button's content and its spoken name, and the shield is 16 by 16, read from Windows at the screen's own pixel size (24 pixels at 150%, read again when the window moves to a screen at another scale, never a small picture stretched), and does not grow with text size. On the primary button in every set, and on every button in high contrast, the shield wears a keyline: its own outline, in the button's label colour, one device pixel wide at 100% and wider with the screen's scale (two at 150%). The shield itself is never recoloured, and the keyline keeps its shape visible on the accent fill and in the theme's own colours (the label colour stands out from the fill by the text contrast `BrandContrast` checks). Only an action that always asks gets it: an action that asks only sometimes, or never, does not, and the way out of a question never does.

**Large text: figures, lists and pictures.** A stat tile's figure is always one line, level with its neighbours' whatever length the name has (a row of tiles shares the name row and the figure row; a figure too wide for its tile is drawn smaller, never wrapped or cut). In a list of names and values (`EdgeRowList`), when one row does not fit on a line every row puts its value under its name 4 below, and every row that another follows keeps 8 clear below its value (`ListStep`, twice the 4 between a name and its value, besides the row's own margin), so a month and its figures read as one group at 225%. A large mark above the words, the About banner's, grows with the text to one and a half times its size and no further (`TextScale.ZoomLimit`), so at 225% the words below it stay on the window. Tests at 225% cover all three.

Every control: an accessible name, help text where its label is not enough, a visible 2 px focus ring, keyboard reachable in reading order, works at 225% text and in high contrast.

## 7. Icons and marks

- **Glyphs:** drawn for the family (§1.1) in one 1.6 px stroke with round ends, growing with text size: the info glyph (an "i" in a ring, and the same "i" cut out of a solid disc while its note is open, never a cross, which reads as "clear the box"), a menu's tick, a tick box's tick and the disclosure chevron. No icon font. One exception to the stroke: the signs in the family's title bar (Move window's screen with a block in it, Minimise, Maximise, Close) and the screens in Move window's menu have a 1 px line, as Windows' own have (whole pixels at every scale: 1 at 100% and 150%, 2 at 200%), and stop growing at 150% text. No icon packs, no emoji, no stock clip art.
- **State shapes** are vectors (circle, ring, triangle, diamond), never font glyphs.
- **Each app's mark** lives in its own repository (`assets/logo-<app>/`) and follows one construction: a ring with the app's own object, the family blue `#338CED` for the ring, one accent of `#E76624` at most, light details `#F2F4F6`; a dark tile `#1E2227` for the app icon; hand-drawn pixel maps at 16, 20 and 24 px (no scaled-down vector at tray sizes); light-taskbar variants; a mono version. No two marks may read alike at 16 px.
- **App icon (.ico):** 16, 20, 24, 32, 40, 48, 64, 128, 256 px, from the pixel maps and vectors in the mark's folder.
- Use no other product's imagery, wording or names in any picture or text, and never the Tor or Snowflake logos.

## 8. Tray

- **Icon:** the app's tray mark (pixel map for the size and taskbar colour), with the health badge in the bottom-right corner, drawn by the shared `TrayIconPainter`. The badge shows the state's shape. Rebuilt when the taskbar's light or dark setting changes.
- **Tooltip:** `"<App name> - <state headline>"`, no full stop, no ellipsis.
- **Menu:** `Brand.Style.ContextMenu`. Order: the state, as a line of text (`TrayState`); separator; Open <App> (bold); the one action the state offers (Start or Stop); the app's window of numbers (Connections); Settings; About <App>; separator; Close <App>, or, while something carries on without the app, Close <App> (<what> stays on) ("Close Puddle Jumper (sharing stays on)"). The verb is the one that is true of what happens ("Stop" only where it stays off until it is turned on again, as sharing does). One verb turns the same thing on in every state, and one turns it off (Puddle Jumper: "Start sharing" and "Stop sharing"). An action whose meaning the window must say first is not in the menu until it has been done once from the window. Sentence case, no icons in items except Windows' shield on one that ends in Windows' question, no submenus, nothing that cannot be done from the window too. The row pointed at or reached by the arrows is `Well` with a 2 px `BorderControl` ring, drawn over the row so its words stay still. A menu longer than the screen scrolls.
- **Keys** (`TrayKeys`): Enter and Space on the icon do what a click does, once for each press. Shift+F10, and the menu key where Windows passes it on, open the menu with the keyboard on its first entry. After a right click the menu has the keyboard too, with no entry marked: the arrows and Esc work.
- **Card on pointing** (`TrayCard`): 280 wide, the name, the state and today's figures, with the hour they go up to where they are older ("Today, up to 14:00"). It never takes the keyboard and holds nothing to press; whatever it shows is also in the main window. It opens 8 clear of the taskbar, or of the box of hidden icons, so it covers no icon. The icon is added under the app's name, and Windows 11 calls it by that alone while the card is there; the menu's first line says the state.
- **Notifications:** only for a change a person must act on or would otherwise miss (the app staying in the tray when its window closes); one sentence; never for routine success.

## 9. Motion

Motion is Windows' own: short, quiet and for a reason. It shows that something changed, where it went, or that a step is done; it never decorates. Timing and easing follow Fluent (Microsoft Learn, "Timing and easing" and "Motion in Windows", read 9 Dec 2026). Every value comes from `BrandMotion`; no window sets a duration or a curve of its own.

### 9.1 Timing and easing

| Token (`BrandMotion`) | Value | Fluent source | For |
|---|---|---|---|
| `Fast` | 167 ms | `ControlFastAnimationDuration` | a control's own change: hover, press, the switch knob, anything leaving |
| `Normal` | 250 ms | `ControlNormalAnimationDuration` | something arriving or moving: a state's new picture, Learn more opening, the progress bar, a dialog's entrance |
| `Signature` | 1000 ms at most | (the family's own) | the app's one signature moment (§9.3) |
| `AlertFlash` | 600 ms | (the family's own) | one way of the desk widget's alert flash (§9.4) |
| `WidgetAppear` | 380 ms | (the family's own) | the desk widget's fade the first time it is shown |
| `EaseEnter` | cubic-bezier(0, 0, 0, 1) | "Fast Out, Slow In" | arriving, and coming back to rest |
| `EaseExit` | cubic-bezier(1, 0, 1, 1) | "Slow Out, Fast In" | leaving, always with a fade |
| `EaseMove` | cubic-bezier(0.55, 0.55, 0, 1) | "point to point" | moving between two places or two values |

Everyday motion lasts 150 to 300 ms; only the signature moment and the desk widget's two take longer. Nothing overshoots: no bounce, no spring, no elastic curve (Windows' "strong entrance" is not used).

### 9.2 What moves

| What | How |
|---|---|
| Buttons | The hover and press fills fade in over `Fast` with `EaseEnter`, and back out the same way. In high contrast a button shows hover and press by its ring, at once. |
| Switch | The knob slides to its side over `Fast` with `EaseMove`, and the track's colour fades with it. |
| Tick box | The fill comes and goes as the switch's track does, over `Fast`; the tick shows at once. |
| Picture and state | The old state fades out over `Fast` with `EaseExit` while the new one fades in over `Normal` with `EaseEnter`. The shape, the words and what a screen reader is told change at once; only the drawing eases. |
| Notice strip | It slides open or shut over `Normal` with `EaseMove`; the picture gives way, the statement and the buttons stay where they are. |
| Learn more | Its room opens at once, so it is scrolled into view and read at once; its text unfolds from the top under a soft edge and fades in over `Normal` with `EaseEnter`, and folds away over `Fast` with `EaseExit` before the room closes. Its chevron turns with it. |
| Progress bar | The fill eases to each new value over `Normal` with `EaseMove`. It never runs on its own: no indeterminate loop. |
| Dialogs (question and progress windows) | Their page fades in and rises 8 px over `Normal` with `EaseEnter` as they open. Windows draws the window itself; no window but the desk widget slides or fades as a whole, and nothing moves when a window closes. Primary and Secondary windows open still. |
| Focus | Windows' own: the ring appears at once. |
| Desk widget | It fades in over `WidgetAppear` the first time it is shown, and over `Normal` after that; it fades out over `Fast`. |

### 9.3 The signature moment

Each app has one signature moment, in its main window: a light runs round the ring, the ring lights and the picture comes to life when the app's work begins (Puddle Jumper: when sharing connects). It lasts `Signature` (one second) in all, plays once when the change happens (not when a window opens on a state that was already reached), and ends in the still drawing of the state. It never repeats or loops, and it never delays what the window says or lets a person do. `RingPicture` plays it when its state becomes `On` while the window is in view; a window that opens on that state shows the still picture.

### 9.4 What repeats

Only one thing ever repeats: **the mark in About**. An app's About window may show its mark moving, in a slow loop of its own at 20 fps. Nowhere else: never in the main window, the title bar, the tray, setup or a dialog.

**The desk widget's alert** is not a loop: its edge flashes twice, there and back (`AlertFlash` each way, 2.4 s in all), then is still, and at most once a minute. With Windows' animations off the edge stays lit for the same 2.4 s and nothing flashes.

No spinners, no pulsing, no other loops.

### 9.5 When nothing moves

Every motion, everyday, signature or loop, follows the same rules:

- **Windows' animations off, Remote Desktop, or no hardware drawing** (`MotionPreference.PrefersStill`): nothing moves; every change lands at once in its final state.
- **Nobody can see it** (the window hidden or minimised, the PC locked or disconnected; `BrandMotion.IsSeen`, `BrandMotion.WatchSeen`): nothing moves; the window shows the final state when it is seen again. A signature moment missed this way is not played later.
- **A motion never holds anything up:** a control acts when it is pressed and the motion follows; a new change starts from where the drawing is, never after the old one ends.

## 10. Installer

The installer is the first screen a person sees, so it is held to the same bar as the app.

- **One download per release:** a setup `.exe` (WiX v7 bundle) carrying the MSI. Its window is the family's own (`sgc-shared` setup window, WPF, the same tokens and controls): the **Setup** kind (§5), with one primary button. The taskbar and a screen reader call it "<App> setup", never by the app's name alone; on a page that says how a job went, or why it cannot start, the headline stands before that ("<App> is installed - <App> setup"), so a person who comes back to the window hears it. The bar in the window keeps "<App> setup". A press of Cancel while a job runs is answered at once: the step becomes "Cancelling…".
- **Steps:** checking ("Checking this PC…" over an empty bar, no shape, §12, while the window learns what is installed), Install (with the consent facts on show, read from the left), progress (the step in the line's place, with the bar under it), done (state shape Good, "Open <App>" primary), restart needed (a job that ended well but that Windows finishes only with a restart: the triangle, the statement asks the person to restart the PC, Close only, and a passive run stays open on it; the setup never restarts the PC itself), failed (what was changed, the reason on the page, and Try again as the primary button with Close beside it. A failed job has the diamond. One the person cancelled has the triangle when it had begun, and the ring when nothing was changed. A failed removal has Try again as its quiet-danger button, as a removal is never primary; a refusal by policy has none, as a second try would meet the same (a refusal because Windows Installer was busy does offer it); a repair or update that stopped part way offers Open first when the app is there to open, and Try again when it is not). Remove and repair use the same window and words. The button that starts a job (Install, Update, Repair, Remove) wears the UAC shield, as Windows' guideline asks of the entry point of a flow whose every path asks for permission (the shared `UacShield`, §6).
- **Refusals:** a job this PC's settings refused, or that Windows Installer could not start yet, has its own page, never the failed page's advice to restart and try again. The codes, each checked against Microsoft Learn:

  | Code | Where it is defined | Page |
  | --- | --- | --- |
  | 1260 `ERROR_ACCESS_DISABLED_BY_POLICY`, before any package ran | System Error Codes (1000-1299) | Refused (`Blocked`), Close; every job |
  | 1625 `ERROR_INSTALL_PACKAGE_REJECTED` | MsiExec.exe and InstMsi.exe error messages | Refused (`Blocked`), Close; install, update, repair |
  | 1618 `ERROR_INSTALL_ALREADY_RUNNING` | MsiExec.exe and InstMsi.exe error messages | Busy (`Busy`, triangle), Try again; install, update, repair |

  Two pages are for a restart Windows still owes. Before a job, files of the app that wait for one are the page "Restart this PC first" (`RestartFirst`, triangle, Close, 350 `ERROR_FAIL_NOACTION_REBOOT`); a removal is never held up. After an install, an update or a repair, files the restart would take away are the page that asks for the restart and then to install again (`FilesLost`, Problem, Close, 3017 `ERROR_FAIL_REBOOT_REQUIRED`), never "Restart this PC to finish".

  Not refusals, on purpose: 1601 (the Windows Installer service could not be reached: a fault, so the failed page), 1640 and 1645 (a remote session's refusal: other advice), 1643, 1644 and 1649 (patch and transform policy: the family ships neither), 1259 (the person declined Windows' compatibility warning) and 1719 (a message number shown by Windows Installer's own dialogs, not a code it returns). A removal Windows Installer refuses keeps the failed removal page, with the refusal page's Learn more and no Try again. Windows Installer refuses as the package starts, after the setup closed the app's open copies, so a refused or busy update or repair offers Open first when the program is there, and its words never say the app is still open.
- **What a removal may take too.** When the app made something on the PC that lives without it (Chappa'ai's bridge), the Remove page asks about it with one tick box on the page itself, ticked, under the line: its words, and one short line under them that says what follows and changes with the tick ("It cannot be brought back." / "Your bridge stays and keeps running."). Learn more says once more that it does not come back. The box is there only while the thing is, and it is the only tick box outside Options. A removal with nobody to ask decides nothing that cannot be undone.
- **Links:** one row of them on the page: Learn more, Options, Licence and Privacy, before an install, and Licence and Privacy before an update and a repair too. The privacy policy opens as the person signed in, and "The page did not open. Try again, or go to" is shown with its address when Windows will not open it.
- **Options** (what a person may decide before a first install, such as a check the app makes on its own, opening at sign-in or a desktop shortcut): closed until the person opens the link; it then stands in the place of the facts. It holds ordinary tick boxes, lined up on their left, each with its words and at most one short line under them. What may be turned off is ticked unless they turned it off; what may be added is not ticked. A choice of install folder is never offered. An update or a repair shows none of it and keeps what is there. A choice is saved only when the job ended well, and when setup cannot save it, or cannot start the app to save it, the last page says where to set it. A quiet or passive run shows nothing and changes nothing.
- **Forbidden on any installer screen:** the words "Wizard", "Setup Wizard", "Readme Information", "Please read the following information", "Click Next to continue"; stock WiX banners or bitmaps; a licence page that blocks installing (GPL-3.0 section 9: a person need not accept the licence to receive or run the program, so the licence is one click away, not a gate); Times or Tahoma text.
- **The MSI has no pages of its own:** the setup window is what a person sees.
- **Teardown:** removal from the app and from Windows' Apps list removes everything the app put on the PC, and says so first. Two things in people's own profiles stay, on purpose. Where a person's windows were (§5) stays unless that person starts the removal with their own rights: a process with administrator or system rights that deletes inside a folder a person can change could be led to delete something else. And an account that is not signed in at the time keeps the choices the app kept for it (`docs/decisions.md`, 15 Dec 2026).
- **Words:** the same vocabulary and budgets as the app (§11).

## 11. Voice

- **Who reads it:** a beginner. Every fix is a button; never tell a person to start a service, open a file, edit a setting by hand or run a command.
- **Say what, not why.** One statement per window, then at most one short line (aim for eight words) that says what to do or what happens next. Reasons, history and detail go behind a closed "Learn more" or an info glyph. One exception: a question that asks a person to agree to something (remove, delete, replace, take a risk) states on its line every fact they must know before agreeing, whole, even past eight words (`ConfirmCopy`); its window's word budget still holds.
- **Word budgets:** each window has a hard budget of words on show, tested (`WordBudgetTests` in Puddle Jumper; Chappa'ai, MALP and Window of Opportunity get their own). Consent facts are never cut to meet a budget.
- **No jargon:** broker, bridge (except where a fact is only about bridges), NAT, proxy, service, host, daemon, registry, port forwarding. Say "relay" for Chappa'ai's Tor relay.
- **Honest:** every sentence is true to the code; nothing claims what has not been checked.
- **Names:** Puddle Jumper, Chappa'ai, MALP, Window of Opportunity, SGC Labs. No other product's name or imagery. Every app that runs Tor software says it is not made by the Tor Project.
- **Mechanics:** sentence case; buttons are verbs naming what they do ("Start sharing", "Stop sharing", "Remove Puddle Jumper…"); an ellipsis on a button that asks a question first; a line about what is happening now ends in an ellipsis, as Windows' progress text does ("Checking this PC…", "Installing files…"; the shared progress and setup windows add it, `ProgressLine`), and an outcome in a full stop; numbers as figures; dates as "1 Dec"; no exclamation marks; no "please"; no "oops".
- **Documentation** (README, release notes, help pages) uses the same voice, the same names and pictures from the gallery or the real app, never mock-ups passed off as real.

## 12. Accessibility, DPI and states

- **DPI:** correct at 100, 125, 150, 175, 200 and 225% scaling and at 225% text size; per-monitor DPI aware; no bitmap scaled up; tray maps per size.
- **Themes:** light, dark and high contrast (any Windows contrast theme) followed live.
- **High contrast has shapes, not colour:** every window has a 2 px edge in `WindowText` (`Brand.WindowEdge`; none in light and dark); a button that removes something has a second 1 px line inside its edge (`Brand.DangerInset`, drawn by the template for `Brand.Style.Button.QuietDanger` through `RemovalCue`); a control that is off, including a Learn more header and an info glyph, is drawn in Windows' disabled colour (`GrayText`) and nothing lights when the pointer passes over it.
- **A number that cannot be used is said at the number:** the sentence that says what is wrong sits directly under its box and ends at its right edge (`FieldProblem`: a state mark at its problem level, then the words in `Brand.Style.Text.FieldError`), the box gets a heavier edge in the danger colour (`InputError.HasError`; a 2 px edge in `WindowText` in high contrast), and the window's main button stays off until it is mended. Never a message at the foot of the window away from the box.
- **Keyboard and screen reader:** every action by keyboard; focus starts on the safe choice; where a page changes what the buttons do under the keyboard (setup), Enter and Space press nothing for half a second; a state change is announced once, politely; errors in a read-only, assertive live text box. A window that already knows its state says it once as it opens. The statement of a window under another waits until that one has closed.
- **Access keys** (Alt and a letter): on the action of a question window, its label's first letter, and on a tray menu's entries, each letter once in a menu. None on Cancel, Close or OK, which have Esc and Enter, and none in a main window, where Tab reaches everything in a few presses. In a question the letter alone does nothing. In every window a key held down presses once: what the press opens is not pressed by the same hold.
- **States every window designs for:** checking/loading (`Checking`: the dark ring and no shape beside the words, in setup an empty bar under them, still, and words ending in an ellipsis, "Checking…" or "Checking this PC…", on show and told to a screen reader; never a spinner; in a list of several states, such as ports, a line that is being checked has an open ring, still, in the place of its shape, `StateMark.Checking`, which never stands beside a statement), empty (what it is and the one action to start), working, paused, warning, problem (what is wrong in one line and a button that fixes it, or says what to do), and offline/no permission. A state without a designed screen is a bug.
- **Pictures for review:** every UI change comes with gallery or real-window pictures in light, dark and high contrast, at 100% and 150% (and 225% text for text-heavy windows), before it is called done.

## 13. Where the family falls short today

Checked on 8 Dec 2026 against the code and real screenshots, and each row again as it changed. Each is to be fixed or decided; none is accepted as the standard. A fixed row is removed, and its number is not reused: rows 3 and 4 (the stock installer pages and the empty setup band, replaced by the family's setup window, `src/Sgc.Setup`), 5 (tray badge colours, sgc-shared#49), 7 and 8 (Puddle Jumper's Settings and main window: the day box is on the number-box column, the removal buttons share one width, Learn more is centred and the problem state has its footer button, sgc-labs/PuddleJumper#119; a Settings window without a band is allowed by §5), 10 (this document's token tables, now held by `DesignDocumentTokenTests`, sgc-shared#52), 14, 15 and 16 (every corner a radius token, the glyphs drawn for the family, and the history charts' colours the tokens `ChartUse` and `ChartLimit`, sgc-shared#147), and 17 (the band with the blue-to-orange line and the large state emblem, which no window used) were fixed.

| # | Where | Gap | Severity |
|---|---|---|---|
| 1 | Chappa'ai (`src/Chappaai.App`) and MALP (`src/MALP.App`) | The main window of each C# app is an empty Visual Studio template (`Title="MainWindow"`, 800×450, no style). Chappa'ai's About uses the family's tokens; MALP has nothing of them yet. | blocker for their 0.9.0 |
| 2 | Chappa'ai today (`Chappaai.ps1`) | The shipped UI is eight inline-XAML windows in PowerShell with hard-coded colours, several off the palette (`#E6E9EC`, `#C9CED3`, `#E6E9ED`, `#FFE2B0`, `#000000`), a WinForms tray icon and `MessageBox` dialogs. | major (replaced by the C# app) |
| 6 | Title bar on Windows 10 | `BrandTitleBar` needs Windows 11 (build 22000+) to colour the title bar. On Windows 10 it is Windows' own, light or dark, a shade apart from the page or the band; over a band without title or icon (sgc-shared#48). The family's own title bar has its colours there too. | minor |
| 9 | Contrast of `Border` | 1.23–1.41:1: decoration only by design; it must never become the edge of anything a person uses. | watch |
| 11 | Chappa'ai and MALP word budgets, galleries, design documents | None exist yet. | major for their 0.9.0 |
| 12 | Chappa'ai's and MALP's windows | They do not use `Placement` yet (§5, "Where windows reopen"): each opens centred on the screen or on its owner every time. Chappa'ai's desk widget is the one exception. | minor, for their 0.9.0 |
| 13 | The setup window | It runs on .NET Framework 4.8, which Windows has built in, so the setup program carries no .NET (sgc-shared#60). WPF on 4.8 has no heading levels, so Narrator cannot move from heading to heading there (§12); every other name, role and announcement is as in the apps. Accepted on 9 Dec 2026 (`docs/decisions.md`). Where 4.8 is missing (Windows 10 LTSC 1607 and 1809 may lack it), the window is not begun: an install, update or repair changes nothing and ends with 1654; a run with the window asks in Windows' own message, No first, whether to open Microsoft's 4.8 page; a quiet or passive run shows nothing; a removal goes on without the window (`docs/decisions.md`, 9 Dec 2026). Not yet proven on the Windows 10 LTSC 1809 test machine (sgc-labs/PuddleJumper#117). | heading levels: minor, accepted; the 4.8 check: accepted on 10 Dec 2026, unproven until sgc-labs/PuddleJumper#117 |

## 14. How work is checked against this

1. Build with the family's controls and tokens only.
2. Render the gallery and the real windows (`PJ_DESIGN_OUT` in Puddle Jumper; the same for each app) in light, dark, high contrast, 100% and 150%.
3. For a public release, run the independent audit: `tools/Invoke-AgyAudit.ps1` (prompt: `docs/audit/agy-audit-prompt.md`).
4. Fix every BLOCKER and MAJOR before the work is called done; a finding that is disputed is written up with both sides for the maintainer.
