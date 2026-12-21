This run is a follow-up audit. It covers the change since the last full audit, not the whole repository again.

Scope:
- Read all of change.diff: every file and every line changed from the commit of the last full audit to the commit under audit. Audit that change across the five areas above, and report every problem it brings in as a finding, as a full audit would.
- earlier-findings.md lists BLOCKER and MAJOR findings of the last full audit, each under its name (for example `## MAJOR 3`). For each one, check the code at the commit under audit, and look for the same fault elsewhere in the mounted repositories.
- Open other files of the mounted repositories only to judge a changed line or an earlier finding. Do not survey the repositories.

Output: the format above, with one more section. After the verdict line and before the BLOCKER findings, add a section headed `## Earlier findings` with one line for every finding in earlier-findings.md, by its name, in one of these two forms:
- `MAJOR 3: FIXED (where it was checked)`
- `MAJOR 3: NOT FIXED (what is still wrong, and where)`
Put any note inside the brackets, and nothing after them.
If earlier-findings.md lists no findings, write `No findings` under that heading.
Number the findings of this run from 1, as in a full audit. The verdict covers both parts: `FAIL` when an earlier finding is NOT FIXED or this run finds a BLOCKER or MAJOR.
