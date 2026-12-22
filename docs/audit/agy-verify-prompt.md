This run is a follow-up audit. It covers the change since the audit before it, not the whole repository again.

Scope:
- The change is in the change folder. change/MANIFEST.md lists every file changed from the commit of the audit before this one to the commit under audit, and the part that holds each. Read it first, then every part (change/part-01.diff onward): every file and every line changed. A file marked word diff shows removed words as `[-...-]` and added words as `{+...+}`; spaces count as words. Audit that change across the five areas above, and report every problem it brings in as a finding, as a full audit would.
- earlier-findings.md lists BLOCKER and MAJOR findings of earlier audits, each under its name (for example `## MAJOR 3`). For each one, check the code at the commit under audit, and look for the same fault elsewhere in the mounted repositories.
- Open other files of the mounted repositories only to judge a changed line or an earlier finding. Do not survey the repositories.
- Read in batches: ask for every file a step needs at once. Do not read again a file you have already judged, unless something read later gives a reason.
- The audit is done when every finding in earlier-findings.md is judged, every part in change/MANIFEST.md has been read in full, and every wording file in the screenshots folder has been read. When the screenshots are those changed since the full audit (the one this release began with), every picture has been looked at too; when INDEX.md lists pictures under Changed since the full audit, every one of those; otherwise open the pictures the change and the earlier findings call for. Then write the report.

Output: the format above, with one more section. After the verdict line and before the BLOCKER findings, add a section headed `## Earlier findings` with one line for every finding in earlier-findings.md, by its name, in one of these two forms:
- `MAJOR 3: FIXED (where it was checked)`
- `MAJOR 3: NOT FIXED (what is still wrong, and where)`
Put any note inside the brackets, and nothing after them.
A note after `FIXED` says only where it was checked. A finding that is fixed only in part is `NOT FIXED`.
If earlier-findings.md lists no findings, write `No findings` under that heading.
Number the findings of this run from 1, as in a full audit. The verdict covers both parts: `FAIL` when an earlier finding is NOT FIXED or this run finds a BLOCKER or MAJOR.
