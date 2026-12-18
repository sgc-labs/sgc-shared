<!-- SPDX-License-Identifier: GPL-3.0-or-later
     Copyright (C) 2026 SGC Labs contributors -->

## SignPath + WiX Burn bundle precedents (8 Dec 2026)

**Bottom line: no confirmed precedent found.** One partial (DisplayMagician), one near-miss that is not SignPath (Bonsai).

### Confirmed precedents (production SignPath Foundation cert + Burn bundle + signed engine)
None found.

### Partial
**DisplayMagician (terrymacdonald)**. A WiX 7 Burn bundle (the setup .exe) is submitted to SignPath. It is not a confirmed precedent, because production signing has not visibly run and the engine handling is unknown.
- Bundle project: `Sdk="WixToolset.Sdk/7.0.0"`, `OutputType Bundle`. Source: `gh api -H "Accept: application/vnd.github.raw" repos/terrymacdonald/DisplayMagician/contents/DisplayMagicianBundle/DisplayMagicianBundle.wixproj`. It has a custom theme file (`DisplayMagicianTheme.xml`) and a bundled .NET runtime package.
- Production workflow: `.github/workflows/signpath-production-release.yml` (https://github.com/terrymacdonald/DisplayMagician/blob/HEAD/.github/workflows/signpath-production-release.yml). It runs these steps in order:
  1. Sign the identity MSIX (`package-identity-msix-signing`).
  2. Sign the MSI (`installer-msi-signing`).
  3. Build the WiX bundle around the signed MSI.
  4. Sign the bundle .exe with `signpath/github-action-submit-signing-request@v2` and `artifact-configuration-slug: bundle-exe-signing`.
- That workflow has no `wix burn detach`, `wix burn reattach` or `insignia` step. The same holds for `signpath-test-release.yml`. So the engine is either signed inside SignPath's artifact configuration, or it is not signed separately. The artifact configuration is not in the repo (`.signpath` returns 404), so this is UNVERIFIED. Even if it were visible, SignPath's documented syntax has no Burn or WiX element. I only found `<msi-file>` at https://docs.signpath.io/artifact-configuration/syntax.
- The code-signing policy says "Free code signing provided by SignPath.io, certificate by SignPath Foundation". It is at `CODE_SIGNING_POLICY.md` in the repo, and README line ~206 says the same.
- The production workflow header says it runs "after SignPath has issued the production certificate". Both workflows have 0 runs: `gh api repos/terrymacdonald/DisplayMagician/actions/workflows/signpath-production-release.yml/runs --jq .total_count` returns 0, and the test workflow also returns 0.
- The latest release is v2.7.2.26 (Jan 2025), and `gh api repos/terrymacdonald/DisplayMagician/releases/latest` shows v2.7.2 with `DisplayMagicianSetup_v2.7.2.1.exe`. Neither postdates the SignPath workflows (committed Aug-Sep 2026).
- DisplayMagician is not on https://signpath.org/projects. That page lists 332 projects.
- Conclusion: the pipeline is built and the bundle is submitted as a single file. Nothing shows it has produced a signed release. The engine question is UNVERIFIED, and this is the closest thing to a precedent.

### Near-miss, not SignPath
**Bonsai (bonsai-rx)**. This is a WiX 3.14.1 Burn bundle with the full detach, sign, reattach, sign sequence, but the signer is SSL.com eSigner, not SignPath.
- Workflow: `.github/workflows/Bonsai.yml` (https://github.com/bonsai-rx/bonsai/blob/HEAD/.github/workflows/Bonsai.yml). The steps are "Detach engine" (`insignia.exe -ib ... -o artifacts/BundleEngine.exe`), sign the engine, `insignia -ab`, then sign the bundle. A code comment says "A Burn bundle takes two signatures".
- PR 2651 (https://github.com/bonsai-rx/bonsai/pull/2651, merged): the signing step is the `bonsai-rx/sign` action over SSL.com eSigner, with an own-identity certificate, "Bonsai Foundation CIC".
- Issue 2641 (https://github.com/bonsai-rx/bonsai/issues/2641, closed) evaluated SignPath Foundation, Azure Artifact Signing and SSL.com. It chose SSL.com. Its listed trade-offs for SignPath were the shared publisher name, the setup effort and the GitHub-hosted-runner requirement.
- Value to us: it is a working reference for the insignia sequence, and it shows SignPath was considered for a Burn bundle and not picked. It is not a SignPath precedent.

### Checked, not Burn
- **Open-Shell** (https://github.com/Open-Shell/Open-Shell-Menu): signs binaries, installers and `OpenShellSetup*.exe` via SignPath (`.github/workflows/build.yml`). The latest release v4.4.198 ships `OpenShellSetup_4_4_198.exe`. I saw no WiX Burn or insignia in the workflow. I did not check what builds the installer, so it may be a WiX bundle, UNVERIFIED. https://signpath.org/projects/open-shell lists it but shows no policy text.
- **Rainmeter** (https://github.com/rainmeter/rainmeter): `build-signpath.yml` signs a zip, then an NSIS installer (`Rainmeter-4.5.28.exe`, slug `exe`). It is NSIS, not Burn.
- **Fibratus** (https://github.com/rabbitstack/fibratus): `release.yml` builds a WiX 5.0.0 MSI and signs it with SignPath (`signpath-github-action v1`). The release assets are MSIs only, so there is no bundle.
- **Servy** (https://github.com/aelassas/servy): `publish.yml` signs executables with SignPath and builds the installer with Inno Setup 6.6.1. It is not Burn. Release v11.1 assets are installer .exe files.

### None-found areas
- Custom WPF/managed bootstrapper application (BA) signed via SignPath: none found. DisplayMagician's bundle uses a theme XML (`DisplayMagicianTheme.xml`), not a managed BA.
- Publicly visible SignPath artifact-configuration XML for a Burn bundle or engine: none found. SignPath configs live on the SignPath side, and the docs have no Burn element.
- Any SignPath docs or community post on Burn engine detach/reattach: none found. A web search returned only FireGiant WiX signing docs (https://docs.firegiant.com/wix/tools/signing/).

### Search limits
`gh search code` combining signpath with burn, insignia, detach or reattach returned `[]` for about 9 phrasings. The search then hit the API rate limit (HTTP 403) partway through, and a later retry also returned empty. Treat "no other repos" as UNVERIFIED. `gh search code "burn detach"` alone returned many unrelated repos, mostly build scripts, which I did not check for SignPath use.

### Implication for us
The only plausible live precedent is DisplayMagician, so ask its author, Terry MacDonald. The open questions are whether SignPath Foundation signs the bundle in one request, and how the engine is handled (detach, sign, reattach inside the configuration, or not at all). If SignPath cannot do the Burn engine sequence, the workaround is to sign the engine, MSI and bundle as separate SignPath requests, following Bonsai's insignia flow with SignPath as the signer. That still needs a SignPath request for the detached engine, which should be asked of SignPath support.