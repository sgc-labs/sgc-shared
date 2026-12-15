<!-- SPDX-License-Identifier: GPL-3.0-or-later
     Copyright (C) 2026 SGC Labs contributors -->

# Updates after Velopack: research report (read 2026-12-08)

## Recommendation in one paragraph
0.9.0: no in-app updater. Ship the WiX setup .exe and MSI, document "install the newer setup over the old one", keep the "no network connection" claim and its test. 1.0.0: list on winget (this is the update path for people who use it and for companies), and add an OPT-IN "Check for a newer version" button (manual) in About that asks GitHub's public API once per press, shows the version, and opens the release page in the browser. No download or run in the app. 1.1.0 (only if beginners ask for it): the same check also downloads the signed setup and runs it, after Authenticode + publisher + SHA-256 checks. Never a background service. Never a check at start unless the person switched it on.

## Where we are now (local repos, read 2026-12-08)
- docs/packaging-puddle-jumper.md "Updates: absent, on purpose": no update check, no UpdateManager, no source; test NoUpdateCheckIsInTheAppSoTheNoUpdateCheckClaimStaysTrue fails if one is named; app makes no network connection through Velopack. Reasons given: no feed, per-machine update needs admin rights, a connection at start without choice is ruled out by the privacy text (#98).
- docs/for-it-departments.md "Updates": "There is no update check and no automatic update. To update, install the newer MSI over the older one." Sharing program (sgc-snowflake.exe in ProgramData) is NOT replaced by an app upgrade; person presses "Update Snowflake" (#233, deliberate: UAC prompt only after a person's click; "the question people should learn to refuse").
- README: window and tray open a web page only when a button is pressed.
- docs/release-plan: 1.0.0 lists winget; SignPath application after 0.9.0 is out.
- SECURITY.md: until 1.0 only the newest release is supported.
=> The project already decided: no silent network use. Any update feature must be consistent with that.

## The options, checked

### A. winget (winget upgrade)
- Needs a manifest in microsoft/winget-pkgs; automatic PR validation, installer must be silent-capable, install/uninstall for admin and non-admin, "virus free", installer URL HTTPS, direct from publisher (no redirector), versioned. Binary-Validation-Error: if an AV vendor will not clear a detection, "the application can't be added". (https://learn.microsoft.com/windows/package-manager/package/repository, page updated 2026-07-14, read 2026-12-08.)
- winget supports BURN and WIX installer types (https://learn.microsoft.com/en-us/windows/package-manager/winget/ , updated 2026-07-21). Manifest tips: PackageName and Publisher should match the Apps entry; include product code for the best upgrade (manifest page, updated 2026-09-15; manifest schema 1.12.0 named there).
- `winget upgrade` lists upgrades; `--all` upgrades everything; packages with unknown version are skipped unless --include-unknown; pins can block (upgrade page, updated 2026-07-21). No Microsoft-run background auto-update in winget itself; third-party Winget-AutoUpdate exists (Windows Central) - UNVERIFIED details.
- Privacy: no phone-home from our app; Microsoft's client and source do their own traffic.
- Enterprise: winget can be pinned/blocked by admins; companies can use their own deployment (MSI) instead.
- Burn bundle matching: our spike hides the MSI (ARPSYSTEMCOMPONENT) so winget sees one entry (the bundle). That suits winget. Must test `winget upgrade` end to end in the VM at 1.0.0 (the VM's winget 1.6 could not open sources: docs/for-it-departments.md).
- Risk: a flagged binary blocks the listing. Our Go launcher was flagged by 4 ML engines on VirusTotal; fix before 1.0.0 (signing, or rewrite the launcher in C#, or submit false positives). Burn's own burn.exe unsigned upstream (spike).
- Beginner friendliness: low for people who do not know winget; but invisible and free.

### B. In-app "new version available" against GitHub Releases
- GitHub API unauthenticated limit: 60 requests/hour per IP (https://docs.github.com/en/rest/using-the-rest-api/rate-limits-for-the-rest-api, read 2026-12-08). One check per press or per day is far inside it; shared networks (schools, offices, NAT) may share the 60.
- GitHub now computes SHA-256 digests for release assets and exposes them via REST/GraphQL/gh (changelog 2025-06-03; backfill for older assets UNVERIFIED; one issue reports a missing field, so handle absence). 
- Immutable releases: tags and assets cannot be changed after publish; creates a release attestation (https://docs.github.com/en/code-security/supply-chain-security/understanding-your-software-supply-chain/immutable-releases; no GA date given on that page). Turn it on for PJ so a stolen token cannot swap an asset.
- Verify before running: WinVerifyTrust (Authenticode, returns 0 only for trusted; https://learn.microsoft.com/en-us/windows/win32/api/wintrust/nf-wintrust-winverifytrust) PLUS compare the signer name to ours (a valid signature from anyone is not enough) PLUS SHA-256 against the API digest PLUS version greater than installed (blocks downgrade) PLUS copy to a protected folder before checking (avoid check-then-swap).
- Before 1.0.0 builds are unsigned: only hash + attestation checks possible; so do not auto-run anything in 0.9.x.
- Privacy: one GET to api.github.com reveals the person's IP and the app's User-Agent to GitHub. Send no ID, no OS version, no custom headers. Must be disclosed in the privacy text and switched on by the person (SignPath Foundation conditions require a privacy policy and an option to disable if data goes to systems the user did not specify; https://signpath.org/terms, a page marked draft, read 2026-12-08).
- Elevation: running a per-machine setup needs UAC; a user-level app cannot do it silently; that is correct. Do not run an updater service as SYSTEM.

### C. WiX Burn's built-in update feed (Bundle/Update, BA DetectUpdate/SetUpdate)
- Verified in WiX source (github.com/wixtoolset/wix, src/burn/engine, main branch, read 2026-12-08): `Update Location` is read from the bundle manifest (update.cpp); `DetectUpdate` skips if no location; otherwise calls BA OnDetectUpdateBegin (BA may skip), downloads an ATOM feed (DetectAtomFeedUpdate), parses it, and calls BA OnDetectUpdate once per entry with url, size, SHA-512 digest, version, title, content. The BA decides, calls engine SetUpdate(localSource, downloadSource, size, hashType (NONE or SHA512), hash, packageId) which downloads and runs the update bundle in the engine's own flow; with a hash, the payload is checked against it (externalengine.cpp, pseudobundle.cpp). SHA-512 only; the hash comes from the feed itself, so feed integrity = TLS only unless we sign the feed ourselves.
- So it is a real feature in WiX 7 (latest 7.0.1, 26 Oct 2026; https://github.com/wixtoolset/wix/releases). Docs are thin (the FireGiant pages are nav-only for Update; v3 doc says "engine will be able to acquire..." which is outdated). UNVERIFIED: that it is tested/maintained in practice; no reference app found.
- Needs us to host and generate an Atom feed (GitHub Pages or a release asset; GitHub release assets redirect to another host, so the feed URL should be a stable raw/Pages URL) and compute SHA-512 per release in CI.
- Pro: update is a Burn upgrade (same UAC flow, same themed window, Apps entry stays one). Con: feed is another thing to maintain and secure; still unsigned feed; still a network call (same privacy cost as B).
- Equivalent security with B if the BA does its own GitHub API call and then SetUpdate with the SHA-512 it computes from the release's asset. Prefer B for 1.1.0: no feed to host; GitHub is the single source of truth.

### D. Microsoft Store (EXE/MSI submission)
- Individual developer registration is free (Windows Developer Blog 2025-09-10; rollout caveats: legacy flow may still show a fee; read 2026-12-08). Company onboarding fee removal reported 2026-05-07 (not needed).
- EXE/MSI listing: HTTPS versioned package URL (the file must never change), standalone/offline installer, silent install, standard-user install test, malware scan, no bundleware, "dependency on NT services must be disclosed" (we run a service), signing "highly recommended" with a CA in the Microsoft Trusted Root Program, privacy policy URL (https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msi/app-certification-process, updated 2026-08-24).
- Updates: "The Store does not provide these updates automatically or manually to existing users" for EXE/MSI apps; existing users update only through the app's own updater (https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msi/publish-update-to-your-app-on-store). So the Store gives discovery and trust but NOT updates for our packaging. MSIX would get Store updates but is a different packaging (service, ProgramData, helper make it a large rework): not recommended now.
- Verdict: later, for discoverability only; not an update path.

### E. Windows' own "unified app update orchestration" (new)
- Microsoft says it is generally available from the August 2026 non-security update for Windows 11 25H2/24H2/26H1; developers register an update provider with WinRT/PowerShell and supply scan/download/install executables; Settings shows update history and notifications; admin deadlines; MSIX/APPX and custom Win32 supported (https://techcommunity.microsoft.com/blog/windows-itpro-blog/introducing-a-unified-future-for-app-updates-on-windows/4416354, read 2026-12-08). The GitHub docs page it points to was not read (UNVERIFIED API details).
- Windows 11 only, so Windows 10 users (a hard requirement for us) are left out. Needs a registered update provider running our code on a schedule: that is a background network check by definition. Revisit at 1.2+ as an optional Windows 11 path, not now.

### F. Background updater service (Chrome/Firefox maintenance service style)
- Rejected: needs a SYSTEM service or scheduled task running network code, the largest attack surface and AV-flag risk, contradicts "no silent network use". Notepad++ is the lesson (below).

### G. No updater (7-Zip style)
- 7-Zip: no auto update, discussions note manual download only (PC Gamer; SourceForge thread: UNVERIFIED, user-submitted). The cost: people stay on old, vulnerable versions. Acceptable for 0.9.x pre-release (SECURITY.md already says only newest is supported); not for 1.0 of a program that exposes a PC to strangers' traffic.

## What comparable apps do (checked)
- Notepad++ (WinGUp): updater did not verify authenticity; some update traffic was redirected to malicious servers; fixed in 8.8.9 (9 Dec 2025: verify installer signature and certificate, abort on failure; https://notepad-plus-plus.org/news/v889-released) and 8.9.2 (Feb 2026: also verifies the signed XML that holds the update instructions; Dec 27 release dropped a self-signed cert; libcurl.dll dependency removed; https://www.theregister.com/2026/02/18/notepadplusplus_security_update/). Lesson: sign/verify BOTH the instructions and the payload; check signer identity; HTTPS alone is not enough; do not trust redirect targets. Our design (check only the version number from GitHub, open the page; later verify payload hash+signature+publisher) matches.
- Tor Browser: Mozilla-style updater with a signature check on the update file (MAR) and downgrade checks (2014 commit, 2016 mailing list; OLD sources, current behaviour UNVERIFIED). Our users are Tor-adjacent; they expect signed updates.
- KeePassXC: asks on first run whether to check for updates on startup; manual menu item (code search result; default stored value UNVERIFIED). An enterprise discussion notes no central disable. Good model for opt-in; we add a policy.
- Firefox: policies DisableAppUpdate (registry Software\Policies\Mozilla\Firefox\DisableAppUpdate or policies.json) and AppAutoUpdate (https://firefox-admin-docs.mozilla.org/reference/policies/disableappupdate/). Model for our enterprise switch.
- Velopack (what we leave): latest stable 1.2.161 (releases page, 29 Sep; pre-release 1.3.39 on 17 Oct). It would have given delta updates but its stub is what 10 engines flagged.
- Mullvad: publishes detached signatures for installers and a guide to check them (mullvad.net/help/verifying-signatures); whether the app updater verifies is UNVERIFIED.

## Design for the checker (when we build it: 1.0.0 button, 1.1.0 download)
1. Source: https://api.github.com/repos/sgc-labs/PuddleJumper/releases/latest (latest excludes pre-releases; for 0.9.x pre-release builds use the list endpoint). Compare as semantic versions; offer only newer.
2. Request: GET, HTTPS only, TLS 1.2+ system defaults, short timeout, no cookies, User-Agent "PuddleJumper" only, no machine data. Cache the answer; at most once a day even if on. Handle 403/429 quietly ("Could not check. Try again later.").
3. 1.0.0 behaviour: About window button "Check for a newer version"; shows "You have the newest version" or "Version 1.0.1 is ready" with a button that opens the release page in the browser. Nothing downloads. This fits the existing rule (a page opens only on a button).
4. 1.1.0 download path (if wanted): download to %ProgramData%-protected or the user's temp, then check: Authenticode valid (WinVerifyTrust) with revocation; signer subject equals the SignPath Foundation certificate subject we publish; file SHA-256 equals the API digest; version higher; file size sane; then run `PuddleJumper-Setup.exe` normally (UAC question, themed window). Fail closed with a plain message and a link.
5. Settings: "Tell me when a new version is out" OFF by default (matches privacy text), shown on first run? Beginners benefit from ON; owner decision (privacy vs safety). Recommendation: ask once in the setup wizard with plain wording, default Off, because the owner cares about privacy and the app is for a Tor-adjacent audience.
6. Enterprise: registry policy HKLM\Software\Policies\SGC Labs\Puddle Jumper\UpdateCheck (0 = disabled and the button hidden), ADMX/ADML optional, documented in for-it-departments.md; MSI property to preset it at install. Companies already have MSI and winget.
7. Sharing program: unchanged rule (#233): an app update never touches the running sharing program; the "Update Snowflake" button stays. Add: the update check may mention that a newer Snowflake is inside the new version.
8. Tests: replace the NoUpdateCheck test with one that allows exactly one URL host (api.github.com) in exactly one class, so the claim "no connection except on your button/choice" stays true and testable.

## Rollback
- Burn bundle upgrade: a failed update rolls back to the prior version (Windows Installer/Burn transaction); our spike showed in-place upgrade keeps sharing. Test a forced failure (kill during apply, bad payload) in the VM before 1.0.0. Keep the previous setup on the release page; never delete old releases (immutable). Ship an "emergency downgrade" note: Burn blocks downgrades by default, so a bad release is fixed by a higher version number, not by re-publishing.
- Package Cache keeps 145 MB per installed bundle (spike); an update replaces it.

## Risks and fixes
1. No signing before 1.0.0: an in-app downloader cannot verify publisher. Fix: 0.9.x has no download path; 1.0.0 only opens a page.
2. Notepad++-type hijack of a download: fix by signature+publisher+hash and never from a redirect we do not control.
3. GitHub rate limit 60/h/IP on shared networks: one check on press; handle 403 quietly; later authenticated proxy is NOT wanted (privacy).
4. Privacy claim broken: update text, privacy policy (#98) and for-IT doc must change in the same commit; test updated.
5. Windows 10 gets nothing from the new Windows orchestrator: keep our path independent.
6. winget listing blocked by AV detections (Go launcher 4 ML engines): fix before 1.0.0; Microsoft's own process says unresolved false positives reject the package.
7. Burn BA (58 MB) in every setup and the unsigned burn.exe stub: a flagged stub would hit winget and Store checks too; sign what SignPath allows, and scan every CI build on VirusTotal privately (not the test builds, per standing rule).
8. SignPath only signs CI builds of our source: updater and setup must be built in the same CI run so the signed setup is the one whose hash we publish.
9. SignPath Foundation terms page is a draft: re-read at application time.
10. Elevated update while Settings is open: existing "updated while open" flow already handles it.

## Open questions for the owner
- Default for "tell me about updates": Off (privacy) or On (safety)? Recommendation: ask once in setup, default Off.
- Is a manual button enough for 1.0.0, or must it download and run?
- Store listing later for discovery only?

## Sources (all read 2026-12-08)
- https://learn.microsoft.com/windows/package-manager/package/repository
- https://learn.microsoft.com/en-us/windows/package-manager/winget/ and /upgrade and /package/manifest
- https://github.com/wixtoolset/wix (src/burn/engine detect.cpp, update.cpp, externalengine.cpp, pseudobundle.cpp) and /releases
- https://docs.firegiant.com/wix/api/wixtoolsetmbacore/ibootstrapperengine (nav only)
- https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msi/app-certification-process and publish-update-to-your-app-on-store
- https://blogs.windows.com/windowsdeveloper/2025/09/10/free-developer-registration-for-individual-developers-on-microsoft-store/ (via search)
- https://techcommunity.microsoft.com/blog/windows-itpro-blog/introducing-a-unified-future-for-app-updates-on-windows/4416354
- https://notepad-plus-plus.org/news/v889-released ; https://www.theregister.com/2026/02/18/notepadplusplus_security_update/
- https://docs.github.com/en/rest/using-the-rest-api/rate-limits-for-the-rest-api ; immutable releases doc ; https://github.blog/changelog/2025-06-03-releases-now-expose-digests-for-release-assets/ (via search)
- https://signpath.org/terms
- https://learn.microsoft.com/en-us/windows/win32/api/wintrust/nf-wintrust-winverifytrust
- https://firefox-admin-docs.mozilla.org/reference/policies/disableappupdate/ (via search)
- https://github.com/velopack/velopack/releases
