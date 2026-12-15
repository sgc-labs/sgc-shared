<!-- SPDX-License-Identifier: GPL-3.0-or-later
     Copyright (C) 2026 SGC Labs contributors -->

# SignPath Foundation and small projects (checked 8 Dec 2026)

**Short answer:** Yes, it accepts small projects. 68 of 324 listed GitHub repos have under 200 stars. But reputation outside GitHub is reviewed, and young projects are being declined.

## Method
- Project list: `curl https://signpath.org/projects`. It has 332 project slugs. Each page `https://signpath.org/projects/<slug>/` has a Repository link.
- 326 distinct repos were extracted. I took the first non-SignPath github.com link on each page. 9 pages had no GitHub link.
- `gh api repos/O/R` returned data for 324 repos. Two returned 404 (appliedgrg/beratools, shobcoder/shob), probably renamed.
- UNVERIFIED: repo-to-project mapping is a link-scrape. A few pages may link a parent or org repo instead of the app itself.
- Nothing was downloaded.

## Star distribution (n=324)
| Stars | Repos | Share |
|---|---|---|
| under 50 | 16 | 4.9% |
| 50-199 | 52 | 16.0% |
| 200-999 | 98 | 30.2% |
| 1000 and over | 158 | 48.8% |

Median is about 928 stars. Under 200 stars: 68 repos (21%). Under 100 stars: 27 repos.

## Smallest listed repos
Format: stars, repo created, last pushed. The full table was kept in a scratch folder, not here.
- 0: DC-analysis/DC-tools-for-Windows (2024-04, pushed 2026-12-01)
- 1: DCOR-dev/DCOR-Aid (2020-06)
- 1: hyphanet/sign-windows-installer (2024-03)
- 1: radtoolz/RadToolz (2024-12)
- 7: alvinunreal/openpets (created 2026-09-27, about 2.5 months old)
- 7: luomus/bird-identification (2024-11)
- 9: PhysicsResearch/AMIGOpy (2025-06)
- 9: gruepr/gruepr (2022-04)
- 10: DRSchlaubi/tonbrett (2023-05)
- 15: AFM-analysis/PyJibe (2019-02)
- 15: Swyter/openbrf-redux (2023-05)
- 23: lichess-org/broadcaster (2023-12)
- 24: thantthet/keymagic-3 (2025-07)
- 31: Numerlor/Auto_Neutron (2019-06)
- 32: bcorfman/raven-checkers (2015-03)
- 38: AstroImageJ/astroimagej (2020-09)

## Age and stars when signing work started
These dates are the first commit mentioning SignPath, not the approval date.
- Command: `gh api "search/commits?q=repo:O/R+signpath" -H "Accept: application/vnd.github.cloak-preview"`.
- Approval date is UNVERIFIED for all of these.
- **DC-tools-for-Windows:** CI prep 2025-01-08, about 9 months after creation. Stars now: 0.
- **DCOR-Aid:** "ci: prepare for signpath" on 2024-12-16, about 4.5 years after creation. Stars now: 1.
- **hyphanet/sign-windows-installer:** 2024-06-12, 3 months after creation. Stars now: 1. The parent Hyphanet project is long-established, so this is not a lone small project.
- **tonbrett:** 2024-06-25, about 13 months old. Stars now: 10.
- **gruepr:** 2026-02-15, about 3.8 years old. Stars now: 9.
- **AMIGOpy:** SignPath commit 2025-08-19, 2 months after creation. Stars now: 9.
- **keymagic-3:** README link 2025-09-03 and CI 2025-09-07, 2 months after creation. Stars now: 24. This repo is a rewrite and the KeyMagic project is older (UNVERIFIED).
- **luomus/bird-identification:** 2026-06-22, about 19 months old. Stars now: 7.
- **openpets:** repo is under 3 months old and has 7 stars. No SignPath text found in its README or workflows, so signing start is UNVERIFIED. It is on the list: `https://signpath.org/projects/openpets/`.
- **RadToolz:** signing start UNVERIFIED. Only a 2026-07-07 workflow commit was found.

## Public statements from small projects, 2025-2026
Declined:
- **aetherishq/muralis** (4 stars, repo created 2026-07-21). Issue dated 2026-08-06: "rejected (project not well-known enough yet)". https://github.com/aetherishq/muralis/issues/33
- **gankedtv/rewynd** (1 star, created 2026-06-28, applied after beta.3). Comment dated 2026-07-14: they "want to see project popularity (GitHub stars and the like)", or a paid plan. https://github.com/gankedtv/rewynd/issues/137
- **JUhalt/PaperRoute-Tracker** (0 stars, created 2026-08-18). Applied 2026-10-30, declined 2026-10-31. The email, as relayed by the maintainer, asks for community adoption (stars, forks, contributors), external articles, institutional backing and sustained activity, and invites a new application later. https://github.com/JUhalt/PaperRoute-Tracker/issues/216
- **tieo/ruscal** (0 stars, created 2026-04-09). Its docs/SIGNING.md lists "declined — project not popular enough yet" and says to reapply once usage grows. https://raw.githubusercontent.com/tieo/ruscal/master/docs/SIGNING.md
- **Zenn article, published 2026-02-16**, with no star count given. The application was sent in mid-February. About a week later SignPath asked for third-party mentions. About a month after that came a "not approved" answer, with an invitation to reapply after the project grows. The article says repository-only information was judged insufficient. It also says "having many stars alone is not enough" and that meeting the minimum conditions does not guarantee approval. https://zenn.dev/shm_7ec/articles/signpath-oss-code-signing?locale=en

Reputation review, undecided case:
- **Denemo** (GNU mailing list). Around 2026-03-25 SignPath said it found insufficient public references and asked for articles or blog posts. On 2026-04-08 it said Denemo's reputation "looks good" but needed to clarify how the applicant's GitHub repo relates to the official project. (Denemo's developer mailing list archive, message 12066)

Accepted: I found no first-person "we were accepted" post from a small project. The listed projects above are the only evidence. UNVERIFIED.

## Official criteria
https://signpath.org/terms (marked as a draft):
- It sets no numeric star, download or age threshold.
- For executable programs it requires "a certain verifiable reputation" and does not define it. Libraries and components are exempt.
- The project must be actively maintained and already released in the form to be signed. It needs an OSI-approved license with no dual-licensing, and no proprietary components.
- Acceptance is at SignPath's discretion.

## Takeaways
- Listed projects with 0-10 stars exist, but most are older repos or belong to larger known projects such as Hyphanet and DCOR. Examples are DCOR, AstroImageJ and a Lichess tool.
- A repo about 2 months old with 7-9 stars (openpets, AMIGOpy) is listed. That suggests off-GitHub references (papers, forums, articles) matter more than stars.
- Brand-new, near-zero-star apps with only repo evidence were declined in 2026. Muralis, rewynd, PaperRoute and ruscal were all under 3 months old with 0-4 stars.
- A rough guide: the open question is third-party evidence of use, not star count.
- Search noise: many 2026 issues titled "Sign via SignPath Foundation" are plans, not outcomes. They were not counted.