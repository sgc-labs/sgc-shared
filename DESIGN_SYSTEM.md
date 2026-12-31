---
description: The one design system of the SGC Labs family (Puddle Jumper, Chappa'ai, MALP, Window of Opportunity): palette, type, spacing, window chrome, icons, tray, installer, tone, accessibility. Every window, dialog, tray menu, installer screen, picture and document follows it.
---

<!-- SPDX-License-Identifier: GPL-3.0-or-later
     Copyright (C) 2026 SGC Labs contributors -->

# SGC Labs design system

**Puddle Jumper**, **Chappa'ai**, **MALP** and **Window of Opportunity** are one product family. They share one look, one set of controls and one voice, and differ only by their mark and their words. A rule here is not a suggestion: a window that breaks one is not finished.

| What | Source of truth |
|---|---|
| Colours, type sizes, spacing, radius | `src/Sgc.Shell/Design/Brand*.xaml`. This page copies the values for reading; where they differ the tokens win, and the page is mended in the same commit |
| Controls and styles | `src/Sgc.Shell/Design/BrandStyles.xaml` and the classes beside it |
| Contrast pairs | `BrandContrast.Pairings`, checked by `BrandTokenTests` |
| Each app's mark | `assets/logo-<app>/` in the app's own repository, never here |
| How Puddle Jumper applies it, window by window | `docs/design/puddle-jumper-design.md` in its repository |

Apps use the library's tokens, styles and controls. They never copy one into their own code.

## 1. Character

Calm, capable, kind. Well-made infrastructure: not a toy, not a security product, not a dashboard.

| Is | Is not |
|---|---|
| One clear thing to look at per window | Every state shouting |
| A title bar in the colour of what is under it (in dark, one colour), a quiet page, one lit ring | Neon, gradients everywhere, glass, a glow on anything but the ring |
| Plain words a beginner knows | Jargon (broker, NAT, relay internals, "the service", "the proxy") |
| Honest: the full story one click away | Hiding a consequence to look friendly |
| Quiet motion: short Windows-like transitions, one signature moment | Spinners, pulsing, bouncing, loops |

### 1.1 Signature: the ring

The apps and their installers look custom-made, with a restrained sci-fi feel: a precise instrument, not a spectacle. Nothing cheesy, and nothing that recalls any film or series in shape or sound. The names are a nod to science fiction, the look is our own.

- **The ring is the family's motif.** Every mark but MALP's and Window of Opportunity's (§1.2) is built on one (§7). It is in the main window's picture (§2.5), in About's moving mark (§9.4) and in the tray, and the signature moment is the ring lighting up (§9.3).
- **Instrument-grade detail.** Hairlines sit on whole device pixels at every scale; one stroke weight per size; figures are tabular; shapes are centred by eye, not just by their boxes.
- **Our own glyphs** (§7), drawn in the ring's stroke weight, not taken from an icon font.
- **The installer is the showpiece** (§10): one of the family's small windows, with the app's own picture in it. The largest mark stays About's moving one (76, `Brand.Size.Mark.About`).

The full set is for 1.0.0. Type stays Segoe UI: a display typeface was tried and not adopted (`docs/decisions.md`, 9 Dec 2026).

### 1.2 Window of Opportunity's exceptions

Window of Opportunity has eight exceptions of its own. No other app takes them up, and nothing in the shared library changes for them:

- a main window with a band, a list on a card and a footer bar, which opens wider than the family's and can be resized, in place of the picture, the statement and the 420 width (§5). It has no signature moment (§9.3);
- its mark: a tall, tapered cell in greys and amber, not a ring (§7);
- a small still bar beside a figure, in two of the theme's greys and outlined in high contrast, that shows what is left. The shared progress bar means work in progress;
- art in the main window's band: stars, and the top of its mark. In a wide window also stars beside or below the list, in the dark theme only, and with enough room at both sides one ring and one small ship;
- the colours of that art: three star tints, the ring's blue, the greys of the ship, and the greys and amber of its mark. They are used in its art and nowhere else;
- larger text and controls when the window has room for the whole list at that size;
- tick boxes in Settings where the person picks which of a service's limits the list shows. They are in the service's details: one line for each group, with its limits beside or under it, or only the limits where there are no groups. They are the shared tick box, and take effect at once. The service itself, and any other on/off setting, is a switch;
- no badge on its tray icon while all is well (§8): beside a quota a green dot would read as "plenty left". The warning triangle stands for one thing only, a service that needs signing in or connecting again.

The art in the band and around the list never moves, never stands behind words or buttons, is not drawn in high contrast, is not announced by a screen reader, and gives way before any figure or word does.

## 2. Colour

All colour comes from tokens (`Brand.<Name>`), referenced as `DynamicResource`. **No colour literal appears in any app's XAML or C#**, except the mark's own pixel maps in `assets/logo-<app>/` and the code that draws the mark from them, held to them by a test, an app's own part of the picture (§2.5), and Window of Opportunity's art (§1.2). Three sets with the same keys: light, dark, high contrast. `BrandTheme.Follow` swaps them live.

### 2.1 Core tokens

| Token | Light | Dark | High contrast | Use |
|---|---|---|---|---|
| `Window` | #F3F5F8 | #14171B | Window | the page |
| `Card` | #FFFFFF | #1D2127 | Window | raised cards, tiles, footer |
| `Well` | #E9EDF2 | #0F1215 | Window | sunken areas, disabled boxes |
| `Header` | #E1E9F3 | #1E2227 | Window | About's band, as light as the picture's sky in light |
| `TitleBar` | #F3F5F8 | #1E2227 | Window | the title bar over a page |
| `TitleBarSky` | #E1E9F3 | #1E2227 | Window | the title bar over the picture and over About's band |
| `TitleBarNotice` | #FFFFFF | #1E2227 | Window | the title bar over the strip with a notice |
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
| `Pressed` | #D9DFE6 | #2D333B | Window | a secondary, small or quiet button, a link or Learn more while it is pressed (high contrast shows the press by its ring) |
| `ChartUse` | #1F5FBF | #3D8BFF | Highlight | the history charts' bars |
| `ChartSecond` | #C2500F | #E76624 | WindowText | upload, beside `ChartUse` for download: the line in MALP's live graph (dashed in high contrast) and the bars in its history |
| `ChartMark` | #2B14181D | #2BF2F4F6 | HotTrack | behind the bars of the time pointed at (17%, and in high contrast an outline) |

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

Blue #338CED and orange #E76624 are the family's colours, taken from the marks. They are seen in three places only: the **ring** with its light and the craft's path along it (blue alone, never blue-to-orange), in the picture and in About's moving mark; the **craft's engine** in the picture (orange); and the **people** in Chappa'ai's picture (orange lights). The picture and the mark have them in colours of their own (§2.5), and no token holds them. Not on buttons, text, icons, lines, progress bars or backgrounds. The progress bar's fill is `Accent`, plain. `ChartSecond` has the same value as the orange in dark and is a token of its own, for charts only.

### 2.4 Contrast

Text 4.5:1, any shape or edge a person must see 3:1 (WCAG 2.2 AA), in light and dark, against every surface it sits on. Every pair is listed in `BrandContrast.Pairings`, and a new one is added there before it is used. In high contrast the same pairs are tested on the four Windows contrast themes. `ContrastTableTests` fails for a pair below its least ratio, and for a colour of words that no text pair covers.

### 2.5 The picture

The picture (`RingPicture`) shows the state in shapes. The craft stands left of the ring and goes through it from left to right. The ring is dark and the craft on the ground while nothing is on; the ring fills clockwise from its top while the work starts, or as setup's bar does; it is lit once that is done. In a main window the craft then lifts off and waits, and is through the ring while the app's work is under way; in setup it stays on the ground, because the app is not at work. It is decoration to a screen reader: the statement says the same in words. The state's shape stands small (14) beside the headline.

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
| `Runner` | #338CED | #FFFFFF | WindowText | a light that runs round the ring, in an app's own scene |
| `Trail` | #2F84E3 at 62% | #338CED | WindowText | the trail behind the moving craft |

In high contrast the lit ring is drawn heavy and the dark one thin, so the two differ by shape.

An app may have its own scene around the ring, drawn in that app from these colours, when its work is not one craft's flight. Chappa'ai has: the ring on a hill, and one light for each person connected. What the scene has that the family's does not, such as MALP's far side and its bars, has its approved colours in the app's own code, in one file. They are used in the picture only, never in a control or in text.

## 3. Type

Segoe UI Variable (Text and Display) on Windows 11, Segoe UI on Windows 10. No other typeface, no web font, no bundled font. Sizes at 100%; every style hands size and line height to `TextScale`, so all text follows Windows' Text size setting.

| Style (`Brand.Style.Text.*`) | Size / line | Weight | Use |
|---|---|---|---|
| `Hero` | 28 / 34, Display | Semibold | the one statement of a window |
| `Numeric` | 32 / 36, Display | Semibold, tabular figures | a figure in a tile |
| `Title` | 20 / 26, Display | Semibold | a dialog's question, a window's title |
| `Subtitle` | 16 / 22 | Semibold | a step in progress |
| `Body` | 14 / 20 | Regular | what a person reads first |
| `Secondary` | 13 / 18 | Regular | notes, units, what Learn more opens |
| `Caption` | 12 / 16 | Regular | timestamps, legal lines |
| `Section` | 13 / 18 | Semibold | a group's small heading |

Rules: sentence case everywhere; no all capitals; no italics; no underline except a real link; at most one `Hero` per window; at most four sizes on one page, besides the figure and the words in a tile; numbers that change use tabular figures.

## 4. Space, size, radius, elevation

- **Grid:** 4 px. Spacing is 4, 8, 12, 16, 24, 32 or 48. No other value. A control's own inner geometry (where a switch's knob sits, a 2 px optical nudge) is not spacing; each case is named, with its reason, in `GridAndScaleTests`, which fails on any other value off the grid.
- **Gutter:** 28 px each side of a window, and the scroll bar lies in the right one (`ScrollAccess.BarOver`), so nothing moves sideways as a page starts to scroll; 20 px inside a card's rows, 16 px in a card of `CardRows` (rows at least 48 high, a line between each two, the switch or button at the end; a switch is a `Switch`); 16 px around the footer's buttons.
- **Control height:** 36 px minimum (`Brand.Size.Control`). At least 32 px: a small button, "Learn more", "Options", a link button, links in secondary type inside the text, and a tick box's row. A button inside a card's row may be 32. Touch targets 44 px for glyph buttons.
- **Alignment:** within a card, words, notes and what is wrong share one left edge, and switches and buttons one right edge. A row reads: words, info glyph right after them, number box (`Brand.Style.NumberBox.InRow`), unit, switch; boxes and units each keep one column, also in a row with no unit or switch. A press on the words turns the switch (`SwitchWords`). A nested option stands in its parent's row with no line between them, its words 16 further in and its box and switch on the card's columns.
- **Radius:** 6 small (tooltip, a tick box, a row in a menu, the outline of a link, the line inside a removal button, the keyboard ring inside a title bar button or a row, and the thin progress and scroll bars, whose ends it rounds fully), 8 control, 12 card/tile/menu, pill for switches. MALP's meter is a window without a title bar: 8, as Windows 11 rounds its windows. Nothing else.
- **Elevation:** 0 page; 1 card (1 px `Border` + soft shadow, opacity 0.10 light / 0.35 dark / 0 high contrast); 2 menu/tooltip. Windows draw their own shadow.

## 5. Window chrome

Every top-level window of every app is one of six kinds. Nothing else.

| Kind | Examples | Chrome |
|---|---|---|
| **Main** | the app's main window | the family's title bar with the corner button, the notice strip while there is a notice, the picture (or the app's live graph), one statement with one line or two figures under it (a line saying what the app does may stand with the figures), the action, and a bar at the bottom: today's figure or a quiet Stop at the left, Settings and About at the right, each a small button. No band, no cards, no footer bar |
| **Primary** | About | the family's title bar with the corner button, the **band** with the app's moving mark, its name, and the version with its button beside it on one line, then the page, and a footer bar. The page ends with the legal lines in `Caption`, never behind a heading: one paragraph for the licence, one for what is said of Tor |
| **Secondary** | Settings, Connections, a long form | the family's title bar with the corner button, `Title` heading on the page (not where the title bar says the same), cards, footer bar |
| **Question / progress** | confirm dialogs, the elevated helper's progress | the family's title bar with Close only, the app's picture where the page sets something up, the question or step, one line, Learn more, footer bar. A job that stops something ends with the paused shape, not the good one |
| **Setup** | the installer's own window | the family's title bar with Minimise and Close, the still picture, one headline, one line, one row of links, footer bar |
| **Desk widget** | MALP's live meter | no title bar, band or footer: one card with its own edge |

### The title bar

- **The family's own:** `WindowBar.Give(window, mark)`, one call for each window, the same on Windows 10 and 11. It is 32 high. In light it has the colour of what touches it now (a page, the picture, About's band or the notice strip), so it changes when the picture gives way or the band scrolls off. In dark it is one colour, `Header`'s, over all of them. It has the app's mark (16, on a dark tile in light mode) and the window's name in `Caption`, then Move window (§6), Minimise and Close, each 46 × 32, in Windows' signs and sizes with its red Close. The family draws them because Windows cannot show Minimise and Close without a grey Maximise. Maximise is there only where the window can be resized.
- **Its line:** none, but a 1 px `TitleBarLine` in light while the page that touches it is scrolled, not while the picture or the band still does, and in high contrast a 1 px line in window text always.
- **Its size:** the bar grows with the text; its mark and buttons stop at one and a half times. While another window is in use the name and icons are quieter and the mark is at 60%.
- **Keyboard:** Minimise, Maximise and Close are not Tab stops and have those names for a screen reader. Move window is the window's last Tab stop. A question, a progress window and setup have no Move window. Moving the window, a right click, Alt+Space, Alt+F4 and Windows with the arrows stay Windows' own work.
- **A window with no button in the taskbar** (Settings, About, Connections) is minimised with its owner and comes back with it. MALP's have one, since its meter has none.
- **Windows' own title bar** is what a window without that call keeps, and the way back should a PC show a fault. `BrandTitleBar.Apply` colours it as what is under it on Windows 11: `Header` in dark; in light the page's colour, or the band's over a band. Above a band it draws no title and no icon, on every Windows and in high contrast, so the band says the name once. On Windows 10 it is Windows' own, light or dark with the theme (§13).

### Buttons

- **Footer bar:** every window that has buttons keeps them in a footer bar that is always in view; content scrolls above it. Buttons right-aligned, the safe or primary one rightmost, in a wrapping row (`ButtonRow`), 8 px apart across and down.
- **A main window has no footer bar.** Its action is one button straight under the statement. A second button stands to the left of it, as wide as its words, and under it where the two do not fit side by side (`ButtonPair`). Start is blue, Stop is outlined. Nothing scrolls, so both are always in view. An app with nothing to start or stop has no button there. An app whose work goes on for weeks (Chappa'ai) has one only while the person must act; its Stop is a small button at the left of the bottom bar (`BottomBar.Action`).
- **One primary button per window**, and it is the safe or expected choice. Removal is never primary.
- **An action that removes or deletes something** ("Remove Puddle Jumper…", "Delete logs…") is the quiet-danger button, never the filled blue one, and the safe way out stays the main button where there is one. Every other action is the blue button. Apps dress it with `ActionButton.Dress(button, removes)`.
- **A button the state asks for leads:** while a window shows one that its state asks for more than the footer action, such as a window of an older copy, that one is blue (`ActionButton.Lead`) and the footer action is secondary. When it goes, the footer action is blue again. On a main window the big button turns the app's work on or off, or in an app whose work goes on for weeks does what the person must do next; a waiting update is a link in the notice strip and never takes its place. Where something must be put right in Windows, the button for that stands beside it and is the blue one.
- **In a question the action has the main place when it is the expected choice** (an update, a put-back, a save): blue, rightmost, with Enter and the keyboard. The way out ("Not now", "Do not save") is the edged button before it, which Esc presses (`ConfirmCopy.GoesAheadIsMain`). Where the edged button acts too ("Close without saving"), Esc and the title bar's Close press neither and go back (`ConfirmCopy.EscapeGoesBack`). When going ahead is risky, or removes something, the way out stays the main button and has the keyboard. A removal is never the main button.

### Room and size

- **Widths:** Main, About, Connections, questions and setup are 420 wide as seen, so they meet edge to edge as one column. Settings is 512, and MALP's 420. From 150% text the 420 ones are 630. MALP's meter is 420 too, grows with the text in between and stops at 630.
- **Size and place:** windows open at their designed size at 100% and are pulled fully on-screen (`ScreenFollower`), up to the edge a person sees, not the invisible border Windows adds for resizing. As text size grows they grow with it, up to 92% of the screen they are on. The 92% limit holds only while a window grows: at 100% a window is its designed size, however small the screen, so a designed size fits within 92% of the smallest screen the family checks windows on, a 1366 x 768 screen at 100% with its 720-unit work area: at most 1256 units wide and 662 tall. Resizable windows have a sensible minimum, which grows with text size too; content reflows, never clips.
- **When room is short the picture gives way first,** down to 52 (46 in setup), then the page scrolls (setup), with the buttons outside the part that scrolls and the scroll bar in view.
- **Learn more in a main window** opens its text where the picture was. The button and the bar stay where they are, and a text longer than that room scrolls, the statement with it. It then ends 16 above the button, with a line there while more follows (`ScrollAccess.Foot`).
- **Notices:** one strip under the title bar (`NoticeStrip`), one notice at a time, one sentence and at most two small buttons. It takes its room from the picture: the statement and the button never move. What stops or hinders the app's work is a state, said by the statement, never a notice.
- **Links side by side** have at least 8 px between their outlines, so in high contrast, where each is boxed, two never touch. A link button's outline stands 4 px outside its words, so the words of two are 16 px apart. Links that wrap keep 8 px down as well.
- **About's banner** goes on in its colour behind the scroll bar, to the window's edge (`ScrolledBand`); beside it the bar has its thumb and no track.
- **Desk widget:** small, moved by dragging it, and not in the taskbar. Its menu opens on a right-click, the menu key and Shift+F10, so everything in it can be reached from the keyboard. It reopens where it was left. MALP's live graph is drawn in MALP, from the shared tokens: no other app draws one.
- **A picture of a window** shows what the window draws itself, its title bar included, and no edge added to it: in high contrast it has its own 2 px edge on all four sides (`Brand.WindowEdge`).

### Where windows go

- **Reopening** (`Placement`): the main window and the desk widget reopen where the person last left them, on that screen if it is still there, and a resizable one at the size they gave it; otherwise at their designed place and size. One left maximised reopens maximised and goes back to the place and size it had before; one snapped to a part of the screen reopens there as an ordinary window. All of a window is on one screen, at that screen's scale.
- **Second windows** (`SecondWindow`): Settings, About and every other window opened from one of the app's own opens centred over that window, on its screen, all of it in view, each time; a resizable one keeps the size the person gave it. With no window of the app on show it opens in the middle of the screen in use. Questions and progress do the same.
- **Settings and About lock the app's other windows** while they are open. Asked for again, or when a locked window is pressed, the open one comes to the front.
- **The places are kept** in one small file of the person's own (`%LOCALAPPDATA%\SGC Labs\<app>\windows.json`). Setup deletes it for the person who removes the app, with that person's own rights: itself, or in a second setup when it runs as administrator (§10). When neither can be, the file stays. An app that setup asks to close saves no places. The app's privacy page says so.
- **Edge to edge** (`WindowSnap`): a Primary or Secondary window, or the desk widget, that the person drops within 20 px of another window of the family, or of an edge of the screen's usable area, moves itself flush against it. Side by side, their tops line up when they are already close; stacked, their left sides do. Only the dropped window moves, once: nothing is resized, no window follows another, and nothing is announced. While the window is in hand and that near, a faint light stands where the two will touch, on the edge it will meet (`EdgeLines`): a 1 px line and a glow that reaches 8 px in, both fading to nothing at the ends and growing as the window comes nearer, full at 4 px. In dark it is `Accent` (line 50%, glow 18%), in light `AccentPressed` (75%, 30%), so that it is seen on white; in high contrast a plain 2 px line. It fades in over `Fast` with `EaseEnter` and out with `EaseExit`. Alt held while letting go (or with the Enter that ends a move by keyboard) turns it off for that drop, and takes the light away. A window that Windows Snap or FancyZones placed is left alone. The edge that counts is the one a person sees.
- **Sent to a corner** (`WindowCorner`, the Move window button): to one of the four corners of the usable area of its screen, or to the middle, at its own size, flush with the screen's edges and the taskbar. When a window of the family can be seen in that corner the new one goes flush after it along the same side of the screen, beside it when there is no room that way, and on top only when there is none there either. No other window moves. The button is for the windows a person keeps open (main window, Settings, About), not for a question, a progress window or setup.
- **Where the taskbar hides itself** (`HiddenTaskbar`), a window sent to a corner, pulled back inside, snapped or reopened there leaves two pixels free at that edge, and so does one kept in front when it grows or is let go of flush with the right or the bottom: it would otherwise stop the taskbar from coming out. A window as large as the usable area has no such room to leave.

## 6. Controls

Only the family's controls, from `Sgc.Shell`. An app that needs one the family lacks adds it to `Sgc.Shell` first, with tests and gallery pictures; it never styles one inside an app.

| Control | What it is |
|---|---|
| Window, title bar (`WindowBar`), footer bar and its button row, card, divider, menu, tooltip | §4 and §5 |
| Banner | The band of About |
| Picture (`RingPicture`) | §2.5 |
| State line (`StateLine`) | The state's shape (14), the headline in `Hero`, and one line with "Learn more" beside it, which opens its text in place, under the line, and then reads "Show less". No shape while the app is still checking |
| Bottom bar (`BottomBar`) | Small buttons on one base line: at the left a figure that opens what it counts, or the app's quiet Stop; Settings and About at the right. Settings wears Windows' shield where opening it always asks |
| Notice strip (`NoticeStrip`) | A notice line on the card colour, with a 2 px edge in `Accent` along its foot while something downloads |
| Notice line (`NoticeLine`) | One centred sentence and at most two small buttons after it, or below it where they do not fit; one that opens the browser is a link with the arrow. The words and what a press does come from an `INotice` |
| Pair of equal buttons (`ButtonPair`) | One has the whole width; two have half each, or the main one has all that the other leaves |
| Chart by day (`DayChart`) | The last 30 days as bars, each row with its scale ("0–150"), one day at a time said in words under them. One Tab stop: the arrows a day, Page Up and Page Down a week |
| Chart of data both ways (`TrafficChart`) and its keys (`SeriesKey`: a short line, for upload dashed in high contrast) | Below |
| Bar of a limit (`LimitBar`) | The progress bar in `Accent`, in `Warning` from 80% and in `Problem` from 100%, always beside the figures in words |
| Tray state line and card (`TrayState`, `TrayCard`, `StatusCard`) | §8 |
| Stat tile, state mark | A row of tiles shares row heights, so the figures stand level |
| Buttons: primary, secondary, small, quiet, quiet-danger, header | The primary button is a fill with no edge: one in the same colour shows as a pale line inside the round corners at 125 and 150%. A small button is the secondary one beside words: 13, regular, 32 high. A quiet button has a 1 px outline in its label's colour (`Brand.QuietEdge`). A header link is at full text strength and is underlined while the pointer or the keyboard is on it or it is pressed |
| The band's own buttons | The edged header button is something to press on the band, such as a newer version in About. Its words are as heavy as on every other button with an edge. The band's primary button is the blue one with an edge, since blue alone is too close to the band in light, and has the band's own focus ring |
| Switch | A setting in a window. It takes effect at once, or with Save in a window that has it, as where Windows asks before settings are changed. Never a bare check box there |
| Tick box | For setup only (§10): what is ticked takes effect when the person presses the button |
| Link button, choice of several (`ChoiceButton`) | Below |
| Move window (`MoveWindowButton`) | The title bar button that opens a menu of five places (§5), right edge on right edge, each row with a small screen that shows the place. 46 × 32, square and edge to edge, lit with `TitleBarButtonHover` and `TitleBarButtonPressed`, its keyboard ring 2 px inside its edge, in the icon's colour while the button is lit. Enter, Space or Down opens it on the first row, and a screen reader is told the place once the window is there |
| Scroll area (`Brand.Style.ScrollViewer`) | A thin thumb on `BorderControl` over a thin track in `Well` with a `Border` edge, so how much there is and where the person is stays visible at large text. No arrow buttons |
| Disclosure ("Learn more", `DisclosureHeader`) | A link with the chevron. Several stand in one row and open one at a time under it, so no heading moves |
| Info glyph (`InfoGlyphButton`) | 32 in a card's row (`.InRow`), 44 elsewhere. Its note opens directly under its own row, before any other sentence of that row |
| Number box, progress bar | |

**Every control** has an accessible name, help text where its label is not enough, a visible 2 px focus ring, can be reached by keyboard in reading order, and works at 225% text and in high contrast. One that cannot be used is drawn in the disabled colours and never keeps the accent: a switch or tick box that is on and greyed out is filled with `TextDisabled`.

**A choice of several.** One of three or more, or of two that are not on and off, is a `ChoiceButton`: a secondary button that says what is chosen, with a chevron. It opens the family's menu under it (above it where the screen ends), right edge on right edge, as wide as its words need and never narrower than the button, with a tick on the one in use. It stands at the right end of its row. On or off is a switch. The words beside the button say what the choice is about and are its `Label`. All are the same width, so a column of them lines up; in a card's row (`Brand.Style.ChoiceButton.InRow`) each is as wide as its words, up to that width. Words too long for it are whole in its tooltip. Commands in the same shape ("Move to a corner") keep one word on the button and tick nothing. There is no other drop-down list.

**Data both ways.** `TrafficChart` shows days, or five minutes, as bars on the ground against the sky (`PictureSky`, with its stars only while there are no bars): download above the ground, upload below, on one scale. It is as wide as its window, and its `Padding` is the room at the sides of the words and bars. 30 days have 84 above the ground and 20 below, 24 hours 60 and 14, and both have as much below as above when more goes up than fits. Fewer times than there is room for stand at the right. The figure of the scale stands on a thin line at its top, without "max"; a screen reader hears what it is. What is still counting is paler with a clear edge where the bars are wide enough, and striped in high contrast, never hollow: hollow is "lost". What nobody counted is a gap, never a zero. Under the bars, when it was measured, stands how fast the internet answered, with a mark at the top where something was lost. The one pointed at or chosen is said under the chart, always in the same place and never only in a tooltip; with nothing pointed at, the busiest is. Only a chart of one day says nothing there: the sums beside it are that day. It is one Tab stop: Left and Right one, Page Up and Page Down a week or an hour, Home, End. New figures come without a word to a screen reader, and the chosen one and the keyboard stay where they are.

**Button or link.** What does something, or opens a window of the app, is a button; it stays quiet, for the window has one blue one. What opens words in place is a link with the chevron. What opens outside the app, in the browser or in Notepad, is a link with the arrow (`LinkSign`). A screen reader hears "Opens in your browser." where that is always so, else "Opens in another app." A page's one main action stays its blue button, also when it opens the browser.

**Links.** A link button (`Brand.Style.Button.Link`) is underlined at rest. In high contrast it has a 1 px outline, dimmed when it is off. It is filled while the pointer is on it and more strongly while it is pressed; in high contrast the outline says both, 2 px and 3 px. It is as high as its words need. It stands in the notice strip, the state line (Learn more), About and setup's row of links (`WindowRules.LinksElsewhere`), and on any page where it opens outside the app.

**Buttons that ask Windows for permission.** A button whose action always ends in Windows' permission prompt wears the UAC shield before its label (Microsoft Learn, "User Account Control", Windows app design guidelines, read 20 Dec 2026). After a confirmation the prompt comes from its "yes", so that button wears it. An action that asks only sometimes, or never, has none, and the way out of a question never has.

- `UacShield` draws the system's own shield and leaves it off where Windows gives none. `ConfirmCopy.AsksForPermission` and `ActionButton.Dress` or `.Shield` put it on, and take it off when the action changes.
- The label stays the button's content and its spoken name. The shield is 16 by 16, read from Windows at the screen's own pixel size and never a small picture stretched (read again when the window moves to a screen at another scale). It does not grow with text size, unless the app asks for it (`UacShield.GrowsWithText`): then to one and a half times, as the mark in the title bar.
- On the primary button in every set, and on every button in high contrast, it wears a keyline: its own outline in the button's label colour, one device pixel wide at 100% and two at 150%. The shield itself is never recoloured.

**Large text.** Tests at 225% cover all three.

- A stat tile's figure is always one line, level with its neighbours' whatever length the name has. A figure too wide for its tile is drawn smaller, never wrapped or cut.
- In a list of names and values (`EdgeRowList`), when one row does not fit on a line every row puts its value 4 under its name, and every row that another follows keeps 8 clear below its value, besides the row's own margin.
- A large mark above the words (About's banner) grows with the text to one and a half times its size and no further. A mark in a band follows the text all the way.

## 7. Icons and marks

- **Glyphs** are drawn for the family in one 1.6 px stroke with round ends, growing with text size: the info glyph (an "i" in a ring, and the same "i" cut out of a solid disc while its note is open, never a cross, which reads as "clear the box"), a menu's tick, a tick box's tick, the chevron on what opens words and the arrow leaving a box on what opens outside the app. No icon font, no icon packs, no emoji, no stock clip art. One exception to the stroke: the signs in the title bar and the screens in Move window's menu have a 1 px line, as Windows' own have (whole pixels at every scale: 1 at 100% and 150%, 2 at 200%), and stop growing at 150% text.
- **State shapes** are vectors (circle, ring, triangle, diamond), never font glyphs.
- **Each app's mark** follows one construction: a ring with the app's own object, the family blue `#338CED` for the ring, one accent of `#E76624` at most, light details `#F2F4F6`; a dark tile `#1E2227` for the app icon; hand-drawn pixel maps at 16, 20, 24 and 32 px (no scaled-down vector at tray sizes); light-taskbar variants; a mono version. No two marks may read alike at 16 px. MALP's mark is the probe and is an exception: it has no ring. So is Window of Opportunity's (§1.2).
- **App icon (.ico):** 16, 20, 24, 32, 40, 48, 64, 128, 256 px, from the pixel maps and vectors in the mark's folder.
- Use no other product's imagery, wording or names in any picture or text, and never the Tor or Snowflake logos.

## 8. Tray

- **Icon:** the app's tray mark (pixel map for the size and taskbar colour), with the health badge in the bottom-right corner, drawn by the shared `TrayIconPainter`. `ShellTrayIcon` (`Sgc.Tray`) puts it by the clock. The badge shows the state's shape. Rebuilt when the taskbar's light or dark setting changes.
- **Tooltip:** `"<App name> - <state headline>"`, no full stop, no ellipsis. On Windows 11 it is the app's name alone: Windows makes the icon's name from it once and keeps it, so a state would grow old. On Windows 10 a warning's reason follows the headline.
- **Menu:** `Brand.Style.ContextMenu`. Order: the state, as a line of text (`TrayState`); separator; Open <App> (bold); the one action the state offers (Start or Stop); the app's window of numbers (Connections); Settings; About <App>; separator; Close <App>, or, while something carries on without the app, Close <App> (<what> stays on) ("Close Puddle Jumper (sharing stays on)").
  - One verb turns the same thing on in every state, and one turns it off (Puddle Jumper: "Start sharing" and "Stop sharing"). It is the one that is true of what happens: "Stop" only where it stays off until it is turned on again.
  - An action whose meaning the window must say first is not in the menu until it has been done once from the window. Nothing is there that cannot be done from the window too.
  - Sentence case, no submenus, no icons in items except Windows' shield on one that ends in Windows' question.
  - The row pointed at or reached by the arrows is `Well` with a 2 px `BorderControl` ring, drawn over the row so its words stay still. A menu longer than the screen scrolls.
- **Keys** (`TrayKeys`): Enter and Space on the icon do what a click does, once for each press. Shift+F10, and the menu key where Windows passes it on, open the menu with the keyboard on its first entry. After a right click no entry is marked, and the arrows and Esc work.
- **Card on pointing** (`TrayCard`): 280 wide, the app's picture if it has one, the name, the state, under a warning its reason (the main window's sentence, two lines at most at 100% text), and today's figures, with the hour they go up to where they are older ("Today, up to 14:00"). It never takes the keyboard and holds nothing to press; whatever it shows is also in the main window. It opens 8 clear of the taskbar, or of the box of hidden icons, so it covers no icon.
  - The icon is added under the app's name, and Windows 11 calls it by that alone; the menu's first line says the state.
  - `StatusCard` is the same for something that measures: what it is about, the state, one figure to a row, one thing to do, then a second figure under a line. A small picture (`Foot`) may stand under the figures; a screen reader is not told of it, so the words above say the same. What is empty takes no room, and it widens with the text, up to 560.
- **Notifications:** only for a change a person must act on or would otherwise miss (the app staying in the tray when its window closes); one sentence; never for routine success. On Windows 11 a notification can lie over the icon, so it asks for nothing at the icon. A click on it opens the window.

## 9. Motion

Motion is Windows' own: short, quiet and for a reason. It shows that something changed, where it went, or that a step is done; it never decorates. Timing and easing follow Fluent (Microsoft Learn, "Timing and easing" and "Motion in Windows", read 9 Dec 2026). Every value comes from `BrandMotion`; no window sets a duration or a curve of its own.

### 9.1 Timing and easing

| Token (`BrandMotion`) | Value | Fluent source | For |
|---|---|---|---|
| `Fast` | 167 ms | `ControlFastAnimationDuration` | a control's own change: hover, press, the switch knob, anything leaving |
| `Normal` | 250 ms | `ControlNormalAnimationDuration` | something arriving or moving: a state's new picture, Learn more opening, the progress bar, a dialog's entrance |
| `Signature` | 1000 ms at most | (the family's own) | a signature moment an app draws itself (§9.3) |
| `Waiting` | 90 s | (the family's own) | the ring fills by itself while nobody knows how long the work takes (§9.3) |
| `AlertFlash` | 600 ms | (the family's own) | one way of the desk widget's alert flash (§9.4) |
| `WidgetAppear` | 380 ms | (the family's own) | the desk widget's fade the first time it is shown |
| `Walk` | 3640 ms | (the family's own) | a light walks in when somebody comes (§9.3) |
| `Leaving` | 2480 ms at most | (the family's own) | a light goes out of the picture when somebody leaves (§9.3) |
| `BetweenWalks` | 10 s at least | (the family's own) | from one of those two to the next |
| `EaseEnter` | cubic-bezier(0, 0, 0, 1) | "Fast Out, Slow In" | arriving, and coming back to rest |
| `EaseExit` | cubic-bezier(1, 0, 1, 1) | "Slow Out, Fast In" | leaving, always with a fade |
| `EaseMove` | cubic-bezier(0.55, 0.55, 0, 1) | "point to point" | moving between two places or two values |
| `EvenThenStop` | an even speed, then a soft stop | (the family's own) | the walk |
| `StartThenEven` | a soft start, then an even speed | (the family's own) | the leaving |

Everyday motion lasts 150 to 300 ms; only the signature moment, the walk and the leaving, and the desk widget's two take longer. Nothing overshoots: no bounce, no spring, no elastic curve (Windows' "strong entrance" is not used).

### 9.2 What moves

| What | How |
|---|---|
| Buttons | The hover and press fills fade in over `Fast` with `EaseEnter`, and back out the same way. In high contrast a button shows hover and press by its ring, at once. |
| Switch | The knob slides to its side over `Fast` with `EaseMove`, and the track's colour fades with it. |
| Tick box | The fill comes and goes as the switch's track does, over `Fast`; the tick shows at once. |
| Picture and state | The old state fades out over `Fast` with `EaseExit` while the new one fades in over `Normal` with `EaseEnter`. The shape, the words and what a screen reader is told change at once; only the drawing eases. |
| Notice strip | It slides open or shut over `Normal` with `EaseMove`; the picture gives way, the statement and the buttons stay where they are. |
| Learn more | Its room opens at once, so it is scrolled into view and read at once; its text unfolds from the top under a soft edge and fades in over `Normal` with `EaseEnter`, and folds away over `Fast` with `EaseExit` before the room closes. Its chevron turns with it. One that closes because another opens beside it goes at once. |
| Progress bar | The fill eases to each new value over `Normal` with `EaseMove`. It never runs on its own: no indeterminate loop. |
| Dialogs (question and progress windows) | Their page fades in and rises 8 px over `Normal` with `EaseEnter` as they open. Windows draws the window itself; no window but the desk widget slides or fades as a whole, and nothing moves when a window closes. Primary and Secondary windows open still. |
| Focus | Windows' own: the ring appears at once. |
| Desk widget | It fades in over `WidgetAppear` the first time it is shown, and over `Normal` after that; it fades out over `Fast`. |

### 9.3 The signature moment

Each app has one signature moment, in its main window: the picture comes to life when the app's work begins (Puddle Jumper: when sharing connects). In `RingPicture` it is one journey with a rest on the way: the ring closes and lights and the craft lifts off once the app is ready (2 s), and the craft goes through the ring when the first person comes (2.2 s), with a trail behind it 44 long that fades as it stops. An app that draws its own scene keeps to `Signature`. Each part plays once when its change happens (not when a window opens on a state that was already reached), and ends in the still drawing of the state; people who come and go later only fade. It never repeats or loops, and it never delays what the window says or lets a person do.

**The ring fills** (`RingPicture.Fill`) as setup's bar does, over `Normal` with `EaseMove`. Where nobody knows how long the work takes, as when sharing starts, it fills by itself, ever more slowly, to nine tenths and no further: it closes only when the work is done. That one run lasts `Waiting` at 20 fps and never begins again. Where nothing may move it stands at six tenths.

**Somebody comes or goes** (Chappa'ai's main window): their light walks in (`Walk`), or the one furthest along goes out (`Leaving`). One at a time, `BetweenWalks` apart; whoever comes or goes meanwhile fades in or out over `Normal`, so the lights are always as many as the people, up to five.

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

The installer is the first screen a person sees, so it is held to the same bar as the app, with the same vocabulary and word budgets (§11).

- **One download per release:** a setup `.exe` (WiX v7 bundle) carrying the MSI, which has no pages of its own. The window is the family's (**Setup**, §5), with one primary button. The taskbar and a screen reader call it "<App> setup", never by the app's name alone; on a page that says how a job went, or why it cannot start, the headline stands before that ("<App> is installed - <App> setup"), so a person who comes back to the window hears it. The bar in the window keeps "<App> setup". A press of Cancel while a job runs is answered at once: the step becomes "Cancelling…".
- **The button that starts a job** (Install, Update, Repair, Remove) wears the UAC shield (§6). Remove and repair use the same window and words.
- **Links:** one row of them on the page: Learn more, Options, Licence and Privacy before an install; Licence and Privacy before an update and a repair too. Each says what a press does (`LinkSign`): Learn more and Options, which open text on the page, wear the chevron, down while closed and up while open; Licence and Privacy, which open the browser, wear an arrow leaving a box, and a screen reader hears that too. What Learn more and Options open ends with a link that puts it away: "Show less", "Hide options". The privacy policy opens as the person signed in, and "The page did not open. Try again, or go to" is shown with its address when Windows will not open it.
- **Forbidden on any installer screen:** the words "Wizard", "Setup Wizard", "Readme Information", "Please read the following information", "Click Next to continue"; stock WiX banners or bitmaps; a licence page that blocks installing (GPL-3.0 section 9: a person need not accept the licence to receive or run the program, so the licence is one click away, not a gate); Times or Tahoma text.

**The pages:**

| Page | What it has |
|---|---|
| Checking | "Checking this PC…" over an empty bar, no shape (§12) |
| Install | The consent facts on show, read from the left. Under an app's own picture one sentence alone is the line: centred, and there with Options open too |
| Progress | The step in the line's place, with the bar under it |
| Done | State shape Good, "Open <App>" primary |
| Restart needed | For a job that ended well but that Windows finishes only with a restart: the triangle, the statement asks the person to restart the PC, Close only. A passive run stays open on it. Setup never restarts the PC itself |
| Failed | What was changed, the reason on the page, and Try again as the primary button with Close beside it |

**The failed page.** A failed job has the diamond. One the person cancelled has the triangle when it had begun, and the ring when nothing was changed. A failed removal has Try again as its quiet-danger button. A repair or update that stopped part way offers Open first when the app is there to open, and Try again when it is not.

**Refusals.** A job this PC's settings refused, or that Windows Installer could not start yet, has its own page, never the failed page's advice to restart and try again. A refusal by policy has no Try again, as a second try would meet the same. The codes, each checked against Microsoft Learn:

| Code | Where it is defined | Page |
| --- | --- | --- |
| 1260 `ERROR_ACCESS_DISABLED_BY_POLICY`, before any package ran | System Error Codes (1000-1299) | Refused (`Blocked`), Close; every job |
| 1625 `ERROR_INSTALL_PACKAGE_REJECTED` | MsiExec.exe and InstMsi.exe error messages | Refused (`Blocked`), Close; install, update, repair |
| 1618 `ERROR_INSTALL_ALREADY_RUNNING` | MsiExec.exe and InstMsi.exe error messages | Busy (`Busy`, triangle), Try again; install, update, repair |

- Not refusals, on purpose: 1601 (the Windows Installer service could not be reached: a fault, so the failed page), 1640 and 1645 (a remote session's refusal: other advice), 1643, 1644 and 1649 (patch and transform policy: the family ships neither), 1259 (the person declined Windows' compatibility warning) and 1719 (a message number shown by Windows Installer's own dialogs, not a code it returns).
- A removal Windows Installer refuses keeps the failed removal page, with the refusal page's Learn more and no Try again.
- Windows Installer refuses as the package starts, after setup closed the app's open copies. So a refused or busy update or repair offers Open first when the program is there, and its words never say the app is still open.

**A restart Windows still owes.** Two pages, both with only Close:

- Before a job, when files of the app wait for one: "Restart this PC first" (`RestartFirst`, triangle, 350 `ERROR_FAIL_NOACTION_REBOOT`). A removal is never held up.
- After an install, an update or a repair, when that restart would take files away: restart, then install again (`FilesLost`, Problem, 3017 `ERROR_FAIL_REBOOT_REQUIRED`). Never "Restart this PC to finish".

**Options** are what a person may decide before a first install: a check the app makes on its own, opening at sign-in, a desktop shortcut. A single one stands on the page itself, centred under the line, with no link. Opening a link of setup's row does not scroll the page: it stays at its top, so no line is cut there, and the scroll bar says there is more. Two or more are closed until the person opens the Options link, and then stand under the row of links, with the facts still on show, as ordinary tick boxes lined up on their left, each with its words and at most one short line under them. What may be turned off is ticked unless they turned it off; what may be added is not ticked. A choice of install folder is never offered. An update or a repair shows none of it and keeps what is there. A choice is saved only when the job ended well, and when setup cannot save it, or cannot start the app to save it, the last page says where to set it. A quiet or passive run shows nothing and changes nothing.

**What a removal takes.** Everything the app put on the PC, whether it starts from the app or from Windows' Apps list, and it says so first. Two things in people's own profiles stay, on purpose:

- Where a person's windows were (§5), unless that person starts the removal with their own rights, or a second setup (below) runs with them: a process with administrator or system rights that deletes inside a folder a person can change could be led to delete something else.
- The choices the app kept for an account that is not signed in at the time (`docs/decisions.md`, 15 Dec 2026).

**What a removal may take too** has one tick box on the Remove page:

- Something the app made that lives without it (Chappa'ai's bridge): ticked, there only while the thing is, with one short line under its words that says what follows and changes with the tick ("It cannot be brought back." / "Your bridge stays and keeps running."). Learn more says once more that it does not come back.
- A person's history or settings (MALP): not ticked. Setup deletes them itself with that person's own rights once the removal has worked, and the last page says what went and what stayed. A removal without a window keeps them, and decides nothing else that cannot be undone.

**A removal with administrator rights shows no such box for history or settings.** Once it has worked, setup starts once more with the person's own rights and asks in a window of its own: "Delete your history and settings too?". Keep is the blue button, and Enter, Esc and Close all keep. Delete is the quiet-danger button, and the page says that it cannot be undone. When something could not be deleted, the page says so and offers Try again. One window at a time: the removal's closes when the question is on the screen. When nobody could be asked, its last page says that history and settings stay.

## 11. Voice

- **Who reads it:** a beginner. Every fix is a button; never tell a person to start a service, open a file, edit a setting by hand or run a command.
- **Say what, not why.** One statement per window, then at most one short line (aim for eight words) that says what to do or what happens next. Reasons, history and detail go behind a closed "Learn more" or an info glyph. One exception: a question that asks a person to agree to something (remove, delete, replace, take a risk) states on its line every fact they must know before agreeing, whole, even past eight words (`ConfirmCopy`); its window's word budget still holds.
- **Word budgets:** each window has a hard budget of words on show, tested (`WordBudgetTests` in Puddle Jumper, `WordBudget` in MALP; Chappa'ai and Window of Opportunity get their own). Consent facts are never cut to meet a budget.
- **No jargon:** broker, bridge (except in Chappa'ai, or where a fact is only about bridges), NAT, proxy, service, host, daemon, registry, port forwarding. In Chappa'ai say "bridge" for the bridge it sets up, "relay" for any other, and "Port forwarding" only as the router's own name for it.
- **Honest:** every sentence is true to the code; nothing claims what has not been checked.
- **Names:** Puddle Jumper, Chappa'ai, MALP, Window of Opportunity, SGC Labs. No other product's name or imagery. Every app that runs Tor software says it is not made by the Tor Project.
- **Mechanics:** sentence case. Buttons are verbs naming what they do ("Start sharing", "Stop sharing", "Remove Puddle Jumper…"), with an ellipsis on one that asks something first: a question, or where to save a file ("Save a log file…"). One that only opens a window has none ("Settings", "About"), and a sentence that names a button leaves the ellipsis out. A line about what is happening now ends in an ellipsis ("Checking this PC…", "Installing files…"; the shared progress and setup windows add it), and an outcome in a full stop. Numbers as figures; dates as "1 Dec"; no exclamation marks; no "please"; no "oops".
- **Documentation** (README, release notes, help pages) uses the same voice, the same names and pictures from the gallery or the real app, never mock-ups passed off as real.

## 12. Accessibility, DPI and states

- **DPI:** correct at 100, 125, 150, 175, 200 and 225% scaling and at 225% text size; per-monitor DPI aware; no bitmap scaled up; tray maps per size.
- **Themes:** light, dark and high contrast (any Windows contrast theme) followed live. A theme chosen in Settings shows at once in every open window, and the one before comes back when Settings is closed without saving (`ThemeTrial`).
- **High contrast has shapes, not colour:** every window has a 2 px edge in `WindowText` (`Brand.WindowEdge`; none in light and dark). A button that removes something has a second 1 px line inside its edge (`Brand.DangerInset`). A control that is off, including a Learn more header and an info glyph, is drawn in `GrayText`, and nothing lights when the pointer passes over it.
- **A number that cannot be used is said at the number:** the sentence that says what is wrong stands directly under its box's row (`FieldProblem`: a state mark at its problem level, then the words in `Brand.Style.Text.FieldError`), the box gets a heavier edge in the danger colour (a 2 px edge in `WindowText` in high contrast), and the window's main button stays off until it is mended. Never a message at the foot of the window.
- **Keyboard:** every action by keyboard; focus starts on the safe choice. Where a page changes what the buttons do under the keyboard (setup), Enter and Space press nothing for half a second. In every window a key held down presses once: what the press opens is not pressed by the same hold.
- **Screen reader:** a state change is announced once, politely; errors in a read-only, assertive live text box. A window that already knows its state says it once as it opens. The statement of a window under another waits until that one has closed.
- **Access keys** (Alt and a letter): on the action of a question window, its label's first letter, and on a tray menu's entries, each letter once in a menu. None on Cancel, Close or OK, which have Esc and Enter, and none in a main window, where Tab reaches everything in a few presses. In a question the letter alone does nothing.
- **States every window designs for.** A state without a designed screen is a bug.
  - Checking (`Checking`): the dark ring and no shape beside the words, in setup an empty bar under them, still, and words ending in an ellipsis, on show and told to a screen reader; never a spinner. In a list of several states, such as ports, a line that is being checked has an open ring, still, in the place of its shape (`StateMark.Checking`), which never stands beside a statement.
  - Empty: what it is and the one action to start.
  - Working, paused and warning.
  - Problem: what is wrong in one line and a button that fixes it, or says what to do.
  - Offline and no permission.
- **Pictures for review:** every UI change comes with gallery or real-window pictures in light, dark and high contrast, at 100% and 150% (and 225% text for text-heavy windows), before it is called done.

## 13. Where the family falls short today

Checked against the code on 25 Dec 2026. None is accepted as the standard, but where it says so. A mended row is taken out.

| Where | Gap |
|---|---|
| Windows' own title bar on Windows 10 | A window that keeps it (§5) has a bar a shade apart from the page or the band: `BrandTitleBar` can colour it only from Windows 11 (build 22000) |
| `Border` | 1.23–1.41:1, for decoration only. It must never become the edge of anything a person uses |
| The setup window's headings | It runs on the .NET Framework 4.8 that Windows has built in, so setup carries no .NET. WPF there has no heading levels, so Narrator cannot move from heading to heading (§12). Every other name, role and announcement is as in the apps. Accepted on 9 Dec 2026 (`docs/decisions.md`) |
| A PC without .NET Framework 4.8 (Windows 10 LTSC 1607 and 1809 may lack it) | No setup window. An install, update or repair changes nothing and ends with 1654. A run with the window asks in Windows' own message, No first, whether to open Microsoft's 4.8 page; a quiet or passive run shows nothing; a removal goes on without the window. Accepted on 10 Dec 2026. The message, and 1654 with nothing changed, were seen on Windows 10 1607; not tried on 1809 |
| Puddle Jumper's tray card, and its tooltip on Windows 10 | Under a warning they show the state without its reason (§8). The main window has it |
| MALP and Chappa'ai, not released yet | Their windows are still being built, and not every one has the family's title bar (§5). Chappa'ai has no word budget tests and no page like Puddle Jumper's design document: both are due before its first release |

## 14. How work is checked against this

1. Build with the family's controls and tokens only.
2. Render the gallery and the real windows (`PJ_DESIGN_OUT` in Puddle Jumper; the same for each app) in light, dark, high contrast, 100% and 150%.
3. For a public release, run the independent audit: `tools/Invoke-AgyAudit.ps1` (prompt: `docs/audit/agy-audit-prompt.md`).
4. Fix every BLOCKER and MAJOR before the work is called done; a finding that is disputed is written up with both sides for the maintainer.
