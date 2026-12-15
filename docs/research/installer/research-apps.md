<!-- SPDX-License-Identifier: GPL-3.0-or-later
     Copyright (C) 2026 SGC Labs contributors -->

# Code signing among small and solo open-source Windows apps (surveyed 8 Dec 2026)

Method: I used web search and page fetches only and downloaded no files. I tried to verify each app from its own site or repo. Where a project page was silent I say UNVERIFIED and give what the search turned up instead. Third-party scan sites (VirusTotal-style pages) are labelled as such.

## A. SignPath Foundation is the biggest pattern

- The SignPath Foundation project directory lists **332 projects** (https://signpath.org/projects). Among them are Ditto, flameshot, Git Extensions, Pandoc, Vim, VSCodium, Mumble, Playnite, Rainmeter, Open-Shell, Tera Term, Transmission, NVDA, DB Browser for SQLite, Pinta, OpenRCT2, Espanso, Geany, Mudlet, OrcaSlicer, Heroic, ImHex, sabnzbd, NZBGet, TurboWarp, Starship, Floorp, PicView and GHelper.
- **Publisher name:** The certificate is issued to SignPath Foundation, so users see "SignPath Foundation", not the author. The terms say "The code signing certificate is issued to SignPath Foundation" (https://signpath.org/terms).
- **Eligibility:** The terms require an OSI-approved licence with no commercial dual-licensing, no malware or PUPs, active maintenance and a released version. They also require multi-factor authentication, defined signing roles and a published code signing policy (https://signpath.org/terms).
- **SmartScreen:** The terms and the projects page do not mention SmartScreen (https://signpath.org/terms, https://signpath.org/projects).
- Individual projects confirmed on their own pages:
  - **Ditto:** README says "Free code signing on Windows binaries provided by SignPath.io, certificate by SignPath Foundation" (https://github.com/sabrogden/Ditto). No SmartScreen or AV statement.
  - **flameshot:** Same wording. It also says "Code signing is currently a manual process so not every patch release will be signed" (https://github.com/flameshot-org/flameshot).
  - **Git Extensions:** The README only thanks SignPath.io for the free signing and SignPath Foundation for the certificate. It has no formal policy and no publisher name (https://github.com/gitextensions/gitextensions).
  - **Pandoc:** Signed through SignPath.io with a SignPath Foundation certificate. The signing roles are held by its two maintainers (https://pandoc.org/code-signing-policy.html).
  - **Others (HyperHDR, Lyrion):** Their policy pages also name SignPath Foundation (https://raw.githubusercontent.com/awawa-dev/HyperHDR/HEAD/CODE_SIGNING_POLICY.md, https://lyrion.org/signing-policy/).
- Microsoft's own docs mention SignPath Foundation as the free option for open source (https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/code-signing-options).

## B. Per-app table (non-SignPath unless noted)

| App | Signed? | Publisher the user sees | How | SmartScreen / AV statement |
|---|---|---|---|---|
| Notepad++ | Yes since v8.8.7 (Dec 2025). 8.8.2 was unsigned. 8.8.3 used a self-signed CA. | Name not stated on the page. The maintainer registered a non-profit under the project name. | GlobalSign certificate | The page about the unsigned 8.8.2 release cites many AV false positives. The maintainer says commercial CAs treat the project as "invisible to their gatekeeping standards". https://www.notepad-plus-plus.org/news/v883-self-signed-certificate, https://www.notepad-plus-plus.org/news/v887-released |
| KeePass | Yes (Authenticode) | "Open Source Developer, Dominik Reichl" (the author's own name) | Individual certificate. Third-party scan shows a Certum timestamp (UNVERIFIED as to issuing CA). | FAQ: SmartScreen warns on new versions until enough users install them, so wait a few days. No whitelist exists. https://keepass.info/help/kb/faq.html |
| WinSCP | Yes | UNVERIFIED (not stated in what I found) | Own certificate. CA UNVERIFIED. | In 2019 a renewed certificate reset SmartScreen reputation. The team shipped the stable release with the old certificate and told users to click "More info > Run anyway". https://winscp.net/tracker/1812 |
| Rufus | Yes | "Akeo Consulting", the author's one-man company | Company certificate. Sectigo EV chain per third-party scan reports. | FAQ explains how to check "Verified publisher: Akeo Consulting" and calls Akeo a one-man spare-time operation. https://github.com/pbatard/rufus/wiki/FAQ |
| Greenshot | Yes in 2017. Signed releases lapsed, then "able to create signed releases again" in 2025. | 2017: "Open Source developer, Robin Krom". 2025: not stated. | 2017: paid renewal. 2025: UNVERIFIED. | 2025 post says Windows signing is "much more complicated than it was just a few years ago". Continuous builds are unsigned. https://getgreenshot.org/2017/09/12/1210-september-release/, https://getgreenshot.org/2025/05/20/working-towards-greenshot-1-3/ |
| FileZilla | Yes per third-party scans | "Tim Kosse" (the author's own name) | Sectigo chain per third-party scans. Earlier DigiCert. | UNVERIFIED (no official statement found). https://www.freefixer.com/library/publisher/Tim%20Kosse/ |
| OnionShare | Yes | UNVERIFIED | HARICA-trusted key on a USB smart card, per the lead maintainer's blog. Earlier Certum "open source" certificate. | Docs say the Windows and macOS binaries carry OS signatures. https://micahflee.com/what-goes-into-making-an-onionshare-release-part-3/, https://docs.onionshare.org/2.4/en/install.html |
| AutoHotkey | Own self-signed certificate (used for uiAccess, installed into the Trusted Root store) | n/a | Self-signed. A repo issue about the root-store placement was closed 5 Apr 2026. | README says AV hits are "likely false positives". Whether the installer is also CA-signed is UNVERIFIED. https://github.com/AutoHotkey/AutoHotkeyUX/issues/27, https://github.com/AutoHotkey/AutoHotkey |
| voidtools Everything | Yes | "voidtools PTY LTD" per a forum report | Own company certificate. An earlier certificate was reported compromised and replaced. | See the forum threads at https://voidtools.com/forum/viewtopic.php?p=75359 and https://voidtools.com/forum/viewtopic.php?p=75499. |
| Ventoy | Appears unsigned (third-party scan: "Unsigned, no code signature"). UNVERIFIED from the project. | none | none | Maintainer says every release gets false-positive reports. https://github.com/ventoy/Ventoy/issues/3536 |
| qBittorrent | PGP signatures on installers and tarballs (README). Authenticode status UNVERIFIED. | UNVERIFIED | PGP key | https://github.com/qbittorrent/qBittorrent |
| Ditto, flameshot, Git Extensions, Pandoc | See section A | SignPath Foundation | SignPath | See section A |
| 7-Zip | UNVERIFIED. A 2022 bug report says its binaries are unsigned, but third-party scan pages disagree. | UNVERIFIED | UNVERIFIED | FAQ says nothing on signing. https://www.7-zip.org/faq.html, https://sourceforge.net/p/sevenzip/bugs/2325/ |
| ShareX, HandBrake, ImageGlass, EarTrumpet, Lively Wallpaper, Files, WinMerge | UNVERIFIED. The READMEs, wikis and docs I fetched say nothing about signing. | UNVERIFIED | UNVERIFIED | ImageGlass warns "Download ImageGlass only from its official sources". Files and Lively list Microsoft Store distribution. EarTrumpet lists Store auto-update. https://github.com/d2phap/ImageGlass, https://github.com/files-community/Files, https://github.com/rocksdanister/lively, https://github.com/File-New-Project/EarTrumpet |

## C. Patterns with counts

I covered 11 apps or projects from the brief individually (rows with a named outcome), plus the SignPath list of 332. Counts below use only what I could confirm.

- **SignPath Foundation: 332 projects listed**, a clear majority route for open-source projects that sign in Windows. 4 were confirmed on the project's own page (Ditto, flameshot, Git Extensions, Pandoc).
- **Individual's or one-man company's name on a commercial certificate: 4.**
  - KeePass (own name).
  - Rufus (Akeo Consulting).
  - FileZilla (Tim Kosse, per third-party scans).
  - Greenshot (2017: Robin Krom).
- **Small incorporated entity or non-profit: 2.** voidtools PTY LTD and Notepad++ (GlobalSign, non-profit registered under the project name).
- **HARICA-trusted key on a hardware token: 1.** OnionShare.
- **Self-signed: 1.** AutoHotkey, for uiAccess. Notepad++ also used a self-signed CA for one release (8.8.3).
- **Unsigned or PGP-only: 2.** Ventoy (per a third-party scan, UNVERIFIED) and qBittorrent (PGP seen, Authenticode UNVERIFIED).
- **UNVERIFIED: 8.** ShareX, HandBrake, ImageGlass, EarTrumpet, Lively Wallpaper, Files, WinMerge and 7-Zip.
- **Azure Trusted/Artifact Signing:** I found no confirmed use by any app in this list. Microsoft restricts public-trust certificates to organizations in the USA, Canada, EU and UK and to individuals in the USA and Canada (https://learn.microsoft.com/en-us/answers/questions/5855805/artifact-signing-account-with-public-trust-certifi). I saw reports of SmartScreen warnings on Trusted Signing binaries from about April 2026, which are anecdotal (https://learn.microsoft.com/en-us/answers/questions/5855708/trusted-signing-regression-in-smartscreen-reputati).
- **Not enough to say:** I could not find how many of the "own name" signers use Certum.

## D. SmartScreen themes

- KeePass says warnings are normal for new versions and clear as more people install them (https://keepass.info/help/kb/faq.html).
- WinSCP found that a renewed certificate starts with no reputation (https://winscp.net/tracker/1812).
- Microsoft says EV certificates no longer bypass SmartScreen (https://learn.microsoft.com/windows/apps/package-and-deploy/smartscreen-reputation).
- Several others report warnings despite signing (Blender https://projects.blender.org/blender/blender/issues/120326, ScummVM https://bugs.scummvm.org/ticket/15617).
- Notepad++ names AV false positives, not SmartScreen, as its reason for adding a certificate.

## E. Unconfirmed items

- Whether 7-Zip, ShareX, HandBrake, ImageGlass, EarTrumpet, Lively, Files and WinMerge sign their Windows binaries.
- The CA behind WinSCP, KeePass and FileZilla.
- The exact publisher string on Notepad++ and OnionShare.
- Whether any survey app uses Azure Trusted/Artifact Signing.

Next step if needed: run `Get-AuthenticodeSignature` on each installer in an isolated VM to settle these.