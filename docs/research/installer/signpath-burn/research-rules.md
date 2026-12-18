<!-- SPDX-License-Identifier: GPL-3.0-or-later
     Copyright (C) 2026 SGC Labs contributors -->

## SignPath rules for signing a WiX Burn bundle (8 Dec 2026)

Searches found no SignPath statement on WiX, Burn, bootstrappers, or NSIS/Inno stubs.

### 1. https://signpath.org/terms (WebFetch summary; the quotes are as the fetch tool returned them)
- Unsigned upstream binaries are allowed: "You may include unsigned binaries of upstream OSS projects, e.g. DLL files, in your signed packages, e.g. MSI installers."
- Future tightening is reserved: "we reserve the right to require that signed packages only include signed program and library files in the future."
- Built from source: "Binary artifacts must be built from source code in a verifiable way."
- Metadata: "All signed binaries must have metadata attributes set and enforced using file metadata restrictions."
- Product name: "Set all product name attributes to your project's name."
- Product version: set "to the same value in each build."
- The terms say "all signed binaries" and do not literally say every signed file. In practice, a Burn engine that is signed counts as a signed binary, so I assume it must carry the project's product name. UNVERIFIED.
- Installers: only the MSI example above. The page does not mention bootstrappers or wrappers.
- Uninstall rule: software with installation facilities must also include uninstallation instructions or facilities.
- The page marks its Code of Conduct as a draft.
- Not confirmed: whether an unsigned Burn stub counts as an acceptable "unsigned upstream binary". UNVERIFIED.

### 2. docs.signpath.io
- https://docs.signpath.io/artifact-configuration/syntax
  - `<pe-file>` takes signing directives, for example `<authenticode-sign/>`.
  - Nested files need a `path` attribute. File sets are useful "if your artifacts contain repeating nested structures".
  - One example is `<pe-file path="my-installer-${version}.exe" product-name="myproduct" product-version="${version}">`. A user-defined parameter supplies the version.
  - Parameters are available for Open Source Code Signing.
  - The page has no mention of Burn, WiX, or bootstrappers.
- https://docs.signpath.io/artifact-configuration/examples
  - Heading: "MSI and PE file metadata restriction". Code comment: "requires all pe-files to have the respective attributes set".
  - The `pe-file-set` carries `product-name="MyProduct" product-version="${version}" file-version="${version}"`. The `msi-file` carries `subject` and `author`.
  - Deep-signing an MSI: "This will sign the PE files ... then re-package their MSI file and sign it too."
  - Implication: the metadata restrictions are enforced per `pe-file`. An unsigned Burn stub would have to satisfy the same product-name rule, or be signed with its own matching metadata.
  - There is no Burn, bootstrapper, NSIS or Inno example on the page.
- Policy-level metadata restrictions were not found on this page; the restrictions live in the artifact configuration. UNVERIFIED for policies.

### 3. Two-step Burn signing
Burn detach and reattach are documented by WiX, not by SignPath: https://docs.firegiant.com/wix/tools/signing/
- Sequence: `wix burn detach bundle.exe -engine engine.exe`, sign engine.exe, `wix burn reattach bundle.exe -engine engine.exe -o full.exe`, then sign full.exe.
- SignPath would see this as two separate signing requests, each a `pe-file`. The first covers the extracted engine, with the bundle's product name and metadata. The second covers the reattached bundle exe.
- Whether SignPath supports this in one release: nothing in the docs says so. UNVERIFIED.
- GitHub action: https://github.com/SignPath/github-action-submit-signing-request and https://docs.signpath.io/trusted-build-systems/github
  - Inputs (from https://raw.githubusercontent.com/SignPath/github-action-submit-signing-request/main/action.yml): `github-artifact-id`, `artifact-configuration-slug`, `signing-policy-slug`, `parameters`, `wait-for-completion`, `output-artifact-directory`, `skip-decompress`, and others.
  - Outputs: `signing-request-id`, `signing-request-web-url`, `signed-artifact-download-url`.
  - `wait-for-completion` defaults to true. The signed file is only downloaded if `output-artifact-directory` is set.
  - `github-artifact-id` "Must be uploaded using the actions/upload-artifact v4+ action before it can be signed."
  - By default `upload-artifact` makes a ZIP, which "requires the root element of your Artifact Configurations to be of type `<zip-file>`". Alternatively use `archive: false` on the upload with `skip-decompress: true` on the signing action.
  - The page does not cover multiple signing requests in one workflow, and the README has no such example. In principle you could run two submit steps in sequence. UNVERIFIED.
  - Every submission must come from a GitHub-hosted runner build that SignPath verifies against the repo (trusted build system). I did not confirm what that implies for the second step, which reuses the detached engine output. UNVERIFIED.
- Pitfall (user report, not SignPath): signing the whole reattached bundle can break the `WixAttachedContainer` hash, seemingly because signtool pads the file before adding the certificate (https://github.com/wixtoolset/issues/issues/9336). Test this with SignPath's signer.

### 4. SignPath statements on WiX, Burn, bootstrappers, NSIS, or Inno
- Found none, in docs or via web search.
- One third-party issue says burn.exe ships unsigned and that whether SignPath accepts a bundle built this way is "still unanswered": https://github.com/6529-Collections/6529-core/pull/279
- The `gh search` for SignPath GitHub issues and discussions was not run to completion because the GitHub API rate limit was exceeded. The following are therefore UNVERIFIED:
  - Any issue or discussion under github.com/SignPath that mentions WiX or Burn.
  - The SignPath forum and blog.
- To retry after the reset: `gh api rate_limit --jq .resources`, then `gh search issues --owner SignPath "wix"`.

### Conclusions
- Confirmed from the written rules:
  - Unsigned upstream binaries inside signed packages are allowed today. SignPath may require signed ones later.
  - Product name, version and file metadata must be enforced via file metadata restrictions.
  - The build must be verifiable from source.
- No SignPath text covers Burn. The two-request approach is theoretically workable but unconfirmed. Ask SignPath support, or open a GitHub discussion, to settle it.