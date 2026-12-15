<!-- SPDX-License-Identifier: GPL-3.0-or-later
     Copyright (C) 2026 SGC Labs contributors -->

# A display typeface for the family: proposal

For the Product Owner to decide (asked for on 9 Dec 2026, with the ring motif, `DESIGN_SYSTEM.md` §1.1).

**Decided 9 Dec 2026: not adopted.** The three were drawn in Puddle Jumper's real main window beside Segoe UI Variable, and the difference was too small to be worth a bundled font (`docs/decisions.md`). §3 stands: Segoe UI Variable only. All three fonts do have tabular figures (`tnum` in each file's GSUB feature list, checked 9 Dec 2026), should the question come back.

## What it would be used for

Only the few words that carry the brand, never body text:

- `Hero`, the one statement of a window;
- `Numeric`, the figures in the tiles;
- the app's name in the band, and the installer's statement.

Everything else stays Segoe UI Variable, which follows Windows' text rendering, Text size and every language Windows has.

## Candidates

All three are under the SIL Open Font License 1.1, which lets a font be bundled in a GPL program, embedded and given away. The licence's text goes into `THIRD-PARTY-NOTICES.md`, and the font may not be sold on its own. None of the three declares a Reserved Font Name, so a subset (only the characters the apps use) may keep the font's name. Checked against each font's `OFL.txt` in google/fonts, 9 Dec 2026.

| Font | Character | Static Semibold file | Upstream |
|---|---|---|---|
| **Sora** | geometric and wide, crisp at large sizes; precise without looking like a film prop | `Sora-SemiBold.ttf`, 91,276 bytes | sora-xor/sora-font |
| **Geist** | a Swiss grotesque, very even, quiet; the most "instrument" of the three | `Geist-SemiBold.ttf`, 127,872 bytes | vercel/geist-font (updated Nov 2026) |
| **Space Grotesk** | a grotesque with technical quirks from its monospaced parent; the most character | no Semibold upstream: Medium 116,664 or Bold 116,056 bytes | floriankarsten/space-grotesk (last change Mar 2023) |

Sizes are each upstream repository's own files, read through the GitHub API. Variable versions exist (Sora 111 KB, Geist 169 KB, Space Grotesk 137 KB). Microsoft's documentation describes variable fonts for DirectWrite, but not for WPF's own text stack, so a static Semibold is proposed: one file, no doubt about the weight drawn.

Left out on purpose: Exo 2, Saira, Rajdhani, Orbitron and Chakra Petch. Each reads as "science fiction" by itself, which §1.1 rules out ("nothing cheesy").

## Cost

- **Size:** one file of 91 to 128 KB in `Sgc.Shell`, so in each app's program and installer. A subset to the characters the apps use would be smaller; its size has not been measured yet.
- **Work:** a `Brand.Font.Display` token in `Sgc.Shell` used by three styles, the licence in the notices, and the gallery and audit pictures again. About half a day with tests and pictures.
- **Risks:** text in a language the font lacks falls back to Segoe UI inside a heading. The three cover Latin, but not every script Windows has. Tabular figures for `Numeric` still have to be checked in the chosen font's own feature list before adoption.

## Recommendation

**Sora**, with Geist as the quieter alternative. Sora is the smallest of the three and has a real Semibold upstream. Its wide, even forms give the hero line and the figures a made-for-this look next to the ring, without leaning on sci-fi clichés. Geist is the safer, more neutral choice if Sora reads as too wide in the pictures.

Before deciding, the three can be compared in the real windows: the hero, the tiles and the band, in light, dark and high contrast. That needs the three Semibold files downloaded from the repositories above, which waits for the Product Owner's yes.
