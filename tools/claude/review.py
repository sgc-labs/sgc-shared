# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
"""A read-only Opus review of the changes since a base commit, paid from the API credits (#11).

Run by Invoke-ClaudeReview.ps1, which puts the key in ANTHROPIC_API_KEY for this process only.

What the reviewer can do: read the diff it is given, list and read the repository's tracked
files (submodules included), search them, and read a file as it was at the base commit. It
cannot write, run or fetch anything. Tracked files only: what git tracks is what GitHub holds,
so nothing private on the PC (untracked notes, keys, the bridge's files) is in reach, and key-like
file types are refused even when tracked.

The report is Markdown. Every finding must name a file and line and a concrete failure, and the
person or agent pushing checks each one before acting on it: this is a second pair of eyes, not
a gate.
"""

from __future__ import annotations

import argparse
import fnmatch
import pathlib
import re
import subprocess
import sys
import time

import anthropic
from anthropic import beta_tool

# The launcher runs this with -I (isolated: the script's own folder is NOT on the path), so the
# tools folder, which holds cachediag.py beside this file, is added by name. Only that folder.
sys.path.insert(0, str(pathlib.Path(__file__).resolve().parent))
import cachediag  # noqa: E402

# Prices per million tokens: input, output, cache read, cache write (5-minute). Only for the
# estimate printed at the end; the Console's usage page is the real bill.
PRICES = {
    "claude-opus-5-5": (4.00, 20.00, 0.20, 5.00),
    "claude-sonnet-5-5": (2.00, 10.00, 0.10, 2.50),
    "claude-fable-5-2": (8.00, 40.00, 0.20, 10.00),
}

BLOCKED = [
    re.compile(p, re.IGNORECASE)
    for p in (
        r"(^|/)\.git(/|$)",
        r"\.(clixml|pfx|p12|pem|key|snk|keystore|kdbx|dat)$",
        r"(^|/)(id_rsa|id_ed25519)[^/]*$",
        r"(^|/)\.env(\.|$)",
    )
]

MAX_DIFF_CHARS = 1_500_000  # about 400k tokens: past that, review in parts instead
MAX_READ_LINES = 1500
MAX_HITS = 200

SYSTEM = """You are a strict senior reviewer for a small team that ships Windows desktop apps \
(C#/.NET WPF, PowerShell, some Go) for beginners. You review one set of changes before it is \
pushed. You only read: you have tools to list, read and search the repository's tracked files \
and to read a file as it was at the base commit.

How to work:
- Read the diff first, then read enough of the surrounding code (callers, the other half of a \
pair, the tests) to be sure. A finding you have not confirmed by reading the code is not a finding.
- Look for real defects the change adds or makes worse: wrong behaviour, crashes, races, leaks of \
handles/timers/processes, security holes (elevation, paths others can write, injection, secrets), \
broken tests (vacuous asserts, tests that can no longer fail), user-facing text that is untrue to \
the code or not plain enough for a beginner, and breaks of the project rules given below.
- Pre-existing bugs you happen to see may be listed separately, marked pre-existing.
- No style opinions, no "consider", no restating what the code does. If nothing is wrong, say so.

Report format (Markdown, nothing before the heading):
# Review
One sentence: how many findings, and the overall verdict.
## Findings
For each, most severe first:
### N. [important | pre-existing | nit] short claim
- **Where:** path:line (and other places involved)
- **What goes wrong:** the concrete input or state, and the wrong result
- **Evidence:** what you read that proves it
- **Fix:** the smallest change that fixes it
## Checked and fine
A short list of the risky parts you checked and found correct."""

EXTRA_RULES = """Project rules that a change must not break (in addition to the checklist):
- Never write a person's name, e-mail address or Windows user folder into a tracked file.
- Tests never listen beyond loopback, never touch a real service or a real tor, and leave real \
state as they found it. Nothing may restart or disturb a running Tor bridge.
- .ps1, .md and .txt files are CRLF; Go files and SHA256SUMS are LF.
- User-facing text: plain Australian English for beginners, a button for every fix, no jargon, \
never "start the Windows service".
- Commits are Conventional Commits with the issue number."""


def git(repo: pathlib.Path, *args: str, check: bool = True) -> str:
    r = subprocess.run(
        ["git", "-C", str(repo), *args],
        capture_output=True,
        text=True,
        encoding="utf-8",
        errors="replace",
    )
    if check and r.returncode != 0:
        raise SystemExit(f"git {' '.join(args)} failed: {r.stderr.strip()}")
    return r.stdout


def clean(path: str) -> str:
    p = path.replace("\\", "/")
    while p.startswith("./"):
        p = p[2:]
    return p


def is_blocked(path: str) -> bool:
    return any(p.search(path) for p in BLOCKED)


def make_tools(repo: pathlib.Path, base: str):
    tracked = [
        p
        for p in git(repo, "ls-files", "--recurse-submodules", "-z").split("\0")
        if p and not is_blocked(p)
    ]
    tracked_set = set(tracked)

    def checked(path: str) -> str:
        p = clean(path)
        if p not in tracked_set:
            raise ValueError(f"{path} is not a tracked file of this repository (or is not allowed).")
        return p

    def numbered(lines: list[str], start: int, end: int) -> str:
        start = max(1, start)
        end = len(lines) if end <= 0 else min(end, len(lines))
        if end - start + 1 > MAX_READ_LINES:
            end = start + MAX_READ_LINES - 1
            tail = f"\n[cut at {MAX_READ_LINES} lines; ask for lines {end + 1}+ to go on]"
        else:
            tail = ""
        body = "\n".join(f"{i}\t{lines[i - 1]}" for i in range(start, end + 1))
        return f"{len(lines)} lines in all\n{body}{tail}"

    @beta_tool
    def list_files(glob: str) -> str:
        """List the repository's tracked files whose path matches a glob.

        Args:
            glob: A glob on the forward-slash path, e.g. "src/**/*.cs" or "*.ps1" (matches anywhere).
        """
        pat = glob.replace("\\", "/")
        hits = [p for p in tracked if fnmatch.fnmatch(p, pat) or fnmatch.fnmatch(p.rsplit("/", 1)[-1], pat)]
        more = f"\n[{len(hits) - 500} more not shown]" if len(hits) > 500 else ""
        return "\n".join(hits[:500]) + more if hits else "No tracked file matches."

    @beta_tool
    def read_file(path: str, start_line: int = 1, end_line: int = 0) -> str:
        """Read a tracked file as it is now, with line numbers.

        Args:
            path: Forward-slash path from the repository root, as list_files gives it.
            start_line: First line to return (1-based).
            end_line: Last line to return; 0 means to the end (at most 1500 lines per call).
        """
        try:
            p = checked(path)
        except ValueError as e:
            return str(e)
        text = (repo / p).read_text(encoding="utf-8", errors="replace")
        return numbered(text.splitlines(), start_line, end_line)

    @beta_tool
    def read_file_at_base(path: str, start_line: int = 1, end_line: int = 0) -> str:
        """Read a file as it was at the base commit (before the changes), with line numbers.

        Args:
            path: Forward-slash path from the repository root.
            start_line: First line to return (1-based).
            end_line: Last line to return; 0 means to the end (at most 1500 lines per call).
        """
        p = clean(path)
        if is_blocked(p):
            return "That file type is not allowed."
        r = subprocess.run(
            ["git", "-C", str(repo), "show", f"{base}:{p}"],
            capture_output=True,
            text=True,
            encoding="utf-8",
            errors="replace",
        )
        if r.returncode != 0:
            return f"{path} did not exist at the base commit (or is in a submodule)."
        return numbered(r.stdout.splitlines(), start_line, end_line)

    @beta_tool
    def search(pattern: str, glob: str = "*") -> str:
        """Search the tracked files for a regular expression (case-sensitive, one line at a time).

        Args:
            pattern: A Python regular expression.
            glob: Only search files whose path or name matches this glob, e.g. "*.cs".
        """
        try:
            rx = re.compile(pattern)
        except re.error as e:
            return f"Bad regular expression: {e}"
        pat = glob.replace("\\", "/")
        out: list[str] = []
        for p in tracked:
            if not (fnmatch.fnmatch(p, pat) or fnmatch.fnmatch(p.rsplit("/", 1)[-1], pat)):
                continue
            f = repo / p
            try:
                if f.stat().st_size > 3_000_000:
                    continue
                data = f.read_bytes()
            except OSError:
                continue
            if b"\0" in data[:8000]:
                continue
            for n, line in enumerate(data.decode("utf-8", errors="replace").splitlines(), 1):
                if rx.search(line):
                    out.append(f"{p}:{n}: {line.strip()[:300]}")
                    if len(out) >= MAX_HITS:
                        return "\n".join(out) + f"\n[stopped at {MAX_HITS} hits; narrow the search]"
        return "\n".join(out) if out else "No match."

    return [list_files, read_file, read_file_at_base, search]


def run_turns(runner):
    """Drive the reviewer's loop. Returns (token totals, last message or None, cache tally).
    After each response the runner is pointed at it, so the next request carries the chain of
    cache diagnostics (cachediag.py)."""
    used = {"in": 0, "out": 0, "cr": 0, "cw": 0}
    tally = cachediag.Tally()
    last = None
    for message in runner:
        last = message
        u = message.usage
        used["in"] += u.input_tokens or 0
        used["out"] += u.output_tokens or 0
        used["cr"] += u.cache_read_input_tokens or 0
        used["cw"] += u.cache_creation_input_tokens or 0
        tally.add(message)
        for block in message.content:
            if block.type == "tool_use":
                args = ", ".join(f"{k}={str(v)[:60]!r}" for k, v in block.input.items())
                print(f"  {block.name}({args})", file=sys.stderr, flush=True)
        cachediag.chain(runner, message)
    return used, last, tally


def cache_notes(tally) -> list[str]:
    """What the report's footer says about the cache; empty when it behaved."""
    return tally.lines()


def main() -> int:
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("--repo", required=True)
    ap.add_argument("--base", required=True, help="Base commit or ref; the review covers base...HEAD")
    ap.add_argument("--out", required=True)
    ap.add_argument("--model", default="claude-opus-5-5")
    ap.add_argument("--effort", default="high", choices=["low", "medium", "high", "xhigh", "max"])
    ap.add_argument("--focus", default="", help="Extra things to look at hard")
    ap.add_argument("--max-iterations", type=int, default=80)
    a = ap.parse_args()

    repo = pathlib.Path(git(pathlib.Path(a.repo), "rev-parse", "--show-toplevel").strip())
    base = git(repo, "rev-parse", "--verify", f"{a.base}^{{commit}}").strip()
    head = git(repo, "rev-parse", "HEAD").strip()
    merge_base = git(repo, "merge-base", base, head).strip()
    if merge_base == head:
        print("Nothing to review: HEAD has no commits that the base does not.", file=sys.stderr)
        return 2

    diff = git(repo, "diff", "--no-color", "-M", "--submodule=diff", f"{merge_base}..{head}")
    if len(diff) > MAX_DIFF_CHARS:
        print(
            f"The diff is {len(diff):,} characters, over the {MAX_DIFF_CHARS:,} this review takes in one go. "
            "Review it in parts (a nearer --base).",
            file=sys.stderr,
        )
        return 2
    log = git(repo, "log", "--no-color", "--format=%h %s", f"{merge_base}..{head}")
    stat = git(repo, "diff", "--no-color", "--stat=200", "-M", f"{merge_base}..{head}")
    dirty = git(repo, "status", "--porcelain", "--untracked-files=no").strip()

    checklist = ""
    for cand in ("docs/review-checklist.md", "lib/sgc-shared/docs/review-checklist.md"):
        f = repo / cand
        if f.exists():
            checklist = f.read_text(encoding="utf-8", errors="replace")
            break

    user = (
        f"<rules>\n{EXTRA_RULES}\n</rules>\n\n"
        + (f"<checklist>\n{checklist}\n</checklist>\n\n" if checklist else "")
        + f"<commits>\n{log}</commits>\n\n<stat>\n{stat}</stat>\n\n<diff>\n{diff}</diff>\n\n"
        + f"The base commit for read_file_at_base is {merge_base[:12]}.\n"
        + (f"Look especially hard at: {a.focus}\n" if a.focus else "")
        + "Review these changes and write the report."
    )

    client = anthropic.Anthropic(max_retries=4)
    runner = client.beta.messages.tool_runner(
        model=a.model,
        max_tokens=20000,
        system=SYSTEM,
        messages=[{"role": "user", "content": user}],
        tools=make_tools(repo, merge_base),
        output_config={"effort": a.effort},
        cache_control={"type": "ephemeral"},
        diagnostics=cachediag.first_turn(),
        max_iterations=a.max_iterations,
        betas=["server-side-fallback-2026-07-01"],
        fallbacks="default",
    )

    started = time.monotonic()
    used, last, tally = run_turns(runner)

    if last is None:
        print("No answer came back.", file=sys.stderr)
        return 1

    p_in, p_out, p_cr, p_cw = PRICES.get(a.model, PRICES["claude-opus-5-5"])
    cost = (used["in"] * p_in + used["out"] * p_out + used["cr"] * p_cr + used["cw"] * p_cw) / 1e6
    minutes = (time.monotonic() - started) / 60

    text = "\n".join(b.text for b in last.content if b.type == "text").strip()
    if last.stop_reason == "refusal":
        text = "# Review\nThe model declined this review (refusal), so there is no report. Review it another way.\n"
    elif last.stop_reason == "tool_use" or not text:
        text = (
            "# Review\nThe review stopped before it wrote a report "
            f"(stop reason: {last.stop_reason}; {a.max_iterations} tool rounds at most). "
            "Run it again with a nearer --base or a larger --max-iterations.\n" + (("\n" + text) if text else "")
        )
    footer = (
        f"\n\n---\nReviewed {merge_base[:12]}..{head[:12]} in {repo.name} with {last.model}, effort {a.effort}, "
        f"in {minutes:.1f} min. Tokens: {used['in']:,} in, {used['cr']:,} cache read, {used['cw']:,} cache write, "
        f"{used['out']:,} out; about ${cost:.{2 if cost >= 0.1 else 3}f} of API credit."
        + "".join(f"\nCache: {line}" for line in cache_notes(tally))
        + ("\nNote: the working tree had uncommitted changes; only the commits were reviewed." if dirty else "")
        + "\nCheck each finding against the code before acting on it.\n"
    )
    out = pathlib.Path(a.out)
    out.parent.mkdir(parents=True, exist_ok=True)
    out.write_text(text + footer, encoding="utf-8", newline="\r\n")
    print(f"Report: {out}  (about ${cost:.{2 if cost >= 0.1 else 3}f})")
    return 0


if __name__ == "__main__":
    sys.exit(main())
