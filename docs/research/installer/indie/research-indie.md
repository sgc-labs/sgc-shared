<!-- SPDX-License-Identifier: GPL-3.0-or-later
     Copyright (C) 2026 SGC Labs contributors -->

# Code signing among small Windows apps on GitHub (8 Dec 2026)

**Caveat:** This is README and release-note text only. I did not download any release file and did not check any signature. Readme text is a proxy. A README can claim signing that isn't there, or say nothing about signing that is.

## Method
- Search: `gh api -X GET search/repositories -f q="topic:T stars:20..2000 pushed:>2026-01-01 archived:false" -f per_page=100 -f sort=updated`.
  - Topics searched: windows-app, wpf, winforms, system-tray, tray, windows-utility.
  - Result: 516 unique repos.
- Systematic pick: sorted by stars, took every 2nd repo, which gave 258 repos.
- Filter: kept repos whose latest release (`gh api repos/O/R/releases/latest`) has a .exe or .msi asset. That left 85 repos.
- I dropped AntdUI because it is a library, leaving **n = 84**.
  - Stars: 20 to 1,582.
  - Latest releases: nearly all Sep to Dec 2026. Three are older: soundscape (2025-06), AM-Downloader (2023-08), cinemadrape (2017-09).
- Classification: README and latest-release body via `gh api repos/O/R/readme -H "Accept: application/vnd.github.raw"`. I ran keyword scans, then read the matching lines by hand and removed false hits.
- Bias: GitHub's search sort and the topic list favour new, small, tray-style utility apps. Many of these are AI-assisted, Chinese-language or token-usage-monitor apps. Treat the numbers as a snapshot, not a census.

## Results (n = 84, primary category)
| Category | Count | Share |
|---|---|---|
| (a) Says unsigned, or tells users to click "More info > Run anyway", or warns about SmartScreen or antivirus | 33 | 39% |
| (b) Claims signed, with a named signer | 5 | 6% |
| (b-ish) Mentions signing but ambiguous or contradictory | 5 | 6% |
| (d) Says nothing about signing | 41 | 49% |
| (c) Package-manager or Store mention (overlaps the others) | about 17 | about 20% |

**(b) clear:**
- EQBuddy: Azure Artifact Signing, and it says the "unknown publisher" warning may linger.
- AgrusScanner: Azure Trusted Signing under the author's own name. It is also on the Microsoft Store.
- USBAnywhere: SignPath Foundation.
- PerformanceMonitor: SignPath Foundation.
- HaloBattery: has docs/code-signing.md describing a signing pipeline and approver.

**(b-ish):**
- Melos: SignPath policy text, yet it still shows a SmartScreen tip.
- wisp: SignPath policy text, yet it also says "not code-signed".
- TweakHub: SignPath policy text, but "v1.11.0 predates production signing".
- lang-switcher: a certificate the installer creates locally on the user's PC.
- Universal-Intel-WiFi-BT-Updater: self-signed.

**(a) planned SignPath but unsigned today:** PatchLight, ThreadPilot, featherwall, claude-usage-widget, SysManager, MacBookEco. That is 6 of the 33. Several others say the cost is the reason, for example GeoTagNinja ("about £250 per year") and battery-hub.

**(a) examples with the typical wording:**
- NoFocusSteal: "isn't code-signed yet ... More info → Run anyway".
- Pin-It, TaskbarHearts, sony-tray, wisp, qu1ncky/BatteryTray.

**(c) winget, Scoop or Chocolatey:**
- Count by regex, hand-checked only partly (**UNVERIFIED** for a few).
- Examples:
  - XiControl, featherwall, wisp, BatteryTray, InstallerClean, battery-hub: winget.
  - ThreadPilot: winget plus Chocolatey.
  - BatteryTray: also Scoop.
  - Cinny: Scoop link.
- Microsoft Store:
  - AgrusScanner.
  - SQLBI-Whiteboard (MSIX submitted via Partner Center).
  - local-upscale (Store edition mentioned).
  - markleaf (MSIX for the Store).
- One regex hit for `winget install NSIS.NSIS` (fuyue521) was a false positive and is excluded.

Raw data: kept in a scratch folder at the time, not kept here.

## GitHub code-search counts (README.md files)
Command: `gh api -X GET search/code -f q='<query>' -f per_page=1 --jq .total_count`.
- `"Run anyway" SmartScreen filename:README.md`: **29,728**.
- `"not code-signed" filename:README.md`: **10,464**.
- `SignPath filename:README.md`: **3,512**.
- `"Code signing policy" SignPath filename:README.md`: **1,656**.

Ratio: "Run anyway" and SmartScreen outnumber SignPath about 8.5 to 1. These totals are approximate. They count files, so forks, copies and translated READMEs are included. Large and famous repos are included too. **UNVERIFIED** as exact figures.

## What the typical small app does
- About half of these apps (41 of 84) never mention signing. The README just links the .exe.
- About 4 in 10 (33 of 84) openly say it is unsigned and tell users to click "More info > Run anyway". Cost is the usual reason given.
- Only about 6% (5 of 84) clearly claim a real signature. All five use SignPath, Azure Trusted or Artifact Signing, or a similar program, not a paid-for certificate. Four of the five signed ones use SignPath or an Azure signing service.
- Another 6% mention signing in a way that does not hold up. One example is a SignPath policy page next to a "not code-signed" line.
- A growing minority say "SignPath application planned or in progress" (6 of 84). They ship unsigned meanwhile.
- Signing through the Microsoft Store is rare (4 or 5 of 84).
- winget is the common distribution extra, found in about 1 in 5.
- Typical small app: unsigned, and either warns about SmartScreen or says nothing. Signing is the exception.