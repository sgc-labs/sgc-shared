<!-- SPDX-License-Identifier: GPL-3.0-or-later
     Copyright (C) 2026 SGC Labs contributors -->

# WiX v7.0.1 licences for the setup (8 Dec 2026). Not legal advice.

## Bottom line
- **Source is MS-RL.** Every WiX component in your plan (BA API, Burn stub, mbanative, Util CA DLLs, wix.exe) comes from one repo, `wixtoolset/wix`.
- **The OSMF EULA covers the pre-compiled binary releases only.** The fee applies only to revenue-generating use. Your app has no revenue, so it is exempt.
- **MS-RL does not stop you shipping those binaries in a GPL app's installer.** The conditions are file-level. They are about passing on source, the licence text and notices for the WiX files, not about your own files.
- **MS-RL is GPL-incompatible, but only matters if you combine the two into one work.** Your plan keeps them as separate files. The one real grey spot is your WPF BA exe referencing the MS-RL BAAPI DLL (see Risks).

## Licence per piece
| Piece | Licence | Evidence |
|---|---|---|
| (a) WixToolset.BootstrapperApplicationApi 7.0.1 | Source: MS-RL. NuGet package: OSMF EULA. | The nuspec has `<license type="file">OSMFEULA.txt</license>`, `requireLicenseAcceptance=true`, `licenseUrl` = aka.ms/deprecateLicenseUrl, authors "WiX Toolset Team", repo commit 642f1a0. It is a managed package with a native part (DUtil). Source headers, e.g. `ManagedBootstrapperApplication.cs`, say: "Licensed under the Microsoft Reciprocal License. See LICENSE.TXT". |
| (b) Burn engine stub | MS-RL | `src/burn/engine/engine.cpp` and `src/burn/stub/stub.cpp` carry the same MS-RL header. |
| (c) mbanative.dll | MS-RL | `src/api/burn/mbanative/precomp.h` carries the same MS-RL header. |
| (d) Util.wixext CA DLLs | MS-RL. The nupkg is under the EULA. | `src/ext/Util/ca/dllmain.cpp` has the MS-RL header. The WixToolset.Util.wixext 7.0.1 nuspec has `license type="file" OSMFEULA.txt`. |
| (e) wix.exe | MS-RL. The nupkg is under the EULA. | The `wix` 7.0.1 nuspec has `license type="file" OSMFEULA.txt`. |

- **Repo licence.** `LICENSE.TXT` begins: "Copyright (c) .NET Foundation and contributors. This software is released under the Microsoft Reciprocal License (MS-RL)". The GitHub API reports the licence as NOASSERTION/"Other".
- **Source URLs:**
  - https://github.com/wixtoolset/wix/blob/main/LICENSE.TXT
  - https://github.com/wixtoolset/wix/blob/main/OSMFEULA.txt
- **v3 and archive.** `wix3` and `wix4-archive` are also MS-RL. The archive's licence file reads "Copyright (c) 2004, Outercurve Foundation... released under the Microsoft Reciprocal License (MS-RL)". I did not find a per-version relicence from v4 to v7. UNVERIFIED for v4/v5/v6 tags individually.
- **Not checked.** I did not download or inspect the nupkgs. The DLL file lists inside each package, and whether the stub .exe is in the `wix` package or a separate one, are UNVERIFIED.

## OSMF EULA (v1.1, 4 Feb 2026; first added 19 Mar 2025)
Text from https://raw.githubusercontent.com/wixtoolset/wix/main/OSMFEULA.txt.

**What it covers (preamble):**
> "'Binary Release' refers to pre-compiled executable versions of the Software provided by Project. By accessing or using the Binary Release, User agrees to be bound by the terms of this Agreement."

**Who pays (s.1):**
> "The Fee applies only to Users that use the Software as part of revenue-generating activities and have an annual gross revenue greater than or equal to US$10,000. Users whose annual gross revenue is less than US$10,000 are exempt from this Fee."

Users who pay separate support or maintenance fees to the maintainers are also exempt.

**Consequence of non-payment (s.2):**
> "Failure to comply with these terms may result in suspending access to the Binary Release. However, this does not restrict the User from obtaining or redistributing binaries from other sources or self-compiling them."

**Not a licence (s.3):**
> "The Fee is not a license fee. The Software's source code is licensed to User under the OSI License and remains freely distributable..."

**Relation to MS-RL and redistribution (s.4):**
> "To the extent any term of this Agreement conflicts with User's rights under the OSI License regarding the Software, the OSI License shall govern. This Agreement applies only to the Binary Release and does not limit User's ability to access, modify, or distribute the Software's source code or self-compiled binaries... User may redistribute the Binary Release received under this Agreement, provided such redistribution complies with the OSI License (e.g., including copyright and permission notices). This Agreement imposes no additional restrictions on such rights."

**Warranty (s.5):** standard as-is disclaimer and liability limit.

**What the EULA does not contain:**
- No field-of-use restriction beyond the revenue test.
- No separate attribution clause. The attribution comes from MS-RL.
- No source-availability clause of its own.
- No clause about end users of the installers you build. End users do not accept the EULA.

**Other statements:**
- The repo README says "use of the WiX Toolset requires an Open Source Maintenance Fee... downloading releases... require adherence". It adds: "if you use this project to generate revenue, the Maintenance Fee is required."
- The nupkg README (BAAPI) says: "users of this package who generate revenue must pay an Open Source Maintenance Fee".
- The docs page https://docs.firegiant.com/wix/osmf/ says organisations above $10,000 annual revenue "are required to sponsor". The text I could read did not name MS-RL and said nothing on redistribution or on end users of built installers. Part of the page was truncated, so UNVERIFIED for any further terms there.

**Your position.** You have no revenue, so you are under the threshold and exempt. Accepting the EULA when you install the package or tool is still required. The EULA therefore does not conflict with GPL distribution of your own work. You pay nothing, and the EULA places no limit on redistributing the binaries.

## MS-RL: what it requires (https://github.com/wixtoolset/wix/blob/main/LICENSE.TXT)
- **3(A) Reciprocal grants:**
  > "For any file you distribute that contains code from the software (in source code or binary format), you must provide recipients the source code to that file along with a copy of this license, which license will govern that file. You may license other files that are entirely your own work and do not contain code from the software under any terms you choose."
- **3(D) Notices:**
  > "If you distribute any portion of the software, you must retain all copyright, patent, trademark, and attribution notices..."
- **3(E) Source versus compiled form:**
  > "If you distribute any portion of the software in source code form, you may do so only under this license by including a complete copy of this license with your distribution. If you distribute any portion of the software in compiled or object code form, you may only do so under a license that complies with this license."
- **3(B) No trademark licence.** Do not use the WiX or contributor names or logos in a way that implies endorsement.
- **3(C) Patent retaliation.**

**What this means in practice (mainstream reading):** copyleft is file-level. You may ship the unmodified WiX binaries (stub inside setup.exe, mbanative.dll, CA DLLs) if you do all of these:
1. Ship the MS-RL text and the WiX copyright notice, for example in a THIRD-PARTY-NOTICES file or the licences folder.
2. Offer or point to the exact WiX source, which is public at github.com/wixtoolset/wix tag v7.0.1 (commit 642f1a0). A link plus the tag is the usual way to satisfy this.
3. If you modify a WiX file, publish your modified source of that file under MS-RL.

For the Burn stub, the wording "any file you distribute that contains code from the software" is about the file. A setup.exe is the stub plus appended payloads and a manifest. Whether that exe is one MS-RL file or an aggregate is arguable. The safe course is to treat setup.exe as containing MS-RL code, give the WiX source link and licence text, and still ship your own BA and payloads under GPL.

## GPL interaction
- The FSF treats MS-RL as GPL-incompatible. This is from secondary sources only, so the FSF's own page is UNVERIFIED:
  - https://fossa.com/blog/open-source-licenses-101-microsoft-public-license-ms-pl/
  - https://trisquel.info/en/wiki/licenses-and-compatibility
  - The FSF list is at https://www.gnu.org/licenses/license-list.html.
- You wrote all your own code and hold all of its copyright. You are therefore not blocked by someone else's GPL. The issue is only combining your code with MS-RL code in one work and calling it GPL.
- **Separate components.** Your WPF BA exe, the MSI and setup.exe are distributed as separate files.
- **BA exe linking BAAPI.** Your exe references `WixToolset.BootstrapperApplicationApi.dll` (MS-RL) and calls `ManagedBootstrapperApplication.Run`. This is dynamic linking against an MS-RL DLL. As the sole copyright holder of your BA, you can add an explicit exception, for example: "As a special exception, you may link this program with WiX Toolset BootstrapperApplicationApi (MS-RL)". The BAAPI DLL stays MS-RL as its own file, with source and licence provided.
- Whether a GPL/MS-RL link is "combined" is a legal grey area. UNVERIFIED by any ruling. An exception clause from the sole author removes the doubt.
- **Not an issue:** the tools (wix.exe, build-time use) are not distributed with your app. Using a GPL-incompatible tool to build does not make your output MS-RL or non-GPL.

## Risks and caveats
1. **Costura.** If the BA exe is built with Costura (embedding DLLs into one exe), then the BAAPI DLL is no longer a separate file. The MS-RL file-level rule gets harder to apply. Keep BAAPI as a separate DLL in the bundle.
2. **MSI custom actions.** The Util CA DLL ships inside the MSI (as a binary) only if you use util elements that need it. Each is MS-RL, so include the notice and source link.
3. **Notice file.** Add a THIRD-PARTY-NOTICES entry listing: WiX Toolset 7.0.1, MS-RL, source tag URL, and the OSMF note that you are exempt.
4. **Acceptance.** Accept the OSMF EULA in your build (the `wix` tool and NuGet restore require it). No payment is needed while there is no revenue.
5. **Future change.** If you ever sell the app or take paid support, the fee threshold applies.
6. **Not examined:** third-party WiX dependencies, for example the .NET SDK, WixToolset.DUtil, and anything bundled inside the stub's engine libs.