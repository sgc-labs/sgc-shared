<!-- SPDX-License-Identifier: GPL-3.0-or-later
     Copyright (C) 2026 SGC Labs contributors -->

# Code signing research (read 2026-12-08)

## Bottom line
- Azure Artifact Signing: organisations in a list of countries eligible; INDIVIDUALS only US/Canada. The project has no registered legal entity, and an individual outside those countries can use it only through one (UNVERIFIED whether a sole trader counts). Basic ~US$9.99/mo.
- SignPath Foundation (free): best fit, but needs verifiable project reputation (a 2026 applicant was rejected after ~1.5 months for lack of third-party mentions), manual approval per release, published unsigned release first. Cert is issued to SignPath Foundation.
- Certum Open Source (EUR 49, personal name "Open Source Developer") = fallback; cloud (SimplySign) needs mobile-app codes, so CI use UNVERIFIED/awkward.
- Burn bundle order: build -> wix burn detach -> sign engine -> wix burn reattach -> sign bundle. Sign every exe/dll we build + MSI + bundle.
- Signing does not bypass SmartScreen; reputation builds with downloads. Smart App Control blocks unsigned files without positive reputation; only certs from trusted providers count.

## Sources
- https://signpath.org/terms (2026-12-08)
- https://learn.microsoft.com/en-us/azure/artifact-signing/quickstart (updated 2026-11-20)
- https://learn.microsoft.com/en-us/azure/artifact-signing/faq (updated 2026-11-20)
- https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/code-signing-options (updated 2026-11-10; note: this page is older than the quickstart, which is more specific)
- https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/smartscreen-reputation (2026-08-17)
- https://learn.microsoft.com/en-us/windows/apps/develop/smart-app-control/code-signing-for-smart-app-control (2026-09-28)
- https://docs.signpath.io/trusted-build-systems/github ; https://docs.signpath.io/artifact-configuration/syntax ; https://docs.signpath.io/build-system-integration
- https://docs.firegiant.com/wix/tools/signing/
- https://shop.certum.eu/open-source-code-signing-on-simplysign.html
- https://zenn.dev/shm_7ec/articles/signpath-oss-code-signing?locale=en (rejection story, Feb-Mar 2026)
- https://signpath.io/knowledge-base/windows-platform

## Details
### SignPath Foundation
- OSI licence, no proprietary parts, no commercial dual licence; actively maintained; already released in the form to be signed; own project and binaries; MFA for all team members; roles author/reviewer/approver; code-signing policy page on project home with "Free code signing provided by SignPath.io, certificate by SignPath Foundation"; product name/version metadata enforced; every release manually approved.
- Executables need "a certain verifiable reputation" (libraries exempt). Third-party: unsigned upstream binaries MAY be included in signed packages; upstream OSS binaries must not be signed under our subscription. Docs suggest <authenticode-verify/> for already-signed third-party files (burn.exe is unsigned upstream, mbanative.dll FireGiant-signed). Whether burn.exe counts as an "upstream binary" that must stay unsigned vs our bundle engine (which is our bundle's own build output from WiX) is UNVERIFIED: ask SignPath in the application.
- GitHub: trusted build system "GitHub.com", actions/upload-artifact v4 then signpath/github-action-submit-signing-request@v3; GitHub-hosted runners required for OSS; artifact is a zip (root <zip-file>) unless archive:false.
- Supported: <msi-file> deep signing, <pe-file> authenticode-sign. Burn bundle / engine detach NOT documented: UNVERIFIED. Likely approach: two signing requests (engine, then bundle) as pe-file. Must confirm.
- Timeline: no official SLA. One reported case: apply mid-Feb 2026, receipt ~10 days, query week later, decision ~1 month later (rejected for lack of third-party mentions). Plan 1-2 months.
- Cert is issued to SignPath Foundation (publisher shown = SignPath Foundation). OV-level; renewal resets reputation (SignPath KB).

### Azure Artifact Signing
- Public Trust orgs: US, Canada, EU, UK, Australia, NZ, Japan, S.Korea, Singapore, Switzerland, Norway, Israel. Individuals: US/Canada only (quickstart, 2026-11-20).
- Org validation: legal business name, website, email on org-owned domain, business identifier, 1-30 business days. Cannot use trading name; CN/O = legal entity.
- Price: Basic US$9.99/mo, 5,000 sigs; Premium $99.99/mo, 100,000 sigs; overage $0.005 (from product page via search; pricing table shows placeholders). Billing starts when account created, not prorated. Needs paid Azure subscription (no free/trial).
- Certs are short-lived, key never given; timestamp http://timestamp.acs.microsoft.com; signs anything SignTool supports (so MSI, Burn engine, bundle). GitHub Actions supported. Regions: not every Azure region yet; not a blocker for signing.
- No EV, no instant SmartScreen trust.

### Others
- Certum Open Source: EUR 49 per cert (shop page 2026-12-08), personal name, SimplySign cloud, 5,000 sigs/month cap; max validity 459 days from 2026-02-27 (shop page, secondary). Needs mobile-app access codes: CI automation UNVERIFIED.
- Commercial OV USD 150-300/yr, HSM required since June 2023; EV no longer bypasses SmartScreen.
- Microsoft Store MSIX: free signing, no SmartScreen; not our model (MSI/Burn).

### Burn signing
1. wix build bundle -> bundle.exe
2. wix burn detach bundle.exe -engine burnengine.exe
3. sign burnengine.exe (lets UAC on repair/uninstall show publisher)
4. wix burn reattach bundle.exe -engine burnengine.exe -o signed\bundle.exe
5. sign bundle.exe
- Cabinets inside MSIs in bundle need not be signed separately (bundle manifest hashes). Docs don't mention timestamps: always timestamp (RFC3161) so signature outlives cert. Sign BA exe/dlls and all payloads BEFORE building MSI/bundle; do not modify after signing.
- Sign: app exe, helper, Go launcher, sgc-snowflake.exe, BA exe + our dlls, MSI, engine, bundle. Do not sign Tor/third-party; keep FireGiant-signed mbanative.dll as is.

### Smart App Control
- Blocks unsigned files without positive reputation; only certs from trusted providers (Microsoft Trusted Root Program) count; signature checks apply to all executables, not just downloads. Artifact Signing is "the preferred way". SignPath Foundation OV cert chaining: SAC behaviour UNVERIFIED, test on a SAC-on VM.

## Recommendation and order
1. Now: make binaries signable (consistent product name/version, no post-sign modification); build in GitHub Actions on hosted runners; add Code signing policy page + privacy statement; MFA on accounts.
2. Publish unsigned 0.9.0 (SignPath needs a release already out). Gather third-party mentions.
3. Apply to SignPath Foundation after 0.9.0 (~Dec 2026/Jan 2027); ask in application about Burn engine detach flow and burn.exe/mbanative.dll. Allow 1-2 months.
4. In parallel decide whether to create a registered legal entity (the project has none); if yes, Artifact Signing (US$9.99/mo, 1-30 business days validation) is the strongest fallback and could even replace SignPath. The individual path is closed outside the US and Canada.
5. Fallback 3: Certum Open Source EUR 49 signed from a local machine for 1.0.0.
6. Build the signing pipeline for Burn (detach/sign/reattach/sign) and test with a self-signed cert on VM first. Aim for signed 0.9.4 per plan; if approval slips, ship 0.9.4 unsigned and sign at 1.0.0.
7. Expect SmartScreen warnings on first downloads even when signed; reputation accumulates per publisher identity; switching certs resets.
