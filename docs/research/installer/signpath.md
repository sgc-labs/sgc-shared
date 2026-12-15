<!-- SPDX-License-Identifier: GPL-3.0-or-later
     Copyright (C) 2026 SGC Labs contributors -->

# Will SignPath Foundation sign Puddle Jumper? (research, 2026-12-08)

No contact made with SignPath. Public sources only. UNVERIFIED = could not confirm.

## Verdict
- Installer structure (Burn stub, MSI, Go, .NET): LIKELY ACCEPTED by the written rules. Terms explicitly allow unsigned upstream binaries inside signed installers. NSIS and Inno stub installers are signed by SignPath Foundation projects today.
- Burn detach/reattach: UNCLEAR. No SignPath doc or approved project found that does it. Technically it is just two sequential pe-file signing requests, so low risk, but unproven.
- Project reputation: BIGGEST RISK. github.com/sgc-labs/PuddleJumper created 2026-12-04, 0 stars, 0 forks, 1 release (gh api). Many public reports of SignPath declining "too new / not visible enough".
- sgc-snowflake.exe: second risk. Terms say sign only binaries built from your own source; Tor's code is not ours.
Overall: UNCLEAR now (leaning refusal on reputation, not on installer design). Ask SignPath before building anything.

## 1. Rules (source: https://signpath.org/terms , source file https://github.com/SignPath/fdn-website/blob/main/docs/terms.md ; page says Code of Conduct is still "Draft")
Free OSS conditions:
- No malware/PUPs; OSI licence with no commercial dual-licensing for all components (GPL-3.0 ok; WiX is MS-RL, OSI-listed).
- No proprietary component; actively maintained.
- "The project must already be released in the form that should be signed." (so ship an unsigned 0.9.x first)
- Functionality described on download page.
Foundation-certificate extras:
- Own projects/binaries only: "The team must only sign software artifacts built from their own source code"; team must maintain all source and build scripts.
- Upstream: "You may include unsigned binaries of upstream OSS projects, e.g. DLL files, in your signed packages, e.g. MSI installers." They ask for max signing coverage and reserve the right to require all included files signed in future. Config note: upstream binaries "must not be signed using your subscription, but may be included in signed packages and installers".
- Modified upstream build may be signed only if: upstream publishes signed builds, visible GitHub-style fork, release branches based on usually-signed upstream branches, all review obligations met.
- No hacking tools (tools that identify/exploit vulnerabilities or circumvent the runtime environment's security). Snowflake is censorship circumvention, not an exploit tool; low risk but mention in application.
- Privacy: software that transfers user data to systems not specified by the user needs privacy policy shown at install plus opt-out. Snowflake relays other people's traffic: disclose plainly.
- System changes need warnings; uninstall must exist.
- MFA for everyone on SignPath and repo; roles Author / Reviewer / Approver; each signing request approved by an Approver. One-person teams exist (e.g. DisplayMagician policy: one person in all roles).
- Code signing policy on home page and download/release pages using the words "Code signing policy"; text "Free code signing provided by SignPath.io, certificate by SignPath Foundation"; roles list; privacy statement.
- Artifact config: product name = project name and product version identical across builds, enforced via file metadata restrictions.
- "Binary artifacts must be built from source code in a verifiable way." "Every release needs manual approval for signing." Build scripts and CI config count as source and need review.
- "Initial verification covers project reputation and control" and "we require a certain verifiable reputation" (executables). Acceptance at SignPath's discretion.
Other docs:
- Application is a HubSpot form at https://signpath.org/apply (no criteria listed there). Timing not published.
- Artifact config reference lists pe-file, msi-file (composite: can hold nested pe-file), zip-file, directory, etc.; NO element for NSIS, Inno or Burn (https://docs.signpath.io/artifact-configuration/reference , /syntax). Burn bundle is handled as plain pe-file.
- SignPath Windows knowledge base mentions MSI/setup.exe but nothing on WiX/Burn: https://signpath.io/knowledge-base/windows-platform
- GitHub action requires GitHub-hosted runners (per Bonsai issue, secondhand): https://github.com/bonsai-rx/bonsai/issues/2641
- Size/count limits: none found (UNVERIFIED).
- Approval time anecdotes only: receipt reply ~10 days, decision ~1 month, declined (https://zenn.dev/shm_7ec/articles/signpath-oss-code-signing?locale=en); another guide says "a few days" (https://rubentalstra.github.io/Trial-Submission-Studio/development/windows-signing.html, secondhand).

## 2. Precedents (all listed on https://signpath.org/projects ; open each project page for its policy link)
(a) WiX MSI:
- Fibratus (Go + WiX 5 MSI, SignPath action on the MSI). https://signpath.org/projects/fibratus ; workflow https://github.com/rabbitstack/fibratus/blob/master/.github/workflows/release.yml ; asset https://github.com/rabbitstack/fibratus/releases/latest (fibratus-3.1.1-amd64.msi). Covers (a)+(d).
- Open-Shell (WiX MSIs signed, then own C++ setup.exe bootstrapper wrapping them, signed). https://signpath.org/projects/open-shell ; workflow https://github.com/Open-Shell/Open-Shell-Menu/blob/master/.github/workflows/build.yml (3 stages: binaries, MSIs, OpenShellSetup*.exe). Closest to plan B "own setup.exe".
- Also listed with MSIs (not opened): Mumble, pandoc, Git Extensions, Transmission.
(b) WiX Burn bundle: NO confirmed SignPath-Foundation-approved project found.
- DisplayMagician (GPL-3.0, 789 stars): policy file says free signing by SignPath Foundation; workflow signs MSI then WiX bundle via SignPath; but workflow says "after SignPath has issued the production certificate" (test cert stage) and it is not on the projects list. Bundle README: local flow does detach/sign/reattach; CI "signs the final bundle". Weak/in-progress precedent. https://github.com/terrymacdonald/DisplayMagician/blob/main/CODE_SIGNING_POLICY.md , .../.github/workflows/signpath-production-release.yml
- Bonsai (bonsai-rx) planned SignPath plus Burn, checklist item "confirm Burn bundle handling", provider outcome not stated. https://github.com/bonsai-rx/bonsai/issues/2641
- Burn detach/sign/reattach with non-SignPath signers: glazewm (Azure), PowerToys, usque-app (self-signed), cinnabar (PFX). Proves the flow works with any signer.
(c) Third-party stub installers (the same "prebuilt upstream exe" question):
- Rainmeter: NSIS installer Rainmeter-4.5.28.exe signed via SignPath ('exe' artifact config). https://signpath.org/projects/rainmeter ; https://github.com/rainmeter/rainmeter/blob/master/.github/workflows/build-signpath.yml ; asset https://github.com/rainmeter/rainmeter/releases/latest
- smartmontools: NSIS installer smartmontools-7.5.win32-setup.exe; NSIS wiki points to its SignPath workflow (NSIS and uninstaller signed). https://signpath.org/projects/smartmontools ; https://nsis.sourceforge.io/Signing_an_Uninstaller_externally ; asset https://github.com/smartmontools/smartmontools/releases/tag/RELEASE_7_5
- Servy: Inno Setup installer servy-11.1-x64-installer.exe signed via SignPath after six .NET exes signed. https://signpath.org/projects/servy ; https://github.com/aelassas/Servy/blob/main/.github/workflows/publish.yml ; asset https://github.com/aelassas/Servy/releases/latest. (2132 stars, repo created 2025-08.)
- LittleBigMouse: documents Inno installer signed via SignPath Foundation (application pending/approved: UNVERIFIED). https://raw.githubusercontent.com/mgth/LittleBigMouse/master/SIGNING.md
(d) Go: Fibratus (above); Spicetify (go build, zips): https://signpath.org/projects/spicetify , https://github.com/spicetify/cli/releases/latest. Also listed: gopher64, frpmgr, hfs? (not opened).
(e) .NET single-file: Bloxstrap (dotnet publish PublishSingleFile, Bloxstrap bootstrapper) https://signpath.org/projects/bloxtrap ; workflow https://github.com/bloxstraplabs/bloxstrap/blob/main/.github/workflows/ci-release.yml ; asset https://github.com/bloxstraplabs/bloxstrap/releases/latest. Servy also .NET.
Sizes of these approved projects: 1.5k-9.5k stars (gh api) - none tiny.

## 3. SignPath statements on Burn / upstream binaries
- Nothing found specific to WiX Burn, detach/reattach, Velopack, Electron or NSIS stubs in SignPath docs, issues or forums (searched docs.signpath.io, GitHub, web). Only the terms text above.
- WiX side (how it must be signed): https://docs.firegiant.com/wix/tools/signing/ (source https://github.com/firegiant/docs/blob/main/src/content/docs/wix/tools/signing.md): engine signed separately so repair/uninstall UAC shows a publisher; whole bundle signed so embedded packages can be verified. Commands: wix burn detach / reattach.
- Fit with SignPath: each step is a plain pe-file, so per release you need these sequential requests, each manually approved: (1) our exes/DLLs (or deep-sign via msi-file), (2) MSI, (3) engine.exe, (4) final setup.exe. Builds must come from the GitHub-hosted CI artifact each time. Whether SignPath lets later requests auto-approve: UNVERIFIED (Approver would click ~3-4 times per release).
- Unknown: burn stub VERSIONINFO ProductName. SignPath requires product name = project name on every signed file; if the stub keeps "WiX" metadata the engine request would fail the restriction. UNVERIFIED; test with a build (Properties/sigcheck) before applying.
- Layout risk: signing the final bundle only (DisplayMagician style) leaves the cached engine unsigned (UAC "unknown publisher" on repair/uninstall).

## 4. Plan B and risk-removal
- Azure Artifact Signing (ex Trusted Signing): https://learn.microsoft.com/en-us/azure/artifact-signing/quickstart (updated 2026-11-20): Public Trust for ORGANISATIONS in US, Canada, EU, UK, Australia, NZ, Japan, S. Korea, Singapore, Switzerland, Norway, Israel; "Individual developers must be located in the United States or Canada". So an INDIVIDUAL elsewhere is NOT eligible; an organisation in a listed country is. Whether a sole trader counts as "organization or DBA": UNVERIFIED (form wants legal business entity, business identifier, domain email, website). Validation 1-30 business days. Price: Basic ~US$9.99/month, 5,000 signatures (third-party sources; Microsoft pricing page did not render the figure: https://azure.microsoft.com/en-us/pricing/details/artifact-signing/). Setup pain: https://www.williamjbowman.com/blog/2026/11/19/so-you-want-to-sign-up-for-azure-artifact-signing-formerly-trusted-signing/ . Works with any CI and with Burn detach/reattach; no upstream-stub rules; own name on the certificate; SmartScreen reputation under own name.
- Certum Open Source Code Signing in the cloud (SimplySign): €49 shown on https://shop.certum.eu/open-source-code-signing-on-simplysign.html (other Certum listings: electronic code €69, with reader €359 gross). Individuals accepted, subject prefixed "Open Source Developer", key in cloud HSM (FIPS 140-2 L3), RSA 3072, 5,000 signatures/month; validity capped ~1 year (Certum said max 459 days from 2026-02-27, secondhand). CI is awkward: no official headless flow; community tools use TOTP seed (e.g. https://docs.rs/ssign) - treat the seed as a long-lived secret. Works with Burn flow. Verification of address/ID documents required.
- Other OV/EV vendors (SSL.com eSigner, DigiCert KeyLocker): exist, cloud HSM, prices not checked (UNVERIFIED).
- Options that avoid the SignPath stub question entirely:
  1. Replace the Burn bundle with our own setup.exe (our WPF, our code, signed as pe-file) that installs the signed MSI - exactly the Open-Shell layout. Everything signed is built from our source; Burn stub never signed. Cost: lose Burn chaining/repair UI; need our own ARP/uninstall handling (MSI keeps the ARP entry).
  2. Build burn from source in CI (https://github.com/wixtoolset/wix/tree/main/src/burn, MS-RL): possible, but it is still upstream code we do not maintain, so the "built from own source" clause is not obviously satisfied (fork clause would apply); how to make wix.exe use a custom stub: UNVERIFIED. Not recommended; policy already tolerates unsigned upstream binaries in installers.
  3. Ship the MSI only plus setup.exe later.
- sgc-snowflake.exe: do not submit it as a signed artifact (not our source; Tor upstream is on GitLab, not a GitHub fork; whether Tor publishes signed Windows builds: UNVERIFIED). Include it unsigned inside the signed MSI (explicitly allowed) and list it in the policy as a third-party component. Remaining risk: SignPath may later demand signed files; some AV/SmartScreen friction on that one exe.

## 5. Question to send SignPath (for owner approval; NOT sent)
Subject: Pre-application question: WiX installer with an unsigned upstream stub

Hello,
We are planning to apply for SignPath Foundation signing for Puddle Jumper (https://github.com/sgc-labs/PuddleJumper, GPL-3.0-or-later, built on GitHub Actions) and would like to check two points before we build our release pipeline.
1. Our installer is a WiX v7 Burn bundle (setup.exe) around our MSI. The bundle uses WiX's prebuilt, unsigned Burn engine stub (MS-RL, from the WiX NuGet package) with our own bootstrapper application and WiX's signed mbanative.dll. WiX requires signing in two steps (wix burn detach, sign the engine, wix burn reattach, sign the bundle). Does the Foundation accept signing both the detached engine and the final bundle as two pe-file requests, given your terms allow unsigned upstream binaries inside installers? Any metadata restriction issue if the stub's own version info is overwritten by our bundle's product name?
2. Our MSI also contains Tor's Snowflake proxy, built by our CI from Tor's unmodified Go source (plus our own Go launcher and .NET apps). We plan to include the Snowflake exe unsigned and sign only binaries from our own source. Is that the correct reading of your terms?
Separately: the project is new (public since December 2026, first pre-release only). Is there any minimum visibility you expect, and should we wait before applying?
Thank you.
(sender: owner; no personal data beyond what the repo already shows)

What they will need from us (from terms and approved projects):
- Public repo, OSI licence, README and download page describing the app; at least one public release in the form to be signed (unsigned pre-release OK).
- "Code signing policy" page/section on home page and release pages with the required attribution line, team roles (Author/Reviewer/Approver names), privacy statement (Snowflake relay disclosure; install-time notice and opt-out).
- MFA on GitHub and SignPath for every team member; reviews of build scripts/CI.
- GitHub-hosted runner CI that uploads an artifact and calls signpath/github-action-submit-signing-request; artifact configurations with metadata restrictions (product name, constant product version); release-signing policy with manual approval.
- Evidence of reputation: stars/downloads, third-party mentions/reviews, user discussions (this is what declined projects lacked).
- Contact email; third-party component list (Tor Snowflake, WiX Burn stub, mbanative.dll).
Decline reports for reference: https://github.com/Arsarneq/docent/issues/72 , https://github.com/smares/encspect/pull/119 , EasyTab's pull request 64 , https://github.com/Nyxaliths/kovrel/pull/4 (all secondhand paraphrases; SignPath's own wording not published).

## Fact-check (2026-12-08, adversarial pass)
CONFIRMED (opened and read today)
- https://signpath.org/terms quotes: "You may include unsigned binaries of upstream OSS projects, e.g. DLL files, in your signed packages, e.g. MSI installers"; "must already be released in the form that should be signed"; "must only sign software artifacts built from their own source code"; "we require a certain verifiable reputation" (executables; libraries exempt); "Every release needs manual approval for signing"; fork clause ("visibly uses a fork ... GitHub's fork feature"). Page shows no date/changelog, only says code of conduct is still draft. No policy change visible.
- https://signpath.org/projects lists Fibratus, Open-Shell, Rainmeter, Smartmontools, Servy, Bloxstrap, Spicetify, Mumble, pandoc, Git Extensions, Transmission, hfs, frpmgr, Gopher64.
- Open-Shell workflow: SignPath action signs MSIs (config 'Installers') then separately signs the setup exe (skip-decompress). Servy workflow: six .NET exes each signed then Inno installer signed via SignPath. Both confirmed.
- Azure quote confirmed verbatim (updated 2026-11-20): public trust for orgs in AU etc.; "Individual developers must be located in the United States or Canada". Also: org validation needs legal business entity, business identifier, domain email; validation 1-30 business days. Individual path needs billing account type Individual.
- Decline evidence: Arsarneq/docent#72 (author comment 4 Jun 2026: not a quality judgment; lacks external verification/traction: adoption, independent references, articles, sustained activity; reapply when recognised; author's paraphrase). smares/encspect#119 (22 Oct 2026: declined, "needs an established community first"; paraphrase).
- Bonsai #2641: Burn handling only an unchecked item; provider not stated (closed via PR #2651). Report claim correct.
WRONG / CORRECTED
- "Approved precedents have 1.5k-9.5k stars": Spicetify has ~25.8k. Actual: smartmontools 1.5k, Servy 2.1k, Fibratus 2.6k, Bloxstrap 3.3k, Rainmeter 6.2k, Open-Shell 9.5k, Spicetify 25.8k. Point stands: none tiny.
- DisplayMagician: CODE_SIGNING_POLICY.md URL returned 404 (file listing shows it at repo root, branch/path differs); not on the projects page (confirmed). Repo is 789 stars, created 2020. Remains a weak, unconfirmed precedent.
UNVERIFIABLE (still)
- Any SignPath statement on Burn detach/reattach or the stub's ProductName; approval times and later auto-approval; size limits; EasyTab#64 and kovrel#4 not reopened; Certum/SSL.com/DigiCert prices; sole trader eligibility at Azure; Basic price US$9.99.
- Web search found no 2025-2026 SignPath policy change, refusal wave or contrary announcement (search returned only unrelated results); absence is not proof.
CORRECTED VERDICT: UNCLEAR, unchanged. Installer design is probably fine (Open-Shell: MSIs then own setup exe; Servy/Rainmeter/smartmontools: stub installers). Biggest risk is reputation: a 4-day-old 0-star repo matches the pattern in docent#72 and encspect#119. Unproven only for Burn. Do not build the Burn flow on the assumption of acceptance; either use own setup.exe (Open-Shell layout) or ask SignPath first, and expect to wait for visible traction before applying.
