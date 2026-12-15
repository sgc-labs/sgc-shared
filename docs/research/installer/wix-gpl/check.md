<!-- SPDX-License-Identifier: GPL-3.0-or-later
     Copyright (C) 2026 SGC Labs contributors -->

**Not legal advice. Uncertain points are marked.**

**What I re-checked at source**
- FSF licence list: Ms-RL and Ms-PL are both "incompatible with the GNU GPL". Both reports are right on this. The page was truncated at 100k of about 107k characters.
- GPL FAQ: the `GPLIncompatibleLibs` entry says "you need to provide permission to do that". It says only the copyright holders can give it, and it offers a GPLv3 §7 sample notice.
  - `GPLPluginsInNF` says an exception "resolves that legal problem". It is written for non-free programs but fits here.
  - `MereAggregation` and the system-library entry are confirmed.
  - The FAQ's `NonFreeTools` entry was in the unread tail (past character 100,000). I did not read it. It is not needed for the conclusions below.
- MS-RL 3(A) to (E): confirmed. My fetch returned a summary, not verbatim text, so I did not re-verify the exact wording of 3(A) and 3(E) that the reports quote.
- OSMF EULA: confirmed in substance.
  - The fee applies only to revenue-generating use at US$10,000 a year or more.
  - The fee is not a licence fee, and MS-RL governs on any conflict.
  - You may redistribute the Binary Release if you comply with MS-RL (notices).
  - Failure to comply can only suspend access to the Binary Release.
  - I did not re-verify the exact "US$10,000" and "version 1.1" figures against the raw text. The summary I got matched.
- DS4Windows (hbashton fork):
  - It declares GPL-3.0. The repo page says it is a fork and says nothing about WiX.
  - The page does not show the installer type, so "this installer is WiX" is unverified by me. The first report's claim that it uses a WiX bundle with a managed BA rests on file inspection I did not repeat.
  - It does not establish the official upstream.
- Not re-verified: the firegiant.com "not derivative works" quote. The page I fetched was navigation only. The Rob Mensching blog post was also not re-fetched. Treat both as secondary.
- Not verified: whether `ManagedBootstrapperApplication.Run` loads `mbanative.dll` in the BA's process. My source fetch returned 404. Also not verified: the v7 package file lists, and whether v7 supports an exe-style BA exactly as you describe.

**Corrections to the reports**
- The reports say the BA is "probably one combined work" and also that the exception is "standard". Both are consistent, but the FSF's "almost surely" wording applies to modules designed to run linked in one address space. That is a position, not a ruling.
- The "wix-licences" report's phrase "the EULA therefore does not conflict" is correct, but the reason is EULA §4 plus the revenue exemption. It is not that end users never see it.
- Neither report's "you are probably safe as licensor" is wrong. A copyright holder cannot infringe their own GPL, and MS-RL 3(A) lets your own separate file use any terms.

**(1) Is there a real GPL problem?**
Only in one place, and only for people other than you.
- **BA exe linking `WixToolset.BootstrapperApplicationApi.dll`:** This is the only real grey spot. On the FSF reading, an exe and a DLL in one process form a combined work. The DLL stays MS-RL and cannot be relicensed under the GPL.
  - You as sole author are not in breach.
  - A downstream redistributor conveying your BA together with that DLL has a conflict. The GPL needs the whole under GPL, and MS-RL needs the DLL file under MS-RL.
  - This is exactly what the FAQ's exception mechanism solves.
- **Burn stub:** No problem. It runs as a separate process (the setup.exe) and talks to the BA over a pipe, which is the "separate programs" case. It ships as MS-RL bytes with notices.
- **`mbanative.dll`:** Treat it like the API DLL and name it in the exception. If it turns out to load in your BA's process, it is part of the same combination. If not, naming it does no harm.
- **MSI:** No problem. A plain MSI is data interpreted by Windows Installer. Only custom-action DLLs (for example the Util extension) carry MS-RL code. Ship their notices.
- **Single-file embedding:** This is the one trap that makes things worse. Do not use Costura, ILMerge or `PublishSingleFile` to fold the BAAPI DLL into your exe. The merged file then "contains code from the software", MS-RL 3(A) governs it, and that conflicts directly with the GPL. Keep the DLL as a separate file.
- **OSMF EULA:** This does not create a GPL conflict (see 4).

**(2) Fixes, ranked**
1. **Add a GPLv3 §7 additional permission (recommended).** Put it in the BA's source headers and in the BA's licence file. It is the FAQ's own sample, filled in for WiX:

   > Additional permission under GNU GPL version 3 section 7
   > If you modify this Program, or any covered work, by linking or combining it with WixToolset.BootstrapperApplicationApi and mbanative.dll (or modified versions of those libraries), containing parts covered by the terms of the Microsoft Reciprocal License (MS-RL), the licensors of this Program grant you additional permission to convey the resulting work. Corresponding Source for a non-source form of such a combination shall include the source code for the parts of those libraries used as well as that of the covered work.

   Keep the last sentence, because WiX source is public. The wording is the FAQ sample with names substituted. A lawyer should check it.
2. **Keep the BA exe in its own directory or repo with a single author.** This reduces the contributor catch below.
3. **Do nothing and rely on being sole licensor.** This works for you but leaves downstream redistributors exposed. DS4Windows appears to do this, but I could not confirm that or whether it is a WiX installer.
4. **Do not use a non-WPF native BA that avoids the DLL.** I did not research this. It is not worth the effort given fix 1.

**Catches on the exception**
- **Contributors:** You can only grant the exception for code you own. Outside contributions arrive under plain GPL. The FAQ also says modifiers need not carry the exception on their own code. Use a CONTRIBUTING rule (inbound contributions under GPL plus the exception) or accept no outside code in the BA.
- **"Or later":** It works. The FAQ sample pairs "version 3 or later" with the permission. §7 lets a conveyor remove additional permissions from their own copy. A future GPLv4 could handle §7 differently, which is theoretical.
- **Shared library (`sgc-shared`):** Any shared code compiled into or loaded by the BA is part of the combination. If you hold its copyright, put the same permission in those files. If it carries a different licence, check it is GPL-compatible. If the BA copies shared files, the exception must be in those files too, since the FAQ says to put the notice in each file it covers.

**(3) Precedents**
- DS4Windows (hbashton fork, GPL-3.0): the first report says it uses a WiX bundle with a managed BA and has no exception text. I confirmed only the GPL-3.0 licence and that an `installer` folder exists. The rest is unverified by me.
- Wixsharp samples and the other GPL repos named in the first report (Fabulor, KM-Editor, openblade-core, otp-harbor): licence handling not inspected. I know of no documented GPL project with an exception for WiX.
- WiX's own statement (installers built by WiX are not derivatives, per the OuterCurve/.NET Foundation): reported by the first report from firegiant docs and Rob Mensching's blog. I could not re-read it. It covers WiX's intent for output, not other copyright holders' GPL rights and not the BA exe's link to the API DLL.

**(4) OSMF EULA versus GPL and a free app**
- No conflict that I found. The EULA covers only the pre-compiled Binary Release, and MS-RL governs on any conflict.
- The fee applies only to revenue-generating use at US$10,000 or more a year. You are exempt.
- Non-payment can only suspend access to the Binary Release. It does not restrict redistribution or self-building.
- You accept the EULA as the builder. End users of your setup.exe do not.
- Redistribution is allowed if you keep copyright and permission notices (a THIRD-PARTY-NOTICES file with the MS-RL text and a link to WiX source tag v7.0.1).
- Uncertain: I found no FSF statement on the OSMF EULA. If you ever take revenue or paid support, the fee applies. The FAQ's "further restrictions" point (GPL §10) is not triggered for your users because they never accept it.

**What to do**
You can use WiX v7 under GPL-3.0-or-later. Add the exception, keep the API DLL as a separate file in the bundle, and ship the MS-RL text plus the WiX source pointer.

**(5) Sources**
- https://www.gnu.org/licenses/license-list.html
- https://www.gnu.org/licenses/gpl-faq.html
- https://raw.githubusercontent.com/wixtoolset/wix/main/LICENSE.TXT
- https://raw.githubusercontent.com/wixtoolset/wix/main/OSMFEULA.txt
- https://github.com/hbashton/DS4Windows
- https://docs.firegiant.com/wix/ (not re-read)
- https://robmensching.com/blog/posts/2012/8/20/the-wix-toolset-license (not re-read)