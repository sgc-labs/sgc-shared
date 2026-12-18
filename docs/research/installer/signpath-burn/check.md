<!-- SPDX-License-Identifier: GPL-3.0-or-later
     Copyright (C) 2026 SGC Labs contributors -->

## Fact-check: SignPath Foundation and a WiX v7 Burn bundle (8 Dec 2026)

### (1) Verdict: no precedent (none confirmed, one partial)
The "none confirmed" claim stands. DisplayMagician, the one partial, is confirmed but weaker than "partial" suggests.

**DisplayMagician (terrymacdonald)**
- Confirmed. `signpath-production-release.yml` builds a WiX bundle (`DisplayMagicianBundle.wixproj`, Bundle.wxs, `DisplayMagicianTheme.xml`) around the signed MSI.
- It then uploads the bundle as one artifact and sends one request with `artifact-configuration-slug: bundle-exe-signing`.
- It has no detach, reattach or insignia step. The MSIX and MSI are signed in separate requests earlier in the same workflow.
- Confirmed. The workflow has never run: it has 0 runs, per `gh api .../runs --jq .total_count`.
- Confirmed. The latest release is v2.7.2.26 (7 Jan 2025), which predates the SignPath workflows.
- The header says the workflow is run "after SignPath has issued the production certificate". So there is no evidence that a signed Burn bundle has ever come out of SignPath.
- The `bundle-exe-signing` artifact configuration lives on the SignPath side. It is not in the repo, and `.signpath` returns 404.
- Whether the engine gets signed is unknown. The bundle is built with a stock theme XML (no custom bootstrapper app), so it does not match our WPF case either.
- Not independently confirmed: the report's "not on signpath.org/projects" claim. I did not re-check it.

**Bonsai** (not SignPath)
- I did not re-fetch Bonsai. I only re-checked the two items below.
- The claim that it uses SSL.com eSigner is taken from the report.
- Reported: it ran the full detach, sign, reattach, sign sequence.

**New finding: 6529-core**
- 6529-Collections/6529-core PR #279 (merged 1 Nov 2026) signs a WiX 5.0.2 Burn bundle with detach, sign engine, reattach, sign whole file.
- It uses AzureSignTool with an Azure Key Vault certificate, not SignPath.
- The PR's stated reason is that Burn runs the install from an elevated copy of its engine, and UAC names that copy's signer. A signed bundle with an unsigned engine shows "Unknown publisher".
- The report said a 6529 issue called SignPath acceptance of such a bundle "still unanswered". That PR has no such text, so treat the quote as unverified.

**Searches**
- `gh search issues --owner SignPath` for "wix" and for "burn" both returned no results.
- A web search found no SignPath statement on Burn.
- GitHub rate limits were fine this run.

### (2) Rules that could block it (quoted from https://signpath.org/terms, re-fetched)
- Unsigned upstream parts are allowed: "You may include unsigned binaries of upstream OSS projects, e.g. DLL files, in your signed packages, e.g. MSI installers."
- That can be tightened: "we reserve the right to require that signed packages only include signed program and library files in the future."
- "All signed binaries must have metadata attributes set and enforced"
- "Set all product name attributes to your project's name."
- "Set all product version attributes to the same value in each build."
- "Binary artifacts must be built from source code in a verifiable way."
- The terms never mention bootstrappers or Burn. They name only MSI installers as the example package.
- The report also cites docs.signpath.io, saying the metadata restrictions are enforced per `pe-file` in the artifact configuration and that the docs have no Burn or WiX element. I did not re-fetch those pages.

Reading: nothing explicitly forbids a Burn bundle. The product-name rule is the likeliest blocker. WiX's prebuilt engine stub carries WiX or FireGiant product-name metadata, and the "all signed binaries" wording would catch it as soon as the engine is signed.

### (3) Risks and how to test or avoid them
1. **Engine stub metadata.** The stub's product name is not ours.
   - Test: open the stub's properties and read its ProductName and Version before applying. Compare with the rule.
   - Avoid: the build can stamp our name and version into the stub's version resource (for example with rcedit or a custom Burn stub build).
   - Check that the stamp does not break the bundle manifest hash.
2. **Unsigned upstream stub.** The terms allow it today, but "in the future" tightening applies. The elevated-copy UAC problem makes the unsigned engine a real user-facing issue, so we want it signed anyway.
3. **Two signing requests.** Signing the engine and then the reattached bundle needs two requests, each with its own artifact configuration, and a hand-off between them in the same workflow.
   - Test: ask SignPath support, or run it in the test policy of our own trial project, before applying for the Foundation certificate.
   - Both steps must run on GitHub-hosted runners that SignPath verifies.
4. **Hash breakage.** WiX issue 9336 (still open) reports signing the whole reattached bundle can break the `WixAttachedContainer` hash. Test this with SignPath's signer on a real bundle, then run the signed file.
5. **No visible success case.** Do a dry run with the test certificate. SignPath's test signing policy exists for this.

### (4) Fallback: our own signed setup.exe wrapping the signed MSI (the Open-Shell layout)
- Confirmed precedent. The Open-Shell `build.yml` builds the MSIs, then uses `signpath/github-action-submit-signing-request@v2` to sign the binaries.
- It then signs the MSI installers, builds `Setup.exe` (`BuildArchives.bat` runs `Setup.sln`; the source is `Src/Setup/Setup.cpp`, a custom C++ bootstrapper rather than WiX Burn), and signs `OpenShellSetup*.exe` in a third SignPath request.
- Open-Shell is a SignPath Foundation project, MIT-licensed.
- Caveat: the layout is a custom C++ stub, so it shows only that a signed wrapper .exe around signed MSIs is accepted.
- Metadata for that layout is under our control. I did not check Open-Shell's artifact configuration.

### Sources
- https://github.com/terrymacdonald/DisplayMagician/blob/HEAD/.github/workflows/signpath-production-release.yml
- https://github.com/6529-Collections/6529-core/pull/279
- https://github.com/Open-Shell/Open-Shell-Menu/blob/HEAD/.github/workflows/build.yml
- https://github.com/Open-Shell/Open-Shell-Menu/blob/HEAD/Src/Setup/BuildArchives.bat
- https://signpath.org/terms
- https://signpath.org/projects/open-shell
- https://github.com/wixtoolset/issues/issues/9336
- https://docs.firegiant.com/wix/tools/signing/

## Local test (8 Dec 2026)
The engine image cut from the spike setup (PuddleJumper-0.9.150-Setup.exe, bytes 0-951807, sections .text to .reloc) carries ProductName "Puddle Jumper", CompanyName "SGC Labs", FileDescription "Puddle Jumper", FileVersion and ProductVersion 0.9.150, LegalCopyright "Copyright (c) SGC Labs. All rights reserved.", InternalName "burn". So WiX stamps the bundle metadata into the engine: the product-name risk in section 3.1 does not apply.
