<!-- SPDX-License-Identifier: GPL-3.0-or-later
     Copyright (C) 2026 SGC Labs contributors -->

# Decisions

The family's design and architecture decisions, newest first: what was decided, why, and what was not taken. A decision is changed only by a newer one. The issue beside each has the research.

## 29 Dec 2026

**Four code checkers run in the full check** (#323): golangci-lint for Go, zizmor for the workflows, PSScriptAnalyzer for scripts, InspectCode for C# and windows.
- They were picked by a trial on 105 known faults. InspectCode is the only one that reads windows (XAML).
- For Go and scripts only findings on changed lines, or about a whole changed file, count: old ones there are mostly harmless. So a fault that a change causes on a line it did not touch is missed.
- InspectCode runs with ten rules. The rest were nearly always wrong on our code.
- A checker that is missing or stops part way is a FAIL. The versions are pinned with their hashes, and nothing is installed.
- They run offline. InspectCode has no switch for that, so its network leads nowhere and it is stopped when it is seen to call out.
- They read what the Windows release build reads. A changed Go or C# file outside it is named beside the answer.
- They run on the PC and not in GitHub's Build.

## 24 Dec 2026

**Setup is one of the family's small windows:** 420 wide and one height for every page, with the family's title bar and a picture in place of the band. The buttons stay in one place while the pages change. The ring in the picture is always dark: setup does not know whether the app is at work, and must not look as if it does.

**Only a result has a shape in setup.** A question and a running job have none, since the ring means "off". Something left to do or to look at (a restart, a job stopped part way, Windows busy with another installation) has the triangle; a refusal or a failure has the diamond.

**Setup no longer says where the app was installed.** The folder cannot be chosen, and nobody needs it to open or to remove the app.

**What a link opens in setup stands under the row of links, Options in the place of the facts.** One is open at a time, so the page rarely scrolls. The links that open a page in the browser look the same, and a screen reader says which is which.

**The keyboard starts on the blue button in setup, with two exceptions:** the statement while the PC is checked, and Close on a page that follows a job and offers Try again. Pages change by themselves there, and an Enter meant for Cancel must never start a job.

**A question and the progress window get their title bar's mark from `BrandWindow.AppMark`,** set once as the app starts, because every caller passes the app's name alone. An app that sets none keeps Windows' own title bar there.

**Setup asks an app for its words again when the removal is asked, and at Try again** (`SetupFacts.WordsNow`). What a removal stops can have changed since setup opened. They are only words: a look that fails changes nothing.

**Cancel ends as a removal's package begins.** An app's removal steps delete settings and records, and Windows Installer puts back none of it, so a stopped removal would bring the app back with the person's choices gone. Before the package begins, Cancel still stops everything. An install, an update and a repair can be cancelled as before.

**Setup's log has the last page's words of every job it ran,** also in a quiet run, which shows no page. What a removal could not take away is said there, as the helper that takes it cannot tell setup anything. A passive run closes by itself, but one that the app started (`SetupStart.ByTheApp`) stays open on a page that says so (`SetupPage.Stays`).

## 23 Dec 2026

**A dropped window moves itself flush against the family's other windows** (#163), and that is all: no joined windows and no messages between the apps. Each window carries a mark, a window property, and the dropped one looks for it. Windows lets a program read it from a window that runs with higher rights, so nothing has to be shared or listened to. The key that turns it off is Alt, because FancyZones uses Shift. A window FancyZones had in a zone when it was closed keeps its mark, and so does not snap until it is opened again: guessing that the mark is old could pull a window out of its zone.

**An app's update is downloaded and started by our own code, after a press** (#165). `Sgc.Core/Updates` finds, downloads and starts it and holds its words (`UpdateNotice`), tested without a window; `NoticeLine` in `Sgc.Shell` only draws them.
- Nothing is downloaded before the person presses the button. A download in the background was not taken: it uses a person's data unasked, and leaves a setup on the disk that nobody chose.
- Our own code, not an updater package. Each one looked at brings its own installer, feed or windows, and the family has a setup and a design of its own. What is left is small enough to read and test here.
- A file is started only when its size and SHA-256 are those that GitHub gives for the release's file and its hash is the one in the release's `SHA256SUMS.txt`. Both must be there and agree. **This proves that the file is the one we published on GitHub, the same one a person would get by hand. It does not protect against someone who has taken over the GitHub account.**
- A list signed with a key of our own was not taken: it needs a key kept apart from the account and a step by hand at each release. `IReleaseProofs` is the one place it could be added.
- When that proof is missing, the app offers the download page and downloads nothing. A person who asks when no answer came is told that it could not be checked, never that they have the newest version.
- GitHub's list names a tag before its release is published. The app passes over a tag for which GitHub itself says that there is no release. When only one of the two places says so and the other gave no answer, it neither offers that version nor says that nothing newer is out.
- A version marked `(withdrawn)` is not offered, and a copy that runs it is never called the newest: an app says in About that it was withdrawn (`UpdateAnswer.Withdrawn`).
- The checked file is held open, so that nobody can change, delete or rename it, until the setup closes the app or ends. An app that closes while Windows is still opening the setup holds it for 3 more seconds at most. A copy that runs with administrator rights never downloads or starts one.
- The app starts the setup as the person, and Windows asks for permission. From there it is a setup like any other: its engine runs from a copy in a temporary folder, which the held file does not cover.
- The file does not carry the mark that a browser puts on a download, and the app neither adds nor removes one. So SmartScreen's warning about an unknown program, which goes by that mark, is not expected. Antivirus programs look at the file as at any other.
- Just before a downloaded file is installed the app looks once more. With no answer it starts nothing, since a withdrawn version could not be told from a good one.

## 22 Dec 2026

**A commit that takes tests away says so, or the check stops** (#185, #187). A test row lost in a comment (#184) went unnoticed for a week, because the check asked only whether a test failed.
- A loss that is meant is one line in the same commit's message, with the issue, the file, the number, and the file that tests it now or why nothing has to (#266). There is no switch.
- The file named must be there and hold a test. Whether it tests the same thing is for a reader. No commit on a `main` branch had the shorter line, so there is no exception for one.
- Each commit is compared with the one before it. A committed file of minimum counts was not taken: it changes with every new test, two branches always clash in it, and an old floor hides a loss.
- The sources are compared here and in GitHub's Build. A data list cut short or a class the build leaves out shows only on the PC, where the number of tests that ran is compared with the last pass.
- A loss it lets go is listed, such as one that another commit of the push puts back.
- xUnit's `failSkips` was not taken: it fails tests that rightly skip themselves. A rise in skips stops the check only when those tests cannot account for it.
- **What it cannot see:** an assert made weaker, a test that returns early, or an empty test in place of a real one in the same file. It lists the names that went and the falls in asserts for a reader, and names a commit that changes the guard itself.
- A test moved and renamed in one commit, an assert moved to another script and changed there, or tests shared through a base class look like a loss and need the line.

**The OpenPGP check counts every revocation it cannot disprove** (#134). `tools/SgcPgp.cs` checks Tor's releases for the apps' download tools.
- A revocation of the key or of a subkey counts whatever its date or reason, and also when its own signature cannot be checked or read. RFC 9580 (5.2.5) says to ignore one that cannot be read. This is stricter on purpose: whoever can add packets to the key file can already stop it loading, while passing one over could let a revoked key through.
- A revocation that names another key counts only when the key names a designated revoker.
- With every user ID revoked, the key is refused. keys.openpgp.org drops a revoked user ID, so a revoked key with none is still read, and refused.
- A tool that falls back to its shipped copy of the key must first ask the current copy (`RevocationVerdict`), so the older copy never passes a key revoked since.
- A withdrawal that would widen what the key may do counts only when it is proven to be the key's own.
- Expiry is judged at the time the file was signed. That time is the signer's claim, so the callers refuse signatures over 90 days old.

**The elevated launcher checks its own folder, and pins no hash of the helper** (#141). Started elevated, it refuses to start anything unless only administrators can change its folder and everything in it, nobody else can take over the folders above, and the drive is a fixed one.
- A hash of the helper would not be enough: .NET reads several files from that folder before the helper's own code runs. A list of hashes would tie the one launcher to each app's build.
- Where it cannot read a rule, it refuses. It is stricter than the C# check in three places: entries for an object, audit entries, and a path that is not the one it was opened by.
- A hard disk plugged in by USB counts as fixed, since Windows says so. Installing there is an administrator's choice.

**On a drive's root the delete right counts only above a program that is run elevated** (24 Dec 2026). An NTFS data drive formatted in Windows gives every signed-in user that right on its root. It moves nothing there once something is in it: "A volume's root directory cannot be renamed" (Microsoft Learn, FILE_RENAME_INFORMATION), and a folder that is not empty is not deleted (MS-FSA, FileDispositionInformation). So files and folders an administrator protected on such a drive are taken (`AdminOnly.CheckChain`, `CheckParentChain`, `OpenChecked`).
- `CheckInstall`, for the folder the helper is run from, still refuses such a root, as the elevated launcher does: both sides must say the same, and no more places than before are run from.
- What is protected by permissions is protected on this PC only. A disk that is taken to another PC, by USB, Thunderbolt or eSATA, or a virtual disk whose file others can write while it is not attached, can be changed there. Windows counts a hard disk plugged in that way and an attached virtual disk as fixed.
- Any account that may open the root can keep an administrator's program from opening it to list it or to hold it. `SafeFs.OpenDriveRoot` opens it for its permissions alone, an open that Windows' sharing rules do not count.

**The library stays a git submodule until someone outside the family needs it on its own** (#168). No NuGet package of the library is published and none is planned. The pinned commit is what each app's build, check and release audit name. A package would add a feed, a version and a publish step, and give the apps nothing.

**A page or a file is opened with `AsThePerson.Start`** (#221), so a copy with administrator rights never passes them to a browser or an editor. A program that asks for them itself still gets Windows' own prompt.
- What is opened is named in full: a program by its full path, a file by its full path, an address with its scheme. A setting the start could not carry is refused and never dropped quietly.
- What is opened is the app's own address or path, never text from a file, the network or a person.
- Only a program is given arguments, quoted as `CommandLineToArgvW` reads them. `cmd.exe` and the script hosts read a line another way, so a caller gives them none that is not the app's own.
- `ProgramStarts` is the test that lists every place that starts a program, in each app and here. It reads the code as text, so it catches a mistake and not code written to hide a start. Checking the compiled code needs an analyzer package, which would be a decision of its own.

**The security boundary of a verify audit is the family's list and each app's own** (#219): `Get-SensitivePaths` holds the family's part, and `sensitivePaths` adds the app's. It is read at both commits, so a change cannot take a path off the list and be judged without it.

**Windows Firewall turned off has its own refusal and button** (#224). The button opens Windows Security's firewall page (`windowsdefender://network/`), as the person signed in.
- "Turned off" is the firewall's setting for the network the PC is on, which that page can turn on. A stopped service is not: the page cannot start it, and an app starts no service that is not its own. That refusal has no button and asks for a restart of the PC.
- The address is a constant. The launcher adds the button itself, so the helper never chooses what the app opens.
- A named refusal always means that everything was put back.

**An app is audited with the commit of the shared library it is built with** (#162), and not the one that happens to lie beside it. The audit stops when no checkout here has that commit, and its record names it (`sharedPin`).

## 21 Dec 2026

**An audit reads what changed, in an unbroken line back to one of the whole repository** (#250, #208, #209). The audit of the whole repository opened 167 of 1,136 text files, and nearly all of them had changed since the last release.
- `-Release -SinceRelease` audits the change since the last audited release. Changed files on the security boundary are sent in full, and changed tests outside it are only listed. The limit is 1,200,000 bytes, so that the auditor's memory is not cut down part way.
- At most three such audits follow one another, and a new first number (1.0.0) needs the whole repository.
- No audit made since is passed over when it lists a `BLOCKER` or `MAJOR`, finds one not fixed or cannot be read. An amended commit does not lose a finding.
- An audit of the whole repository answers for every other release audit of its commit: each passed or is signed off, and the follow-up is asked about what they found. The auditor does not find the same things twice, so a second run does not prove a finding wrong.
- An open finding is cleared by a sign-off or by a later follow-up, whatever the verdict word says.
- Only the version changed when each changed line is a version and nothing else. A loose `versionLine` in an app cannot let more through.
- A sign-off is of the code as it was. A finding that the next audit calls `NOT FIXED` is signed off again, in a later release too.
- Its record has a kind of its own, `audit-since`, so an older copy of the gate does not take it for an audit of the whole repository.
- The module stops at any error. Before, a check that failed to run was skipped, and passed.
- **What this gives up:** a fault in a file nobody changed, a change that breaks a file far from it, a test weakened to hide a fault, and a mistake in a fix that its first follow-up overlooks. The audit of the whole repository is for those.

**A fix is confirmed by a verify audit** (#207, changed by #250), since a second full audit reads again what has not changed.
- A verify covers the change since the audit before it, within 150 files and 6,000 changed lines, and names every `BLOCKER` and `MAJOR` still open as fixed or not. One that does not chain to that audit is refused.
- A change that touches the security boundary runs on the full audit's model.
- Only pictures that changed are sent, or all of them when the design changed.
- It counts towards the three release audits a release may have.

**Where a person's windows were stays, unless they remove the app themselves** (#206). A process with administrator rights that deletes inside a person's folder can be steered by a link into deleting something else, and the file holds only window places. An app that setup asks to close does not write the file again.

**A release leaves the commit id out of every program's product version** (sgc-labs/PuddleJumper#271). Defender's machine learning quarantined the launcher built at two commits and passed it at others, with the same code. Without the id, the same sources give the same bytes. This makes the verdict steady, not good: scan the exact files before publishing. Signing is the lasting cure.

## 20 Dec 2026

**The setup asks an open app to close before it ends it** (#181), because ending it leaves its icon in the notification area. The app listens on a named event of its own session (`AppCloseSignal`) and answers as to Close in its tray menu. It has 3 seconds. A copy in another session, and any that does not answer, is ended as before.

**The setup's `/?` shows its switches, and `/layout` never shows the window** (#181).

## 15 Dec 2026

**A complete removal takes the choices an app kept for a person** (#122), for the accounts signed in at the time. Opening another account's registry file as the system, for a switch, is not worth the risk.

**What a person may choose at install is under one closed "Options" link, as tick boxes** (sgc-labs/PuddleJumper#111).
- The check for new versions and opening at sign-in are ticked, a desktop shortcut is not, and the privacy policy is linked there. There is no choice of folder.
- They are tick boxes and not switches, because nothing happens until Install is pressed (Microsoft Learn, "Toggle switches").
- An update or a repair keeps what the person chose.

**The setup saves a choice as the person signed in, also when it runs as another account** (sgc-labs/PuddleJumper#111). It then starts the installed app through the desktop's shell to save it, and reads it back before it says so. The desktop shell's token is not read, since that takes rights the setup does not otherwise need.

## 14 Dec 2026

**There is one way to start something as the person signed in: `UnelevatedShell`** (sgc-labs/PuddleJumper#183). From an elevated copy it asks Explorer, as Raymond Chen describes ("How can I launch an unelevated process from my elevated process and vice versa?"), and waits up to 10 seconds. It never falls back to a start with its own rights. Neither way names a verb: Windows does what the file type does by default, as a double-click would, so a button does the same with administrator rights and without them (sgc-labs/sgc-shared#244). The setup window closes after Open only once the app has started.

**Every setup page says its state in the setup's own words.** A running job has the ring with no shape in it, since its result is not known yet.

**The page for a job that needs a restart has Close only** (#94), an exception to "every fix is a button". A restart ends every program on the PC with its unsaved work, so a person does it where they always do. The page is rare: a job that needs a restart fails the installer test. It never says that the job is done.

**An update keeps the support log, and the complete removal deletes it.** In an update, the old version's own removal rows used to delete it. So the MSI names only `helper.lock`, and the helper that the removal starts deletes the log. Moving the log to `ProgramData` was not taken: it belongs in the helper's own folder. An app version already shipped with the old row still deletes the log on the update away from it.

## 13 Dec 2026

**The elevated launcher stays in Go** (#45). A C# build was tried. Nothing shows that antivirus programs flag it less.

**The setup refuses a Windows older than Windows 10 1607** (#89), the oldest that .NET 11 runs on. A removal still works there. A passive run stays open when its job was not done.

**The setup window ends the app's open copies just before its package runs** (sgc-labs/PuddleJumper#147). In an update from the 0.8.0 beta, Windows Installer removed the old program before the MSI's own closing step came. It goes by the installed path, after Windows' permission and before anything has changed. A copy in another person's session is ended by the MSI.

## 12 Dec 2026

**A release tag needs a passing `audit` check on GitHub, which only the local gate starts** (#79). Hooks on a PC cannot name every way to make a tag.
- A ruleset on release tags requires the check, from GitHub Actions, with no one who may pass it by. It was tried on a throwaway repository: a tag or a release on a commit without the check is refused, for an administrator too.
- The check runs only on a push to a branch `attest/<commit>-<verdict>`, which `Start-ReleaseAttestation.ps1` makes once the gate passes. A run started by hand was not accepted by the rule.
- The audit and installer records stay on the PC. The workflow checks what the repository can show: the same commit, the audited one before it, and only version lines changed since.
- Its limit: someone who can push could push such a branch by hand, or change the rule. Both are visible, and `AGENTS.md` forbids them.
- Not taken: a file of attestation in the repository, because the installer test must be of the exact commit that is tagged.

**An update or a repair stopped part-way has its own words, and offers to open the app** (#72). The job may have closed the app, and Windows' rollback does not start it again. So these pages never say that nothing changed. They offer Open only when the program is at its installed path.

**The installer test judges a "restart needed" line by what the job did** (#71). Restart Manager predicts one before the MSI closes the app, and in the kept runs it was wrong. The line is passed over only when the exit code, the setup's log and the state of the PC all show that none was needed.

**The clean-up of an earlier Velopack copy is in `Sgc.Core`** (sgc-labs/PuddleJumper#142), so an app can run it at its own start for each person. It keeps the extra licence permission, as it is compiled into every setup program.

## 11 Dec 2026

**Checking is a way the emblem is drawn, not a fifth state** (#65). A fifth state would need a shape in the tray, the notifications and every app.

**The setup window answers "go on" when files are in use, and each app's MSI closes its own app** (#70, sgc-labs/PuddleJumper#139). With one closer, a quiet run and a run with the window do the same. Not taken: letting Restart Manager close the programs, since it closes and restarts whatever holds the files, ours or not; and asking the person, which a quiet run cannot. PowerToys' setup gives the same answer. A run that needs a restart ends with 3010.

## 10 Dec 2026

**An update from a Velopack release removes exactly what that release left in the person's profile** (sgc-labs/PuddleJumper#141). If its folder holds anything else, nothing is removed. A link is never followed. It runs only as the person, never as the system or with an administrator's full rights, and only with the window. Other people's copies stay: they do nothing on their own.

**The helper that a removal starts deletes its own lock** (#67, sgc-labs/PuddleJumper#135). Windows Installer lists the files to delete before that helper runs, so it cannot see the lock. It is deleted through its folder's handle, never by a link, and only by the helper that took it. Not taken: a second step after the removal, which is one more program run as the system for two empty files.

**`global.json` names one exact .NET SDK** (sgc-labs/PuddleJumper#136). GitHub's runner had taken a newer one than this PC, and so shipped a different .NET from the one tested. A new SDK comes by a commit here first, with every app's full check, and with the .NET packages of the same release.

## 9 Dec 2026

**The installer is one setup program: a WiX Burn bundle with the family's own window, around one MSI** (#42, sgc-labs/PuddleJumper#109). Everything that changes the PC is in the MSI.

| Not taken | Why |
|---|---|
| Velopack | 10 of 73 antivirus engines flagged its stub, and it has no window of our own |
| Inno Setup, NSIS | they make no MSI for IT departments |
| MSIX | a Windows service in one needs a restricted capability, and the helper would have to be rebuilt |
| WiX's own window | it cannot take the family's look |

- x64 only. Windows 11 on Arm runs it by emulation, Windows 10 on Arm does not.
- WiX's library (MS-RL) stays a file of its own. The sources carry the extra permission that needs, under section 7 of the GPL.
- 0.9.x is unsigned, and the release notes say what that means. Signing is to come from the SignPath Foundation (sgc-labs/PuddleJumper#110).

**The setup window runs on .NET Framework 4.8, and an app may share one .NET with its helper** (#60, sgc-labs/PuddleJumper#130). The setup program went from 154 MB, with three copies of .NET, to 61 MB.
- It is the same source built twice, so the two cannot drift.
- WPF on 4.8 has no headings for screen readers. That loss is accepted in the setup window.
- With shared files, the install folder is the boundary: only administrators can change it, and an app checks every file in it before it starts its helper.
- .NET's own host reads options from the front of a command line. So the launcher starts the helper only when the first word is one of the helper's own.
- Not taken: asking people to install .NET, trimming (WPF does not support it), and a native window (the family's look is WPF).

**Where .NET Framework 4.8 is missing, the setup says so itself.** .NET's own message cannot be turned off, so a quiet run would wait for ever. The setup reads the version itself and ends with 1654, with nothing changed. With the window it asks once whether to open Microsoft's page. A removal goes on without the window. WiX's bundle conditions cannot read that value.

**Windows reopen where they were left** (#58), as Microsoft's window guidance says. Questions and progress open over the window that asked. A place that is no longer on a screen is not used, and a size is kept only when the person changed it.

**The type is Segoe UI Variable, with no display typeface.** Sora, Geist and Space Grotesk were drawn in the real main window, and the difference was too small to see. A font would add about 100 KB, a licence notice and a fallback for the scripts it lacks.

**Motion follows Fluent: short transitions, and one signature moment for each app.** Every motion follows Windows' animation setting, Remote Desktop and whether the window can be seen (Microsoft Learn, "Motion in Windows").

**The ring is the family's motif, with a restrained science-fiction feel.** Nothing cheesy, and nothing from any film or series. The full set is for 1.0.0.

## 8 Dec 2026

**The mark in About keeps moving,** and stops where every motion stops (#49).

**`Subtitle` is Semibold.** At Regular, a step in progress barely stands out from the line under it.

**The title bar above a band shows no title and no icon** (#48). It repeated the band's. Checked on Windows 10 and Windows 11, in high contrast too.
