<!-- SPDX-License-Identifier: GPL-3.0-or-later
     Copyright (C) 2026 SGC Labs contributors -->

# Antivirus false positives, SmartScreen, Smart App Control, enterprise blocking

Read 8 Dec 2026. Every claim has a URL; "UNVERIFIED" marks what I could not confirm from a primary source.
Read-only on the repos. Nothing uploaded anywhere.

## 1. Bottom line

1. The Velopack stub problem is endemic, not ours. Velopack issue #1201 (opened and closed 1 Dec 2026) reports 32-34 of ~70 engines flagging the stub in two releases; the maintainer's answer to the earlier #703 (14 Jul 2025) was "nothing we can do to control anti-virus software": sign, and submit every binary. Dropping Velopack removes the 10-engine problem for good.
2. Signing is the single measure that matters most, and it must cover EVERY executable file we ship or that an installer drops (installer, Burn engine, BA, MSI, custom-action DLLs, app, helper, launcher, sgc-snowflake.exe). Smart App Control (SAC) evaluates every loaded binary, not only the downloaded one.
3. Unsigned = hard block on Windows 11 with SAC on and no cloud verdict. SAC has no "Run anyway" and no per-app bypass. SmartScreen only warns. So unsigned 0.9.0 will be unusable for anyone with SAC enforcing; this is a documented, certain consequence, and release notes must say so.
4. EV certificates no longer give instant SmartScreen reputation. Reputation builds from downloads (Microsoft: "several weeks and hundreds of clean installs from a wide audience"). So signing starts the clock; the clock should start at the first signed 0.9.x, not at 1.0.0.
5. Biggest unknown: which signing route is open to the project. Artifact Signing: individuals US/Canada only; organisations in more countries are listed. SignPath Foundation: free, but wants build-from-our-own-source, public repo, and is manual-approval. See section 6.
6. Do not add a new language to fix the Go launcher flags (4 ML engines). Sign it first, report it, and only re-evaluate after signing.

## 2. What each platform does (verified)

### 2.1 SmartScreen
- Two signals: publisher reputation and file-hash reputation. Even signed, a new binary may warn until hash or certificate accumulates reputation. Unsigned files start from zero for every new version. Source: https://learn.microsoft.com/windows/apps/package-and-deploy/smartscreen-reputation (page updated 17 Aug 2026, read 8 Dec 2026).
- Same page: "EV certificates no longer bypass SmartScreen ... Paying a premium for EV solely to avoid SmartScreen warnings is no longer justified." No manual submission for consumer reputation; "no exact threshold, but it can take several weeks and hundreds of clean installs". Enterprise admins may submit files via the WDSI portal.
- Eric Law (Microsoft) best practices, 15 Nov 2024, updated 24 Sep 2026: https://textslashplain.com/2024/11/15/best-practices-for-smartscreen-apprep/ . Key lines: sign everything with one certificate; keep the same Subject on renewal; sign MSI too; SmartScreen checks only the entry-point file but SAC evaluates other loaded code; avoid ECC signing; stub installers keep reputation for years because they rarely change; defender certificate Allow indicators do not bypass AppRep (as of Sep 2026); do not sign anything PUA-like or the certificate can go negative.
- A new key does not inherit the old reputation (community answer, unofficial): https://learn.microsoft.com/en-us/answers/questions/5857071/how-can-a-small-software-publisher-build-smartscre (Apr 2026; one publisher saw the warning persist 4+ months after an OV renewal with 0 AV hits). Treat as anecdote.

### 2.2 Smart App Control
- How: cloud verdict first; if not confident, the app must have a valid signature from a CA in the Microsoft Trusted Root Program. Unsigned, no verdict = blocked. https://learn.microsoft.com/windows/apps/develop/smart-app-control/overview (updated 6 Oct 2026) and https://support.microsoft.com/en-us/topic/what-is-smart-app-control-285ea03d-fa88-4d56-882e-6698afdb7003 (no per-app bypass stated in Microsoft's FAQ).
- Modes: Evaluation then On or Off; evaluation silently turns itself off for developers/corporate-like use. Microsoft's support page now says SAC can be enabled without a clean install; Microsoft's developer testing page says Off/On via Settings is one-way unless in Evaluation. The two pages disagree; UNVERIFIED which is current. https://learn.microsoft.com/windows/apps/develop/smart-app-control/test-your-app-with-smart-app-control
- Signing page (updated 28 Sep 2026): SAC "supports both RSA and ECC" certificates; Artifact Signing is "the preferred way". A community answer says RSA only; Eric Law says avoid ECC. Use RSA. https://learn.microsoft.com/en-us/windows/apps/develop/smart-app-control/code-signing-for-smart-app-control
- Every binary counts. Microsoft's test page: test "all of your app's install and uninstall binaries". Event IDs 3076 (evaluation/audit) and 3077 (enforcement) in Microsoft-Windows-CodeIntegrity/Operational name the blocked file; there is no install-level log.
- Microsoft ships a "no ISG" audit policy (SmartAppControlAuditNoISG.bin, https://aka.ms/sacauditpolicies) that ignores cloud reputation, so only correctly signed files pass. This is the way to prove our signing coverage before release, in the VM, without needing reputation.
- Real cases (all show the "one unsigned file" failure):
  - WinFsp (2023-2026): EV-signed installer still blocked; unsigned installer-only CustomActions DLL was the suspect; fix signed it in v2.2 (maintainer message 19 Nov 2026, not yet confirmed by users). https://github.com/winfsp/winfsp/issues/527
  - SatisfactoryModManager: signed installer, unsigned app exe inside, blocked. https://github.com/satisfactorymodding/SatisfactoryModManager/issues/370
  - Askwell #929 (5 Oct 2026): unsigned installer hard-blocked, "An Application Control policy has blocked this file", no Run anyway; events 3033/3077/3118. https://github.com/Rumeasiyan/askwell/issues/929 . Also states SAC is on by default after the evaluation period on a clean Windows 11 (the issue's claim, not Microsoft's).
  - Microsoft Q&A 27 Feb 2026: RSA-4096 signed exes/DLLs still blocked on many machines; a vendor answer says new/low-distribution software stays blocked until reputation; unresolved. https://learn.microsoft.com/en-us/answers/questions/5791210/application-signed-and-blocked-by-smart-app-contro
  - Microsoft Q&A 30 Nov 2026: Inno installer, app and installer signed with Artifact Signing, still blocked on "<Setup>.tmp"; cause unresolved (AI answer guesses an unsigned extracted file). https://learn.microsoft.com/en-us/answers/questions/6086348/trusted-signing-validly-signed-installer-blocked-b
  Conclusion: Microsoft's docs say a valid trusted signature suffices; field reports show it is not always sufficient in practice. UNVERIFIED which is right for a brand-new publisher. We must test (section 7), not assume.

### 2.3 Defender ASR rule "Block executable files from running unless they meet a prevalence, age, or trusted list criterion"
- GUID 01443614-cd74-433a-b99e-2ecdc07bfc25; blocks .exe/.dll/.scr; needs Defender AV and cloud protection; limited exclusion support; events 1121 (block)/1122 (audit) per a third-party guide. https://learn.microsoft.com/en-us/defender-endpoint/attack-surface-reduction-rules-reference (updated 5 Dec 2026).
- Thresholds (prevalence count, age in hours) are NOT in Microsoft's page. A commonly repeated "1,000 machines / 24 hours" is UNVERIFIED. Rule is off by default; only organisations that turn it on are affected. Signing does not appear as an exemption criterion in the doc (the "trusted list" is Microsoft-managed). So a managed PC with this rule on can block a new unsigned or low-prevalence exe regardless of our work; the admin fix is a path exclusion or an allow indicator by file hash/certificate (Microsoft documents "Allow action for an indicator of compromise", on the ransomware rule's text).
- Also relevant: "Use advanced protection against ransomware" explicitly "blocks files that don't yet have a positive reputation" unless validly signed or prevalent (same page). So a valid signature does help on that rule.

### 2.4 Microsoft false-positive process
- Submit at https://www.microsoft.com/wdsi/filesubmission as "software developer", signed in; no email; track at /wdsi/submissionhistory; statuses Submitted, In progress, Closed; rescan button. https://learn.microsoft.com/en-us/defender-xdr/submission-guide (5 Dec 2026).
- No SLA published. Prioritised: prevalent files, enterprise with SAID. Anecdote: "more than a week". No known-list program: "We don't accept these requests from software developers"; consistent signing "can" quickly add programs to the known list, rarely the certificate to trusted publishers. https://learn.microsoft.com/en-us/defender-xdr/developer-faq
- Microsoft's behaviour criteria (packers are not named; "Evasion software", "Bundling software", "Poor industry reputation: trusted security providers detect this software" are PUA classes). A burst of third-party ML flags can therefore escalate into a Microsoft PUA call. https://learn.microsoft.com/en-us/defender-xdr/criteria
- Vendor forms: Bitdefender https://www.bitdefender.com/submit ("confirmed false alarms are corrected within hours" - vendor's own claim). SentinelOne, CrowdStrike, Elastic, Bkav procedures: not found, UNVERIFIED; VirusTotal contacts page is already referenced in tools/Invoke-VirusTotal.ps1.

## 3. Each file type we would ship

| File | Known pattern | Evidence | Verdict / action |
|---|---|---|---|
| Velopack launcher stub / Update.exe | Generic ML heuristics on the stub; 10/73 on our 0.9.99; 32-34 engines for other users | https://github.com/velopack/velopack/issues/1201 (1 Dec 2026), https://github.com/velopack/velopack/issues/703 (14 Jul 2025); maintainer: nothing we can control, sign and submit | Stop shipping it. Already decided. |
| WiX Burn bundle setup.exe (burn.exe engine + our BA) | No VirusTotal-specific WiX report found. Older reports: Avast/AVG blocking the engine copy Burn runs from %TEMP%\{guid}\.cr\ (WiX 3.11); Trend Micro on RunOnce; remedy was signing incl. engine + vendor allow-listing | https://windows-hexerror.linestarve.com/q/so44435990-wix-v311-burn-bootstrapper-install-failing-due-to-anti-virus-scan , https://github.com/wixtoolset/issues/issues/5482 | Likely lower risk than Velopack's stub (widely used engine) but UNVERIFIED for WiX 7 + a self-contained .NET BA. Must scan the signed RC. burn.exe is unsigned upstream; WiX documents `wix burn detach` / sign engine / `wix burn reattach` / sign bundle: https://docs.firegiant.com/wix/tools/signing/ (page text truncated in my read; commands from search summary, UNVERIFIED in detail). |
| Self-contained single-file .NET WPF exe (compressed) | Our app was clean on VT. Heuristic hits on packed/compressed or AOT .NET happen (Wacatac.B!ml on a zipped .NET 9 AOT binary, Dec 2024) but nothing ties EnableCompressionInSingleFile to detections | https://dylanbeattie.net/2024/12/09/dotnet-9-aot-zip-file-windows-defender-false-positives.html ; our own VT result (Elevated.Helper 1 engine) | Keep. Compression is not proven harmful; run a controlled A/B on the helper only if it keeps a flag after signing. |
| MSI (WiX-built) | Clean for us (Velopack's wrapper MSI). The real danger is unsigned custom-action DLLs under SAC | WinFsp #527 | Sign the MSI. Ship no custom-action DLL, or sign it. Check what the spike's MSI contains. |
| Small Go exe (our launcher) | Go binaries are routinely flagged by ML engines; Go FAQ: "almost always a false positive ... virus scanners ... confused by the structure of Go binaries" | https://go.dev/doc/faq#virus ; golang-nuts: -ldflags "-s -w" correlated with Wacatac.C!ml on one build https://groups.google.com/g/golang-nuts/c/Au1FbtTZzbk ; signing is the most-cited fix (forum anecdotes) | Our launcher: 4 ML flags (Elastic, CrowdStrike, SentinelOne, Bkav). Sign; also test a build without `-s -w` (our snowflake/build.ps1 uses `-ldflags=-s -w -buildid=`). A launcher that scrubs env and ShellExecutes an elevated sibling looks like a loader to ML models: UNVERIFIED but plausible. |
| sgc-snowflake.exe (Go, from Tor source) | 1 engine (Bkav) on 0.9.99 | our VT run | Keep Go (it is Tor's language). Sign if the signer allows it (see 6.2 risk). |

## 4. What reduces flags (design), ranked by evidence

1. Sign every binary, one identity, timestamped, SHA-256, RSA. (Microsoft SmartScreen page; Eric Law; SAC docs.)
2. Fewer distinct unsigned/changing hashes: one stable signed Burn stub and one signed MSI; keep file contents byte-identical across rebuilds where possible (Deterministic is already on; Release.Publish.props). Do not modify files after signing.
3. Complete version info and a stable publisher string on every exe (Go launcher already has a version resource via snowflake/verinfo; confirm the helper/app too). Weak evidence, free.
4. No packers or self-extractors we add ourselves. (Burn itself self-extracts to %TEMP% as designed; that is normal Burn behaviour, and the reason enterprises get the plain MSI.)
5. Avoid bundlers/unwanted-software behaviours (Microsoft criteria): our MSI offers no third-party software.
6. Fewer exes: removing Velopack removes Update.exe plus the stub. Launcher+Helper remain by design (docs/elevated-helper.md: "No smaller fix was found"); do not merge them.
7. Not a measure: avoiding Go for our own code. The only Go we own is a ~1-file launcher; rewriting it in C or Rust adds a language (owner objection) and has no evidence it would lower flags. Revisit only if it still shows flags after signing. UNVERIFIED either way.

## 5. Reputation timing (what to expect)

- Per Microsoft: several weeks and hundreds of clean installs from a wide audience, no threshold published. PJ's audience is small, so assume months for the first certificate.
- Hash reputation resets on each rebuild; certificate reputation carries across versions only if the same identity signs. Renewal with a new key resets it (anecdote above). Keep the signing identity stable; do not change publisher name mid-stream.
- A shared SignPath Foundation certificate might build reputation faster because other projects use it: UNVERIFIED, no source. Equally a co-tenant's PUA could hurt it: UNVERIFIED.
- Enterprise: sign so admins can write publisher rules in AppLocker/WDAC; note a SignPath Foundation publisher rule would allow every SignPath project, so expect file-hash rules. UNVERIFIED how admins react.

## 6. Signing routes

### 6.1 Azure Artifact Signing (Microsoft)
- Public Trust: organisations in US, Canada, EU, UK, Australia, NZ, Japan, South Korea, Singapore, Switzerland, Norway, Israel; INDIVIDUAL developers only US or Canada. Requires a paid Azure subscription (free/trial/sponsored refused); identity validation 1 to 30 business days; no custom CN/O; no EV and none planned; certs are short-lived (3 days for the anti-malware program; for others UNVERIFIED) so timestamping is essential. https://learn.microsoft.com/en-us/azure/artifact-signing/quickstart (updated 20 Nov 2026), https://learn.microsoft.com/azure/artifact-signing/faq (20 Nov 2026).
- Price: Microsoft's SmartScreen page says "Starts at $9.99/month"; the pricing page showed placeholders to me. Basic quota 5,000 signatures/month.
- Fit: an individual outside the US and Canada can use it only through a registered legal entity. Whether a sole trader counts as an "organisation" is UNVERIFIED (a Q&A about a sole trader suggests not). Needs a decision; cost: entity set-up.
- Does not make SmartScreen/SAC instant (FAQ says so).

### 6.2 SignPath Foundation (free)
- Conditions (terms page is marked draft): OSI licence, no proprietary parts; signing team maintains the repo; sign only binaries built from our own source; automated verifiable builds; MFA; manual approval of each release; project already released in the form to be signed; code signing policy text on website; version/product name metadata enforced; "verifiable reputation" for executables. Publisher is SignPath Foundation. https://signpath.org/terms
- Risks for us: (a) sgc-snowflake.exe is built from Tor's source, not ours: may fall outside "our own source"; ask in the application. (b) a repository that is not public is not eligible until it is. (c) Burn engine detach/sign/reattach needs two signing requests in CI; SignPath support for that flow is UNVERIFIED. (d) CI release builds on a private repository use paid Actions minutes. (e) Approval time unknown (UNVERIFIED).
- Plan already in docs/release-plan-puddle-jumper.md "Decided": SignPath, apply after 0.9.0 is out.

### 6.3 Commercial OV certificate
- Works for SAC/SmartScreen the same as OV/EV per Microsoft (no EV advantage). Price, hardware-key rules and delivery for an individual: not researched here; UNVERIFIED.

## 7. Plan

### Before 0.9.0 (unsigned pre-release)
1. Ship only: signed-or-not Burn setup.exe (optional) plus the plain MSI. Keep Velopack out entirely.
2. In the Windows 11 VM: run the SAC audit-NoISG policy (https://aka.ms/sacauditpolicies; test page above) while installing, running, setting up sharing, upgrading and uninstalling; list every 3076 event. That list is the exact "must-sign" inventory, including Burn's extracted .cr files, the BA, mbanative.dll, any custom-action DLL and the uninstall path. Do it now; it costs nothing and is the check that Inno/WinFsp users failed.
3. Run the existing release antivirus step (docs/release-puddle-jumper.md, "Antivirus, every release"): MpCmdRun scans, one VirusTotal run of the RELEASE-CANDIDATE files only (test builds stay off VT), submit to Microsoft as software developer, send per-vendor false-positive reports for each remaining flag (Bitdefender form; others UNVERIFIED).
4. Controlled experiments on the 4 launcher flags, locally by Defender only: with/without `-s -w`, with version info. Only the final candidate goes to VT.
5. Release notes (top of file, plain words): Windows will say the app is unrecognised because it is not yet signed; a PC with Smart App Control turned on will refuse to run it and offers no "Run anyway". Say how to check (Settings, Windows Security, App and browser control, Smart App Control), say the file hashes and that SHA256SUMS and GitHub's attestation prove the file. Do not tell beginners to turn SAC off as the normal route (a security downgrade; Microsoft's docs call turning it off one-way in the Settings UI); offer it only as the tester's own choice. Say business PCs with rules like ASR may block it and that IT can exclude it (docs/for-it-departments.md).
6. Apply to SignPath the day 0.9.0 is published; ask them the three questions in 6.2 (Tor-source binary, Burn bundle flow, approval time). In parallel the owner decides whether to pursue a registered entity for Artifact Signing as a fallback.

### Before 1.0.0
1. Move the first signed build earlier: first 0.9.x after approval, so the certificate has weeks of downloads before the 1.0.0 announcement. (This differs from the current release plan, which signs at 1.0.0.)
2. CI: build on GitHub Actions, sign in this order: Go exes and helper/app exes, BA exe, MSI, `wix burn detach`, sign engine, `wix burn reattach`, sign bundle; verify every file with Get-AuthenticodeSignature and signtool verify /pa /all; the SAC NoISG audit run must show zero events.
3. After signing: submit the signed files to Microsoft as developer (Eric Law: do this before wide use of a new certificate), rescan on VT, report leftover flags.
4. Keep identity, Subject and timestamp authority constant; never re-sign a published release (immutable releases already enforced).
5. winget: submission runs automated binary validation and a SmartScreen check on the URL; unsigned installers are not documented as rejected, but a winget-installed unsigned exe has been blocked by SmartScreen in a report. List only after signed. https://learn.microsoft.com/en-us/windows/package-manager/package/repository (not re-read).

## 8. Versions checked today
- WiX 7.0.1, released 26 Oct 2026 (v7.0.0 on 6 Apr 2026); v7 needs OSMF EULA acceptance. https://github.com/wixtoolset/wix/releases ; BootstrapperApplicationApi 7.0.1 on nuget. We are on latest.
- .NET 11.0.0 released 10 Nov 2026 (STS, support to 14 Nov 2028 per the page; page has inconsistent rows, so UNVERIFIED in detail); .NET 10.0.15 LTS also to 14 Nov 2028. https://dotnet.microsoft.com/en-us/download/dotnet . Repo is on net10.0-windows with SDK pin 10.0.404. Moving to 11 is an owner/lead-programmer choice; for antivirus it only changes host hashes (reputation is certificate-based once signed), so do it once, before the signed pipeline exists, not after.
- Go 1.27.4 is the newest listed on go.dev/dl; repo already pins 1.27.4 (snowflake/build.ps1). Latest.
- Artifact Signing quickstart updated 20 Nov 2026; SAC signing page 28 Sep 2026; SmartScreen page 17 Aug 2026.

## 9. Open questions for the owner / programmer
1. Artifact Signing eligibility for a sole trader: needs a decision (entity).
2. Will SignPath sign sgc-snowflake.exe and a Burn bundle? Ask in the application.
3. Which is true today: can SAC be turned back on without reinstall (Microsoft support page) or is Off one-way (developer page)? Test in the VM.
4. Does a brand-new signed publisher pass SAC enforcement with no reputation? Test with Artifact-Signing-like cert is impossible before we have one; use the NoISG audit policy as the stand-in.
5. Do the ASR prevalence rule thresholds matter for us? Not published; test in the VM with the rule in Block mode on the unsigned and signed builds.
