<!-- SPDX-License-Identifier: GPL-3.0-or-later
     Copyright (C) 2026 SGC Labs contributors -->

# SignPath Foundation and free OSS signing, research as of 8 Dec 2026

## 1. SignPath Foundation acceptance criteria (primary: https://signpath.org/terms)
The terms page is marked "draft". Exact wording, as returned by fetch (the fetch tool paraphrases, so confirm wording in a browser before quoting):
- "The project must not contain malware or potentially unwanted programs."
- "The project must use an OSI-approved Open Source license without commercial dual-licensing for all components."
- "The project may not contain any proprietary, non open-source component." System libraries are excepted.
- "The project must be actively maintained."
- "The project must already be released in the form that should be signed." No 1.0 is required (see PaperRoute-Tracker below).
- Functionality must be described on the download page or app store entry.
- **Reputation and maturity:** "we require a certain verifiable reputation". It applies to executable programs, "Not for developer libraries/components/packages though." Also: "we cannot sign binaries based on source code that nobody knows." The Foundation "performs initial verification of project reputation and control" and does not repeat it.
- **No numeric thresholds** (age, stars, users) appear on the terms page.
- A snippet from the search index (https://about.signpath.io/product/open-source, which I could not fetch directly) adds:
  - The signing team must also own the source repo and development.
  - All team members need MFA.
  - Signed releases must link to a specific source commit.
  - Every release needs manual approval before signing (also on the terms page).
- Applicant eligibility (individuals, countries, sanctions) is **not stated** on https://signpath.org/terms. The apply page (https://signpath.org/apply) carries no criteria or review time.

## 2. Accepted-projects list
- https://signpath.org/projects lists about 332 projects. This is a count by the fetch tool and may be off by a few. The page shows no criteria.
- The list includes what look like new or niche projects, judged from descriptions only: Lemonade SDK, Tokensave, Token Monitor, Orca agent ide, OpenAkita, Vibepollo, promptx-desktop, better-ccflare, DeepSeek-Reasonix, next-ai-draw-io, shob, OpenPets.
- I did not verify the age or size of any of them, or whether any is one-person: UNVERIFIED.

## 3. Reported approval times and refusals (all third-party, anecdotal)
- Dictus (getdictus/dictus-desktop#38, https://github.com/getdictus/dictus-desktop/issues/38):
  - Submitted 2026-08-16, no reply by 2026-09-10, decision 2026-10-07 (about 7.5 weeks).
  - Declined: the program requires "established public visibility". The issue lists community adoption, external articles or discussions, and institutional backing.
  - Reapplication is welcome.
  - The applicant met the licence and no-telemetry criteria (MIT).
- PaperRoute-Tracker#216 (https://github.com/JUhalt/PaperRoute-Tracker/issues/216): the issue reports a decline on 31 Oct 2026, the day after submission, and says SignPath looks for adoption signals (stars/forks/contributors, external references, institutional backing, sustained activity). It also says SignPath promised a reply "within a few business days".
- Skrog (https://github.com/wslkit/skrog/pull/357): declined for lacking an established user base. Reapply as visibility grows. No dates given.
- EasyTab (its pull request 64 on GitHub): declined as "too new and not visible enough yet". No timing given.
- Jesse-Archive (https://github.com/jesseaims/Jesse-Archive/pull/55): title says "not approved for now". I did not read the body.
- A game project's blog (https://www.blocksbeyondthestars.com/en/post/free-code-signing-for-open-source-our-signpath-application) says review is manual, "typically 1-2 weeks", and was still pending when written. It gives no source for the 1-2 weeks.
- sqlitebrowser (https://sqlitebrowser.org/blog/signing-windows-executables-our-journey-with-signpath) waited "a few weeks" for GitHub Actions integration access, which was a private beta at the time. Its date is not checked and may be old.
- Summary: no official review time exists. Observed decisions range from 1 day to about 7.5 weeks. Every refusal I found cited visibility or reputation, none cited licence or technical grounds. I did not find any case of an approved brand-new project.

## 4. Publisher name shown
- The terms page says "This means that SignPath Foundation is the publisher of the OSS project" and requires a "certificate by SignPath Foundation" notice (https://signpath.org/terms). It adds that "a code signing certificate must always be issued to a legal entity".
- Dictus's issue states the Windows dialogs show "SignPath Foundation" and treats that as a trade-off (https://github.com/getdictus/dictus-desktop/issues/38).
- FreeFixer says the certificate is issued via the SSL.com Code Signing Intermediate CA RSA R1 and shows "Verified publisher" in UAC (https://www.freefixer.com/library/publisher/SignPath%20Foundation). This is a third-party aggregator, so treat it as secondary.
- **Can the project's own name appear as publisher?** No. The certificate subject is the Foundation's legal entity. The only project-name hook is that the terms require the product name metadata in the file's version resource to be set to "your project's name" (https://signpath.org/terms). So File Properties > Details > Product name can show the project's name, but the publisher in the UAC prompt and the Digital Signatures tab is SignPath Foundation. I found no SignPath statement offering any other route. I did not inspect an actual signed binary, so the exact O= and CN= values are UNVERIFIED.
- Microsoft's FAQ states the general rule that CA/B Forum rules require the CN to be the validated legal entity name (https://learn.microsoft.com/en-us/azure/artifact-signing/faq). That is why an unincorporated project cannot be the publisher.

## 5. Other free signing for open source
- **Microsoft Artifact Signing** (formerly Trusted Signing). It is not free or open-source-specific; it needs a paid Azure subscription (https://learn.microsoft.com/en-us/azure/artifact-signing/faq). Price: not confirmed, see https://azure.microsoft.com/pricing/details/artifact-signing/ (UNVERIFIED).
  - Public Trust certificates are open only to organizations in the US, Canada, EU, UK, Australia, New Zealand, Japan, South Korea, Singapore, Switzerland, Norway and Israel. "Individual developers must be located in the United States or Canada." (https://learn.microsoft.com/en-us/azure/artifact-signing/quickstart)
  - **An individual outside the US and Canada can therefore use it only through a legal entity in an eligible organization country.**
  - The certificate shows the validated legal name. No custom CN or O is allowed (FAQ above).
  - Identity validation takes 1 to 30 business days (quickstart page).
- **Open Source Collective, Software Freedom Conservancy, NLnet, OSUOSL:** I searched twice and found no evidence that any of them provides code signing certificates or a signing service. Treat this as UNVERIFIED. I did not fetch their sites, so a direct check of each is still needed.
  - These hosts could in principle be a legal entity, but no source I found says a CA would issue a certificate to a project through them.
- **Certum open-source certificate:** one blog suggests it is no longer free (UNVERIFIED, from a search snippet only).
- Paid fallback seen in search results: individual-validation certificates from HARICA from about €59/year (https://www.harica.gr/en/code-signing). Price unchecked (UNVERIFIED).
- Microsoft's own overview of options: https://learn.microsoft.com/windows/apps/package-and-deploy/code-signing-options (not read in full).

## Gaps and cautions
- SignPath's own apply page and about.signpath.io pages gave no review time and no applicant-country rule. I found nothing saying non-US individuals are excluded or accepted: UNVERIFIED.
- All refusal and timing evidence is anecdotal and from self-reported repos.
- Fetch summaries are model-paraphrased. Re-read https://signpath.org/terms directly before relying on exact quotes.