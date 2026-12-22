# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
"""Half-price bulk jobs on the Message Batches API, with the user's own API key.

Run by Invoke-ClaudeBulk.ps1, which puts the key in ANTHROPIC_API_KEY for this process only.

Jobs (each only proposes; nothing is changed in a repository or on GitHub):
  wording  every user-facing file of a repository, one request per file: words a beginner would
           not follow, text that may be untrue, leftover old names, jargon, tone.
  readmes  each README and top-level doc, read as a stranger who has never seen the app.
  issues   all open issues of the organisation (a JSON file from gh): duplicates, stale ones,
           unclear "done when", missing App or Release, suggested order.

  submit <job> ...   sends the batch and saves what is needed to read it back.
  collect <id>       waits for the batch (if --wait) and writes a Markdown report.

What may be sent follows review.py's rules: a key-like file is left out by name, and nothing at all is sent
when a text holds a private key or an access token, or a value of a key-like file that the repository has not
already shown on origin. Issues are held against the key-like files of every repository they come from.

Batches usually finish within the hour (24 hours at most); results stay for 29 days.
"""

from __future__ import annotations

import argparse
import fnmatch
import json
import pathlib
import re
import subprocess
import sys
import time

import anthropic
from anthropic.types.message_create_params import MessageCreateParamsNonStreaming
from anthropic.types.messages.batch_create_params import Request

# The launcher runs this with -I, which leaves this script's folder off the path.
# Add only that folder so cachediag.py next to this file can be imported.
sys.path.insert(0, str(pathlib.Path(__file__).resolve().parent))
import cachediag  # noqa: E402
import review  # noqa: E402
from gitenv import git_env  # noqa: E402

HOME = pathlib.Path.home() / ".sgc-labs"
STATE = HOME / "batches"
REPORTS = HOME / "reports"

# BATCH prices per million tokens: input, output, cache read, cache write (5-minute). Each is half of the
# normal price (review.py lists those of Opus and Sonnet). From platform.claude.com/docs/en/about-claude/pricing, read on 22 Dec 2026;
# the Haiku row is for prompts up to 100,000 tokens.
PRICES = {
    "claude-sonnet-5-6": (1.00, 5.00, 0.05, 1.25),
    "claude-opus-5-6": (2.00, 10.00, 0.10, 2.50),
    "claude-haiku-5-5": (0.05, 0.25, 0.005, 0.0625),
}

WORDING_GLOBS = ["*.xaml", "*.resx", "*.md", "*.txt", "*.cs", "*.ps1", "*.vbs", "*.wxs", "*.wxl"]
SKIP = re.compile(
    r"(^|/)(\.git|\.github|bin|obj|lib/sgc-shared|node_modules|third_party|vendor|tests?|probes)(/|$)"
    r"|THIRD-PARTY-NOTICES|LICENSE|SHA256SUMS|\.Designer\.cs$|AssemblyInfo\.cs$",
    re.IGNORECASE,
)
MAX_FILE_CHARS = 400_000

RULES = """The apps (Chappa'ai, Puddle Jumper, MALP) are free Windows apps for beginners: people who \
have never opened a command prompt. House rules for anything a person reads (window text, buttons, \
tooltips, messages, notifications, installer text, READMEs):
- Plain Australian English. Short sentences. Say what happened and what to do.
- A button for every fix. Never tell the person to start a Windows service, open a file, edit a \
setting by hand or run a command.
- No jargon a beginner would not know: broker, bridge, NAT, relay, data folder, service, port, \
process, registry, elevation, SDDL, PID, torrc, and similar. If a technical word is unavoidable, \
it is explained in the same sentence.
- A problem that clears by itself says so; a problem the person cannot fix is not shown as one \
they can.
- Colour is never the only signal.
- The product name is Chappa'ai, written with a straight apostrophe; Chappaai in file and \
folder names. Any other spelling in user-facing text is a finding.
- Names may evoke a well-known science-fiction series, but never quote it or use its trademarked \
name ("Stargate") in product text.
Developer-only text (code comments, log lines only developers read, test names) is out of scope \
unless it leaks to the person."""

WORDING_SYSTEM = (
    "You check the user-facing wording of one file of a Windows desktop app.\n\n"
    + RULES
    + "\n\nReport only text a person using the app would actually see. For code files, that means "
    "string literals shown in the UI, messages, notifications and dialogs, not comments or logs. "
    "Quote the exact text. Give a better wording that keeps the meaning. If nothing is wrong, return "
    "an empty list. Never invent text that is not in the file."
)

README_SYSTEM = (
    "You are a stranger reading one document about a free Windows app for the first time. You have "
    "never seen the app and are not technical.\n\n" + RULES + "\n\nFind what would stop you: a "
    "word you don't know, a step you can't follow, a claim you can't check, a missing 'what is this "
    "and why would I want it', a missing 'how do I get it and remove it', and anything that sounds "
    "unsafe or untrustworthy. Quote the exact text and suggest better wording."
)

ISSUES_SYSTEM = (
    "You help a small team tidy its issue tracker. You get every open issue of four private "
    "repositories (Chappaai, PuddleJumper, MALP, sgc-shared) as JSON. Propose, never decide: "
    "likely duplicates (with the reason), issues that look done or stale (with the reason), issues "
    "whose 'done when' is missing or vague, the app and release each issue most likely belongs to "
    "(release one of: 0.9.0 = function, usability and bugs; 1.0 = graphics and polish; Later), and "
    "a suggested order for the next ten. Quote issue numbers as repo#n."
)

# In every list below, the last property of an item is a short one, and required: a model later than 5.5 might stop
# a list after its first item when the last property is long free text, with nothing in the answer to show it
# (platform.claude.com/docs/en/build-with-claude/structured-outputs/later-models).
FINDINGS_SCHEMA = {
    "type": "object",
    "properties": {
        "findings": {
            "type": "array",
            "items": {
                "type": "object",
                "properties": {
                    "line": {"type": "integer"},
                    "quote": {"type": "string"},
                    "problem": {"type": "string"},
                    "suggestion": {"type": "string"},
                    "kind": {
                        "type": "string",
                        "enum": ["jargon", "unclear", "maybe-untrue", "old-name", "trademark",
                                 "tells-to-do-by-hand", "tone", "spelling", "missing", "other"],
                    },
                },
                "required": ["line", "quote", "problem", "suggestion", "kind"],
                "additionalProperties": False,
            },
        }
    },
    "required": ["findings"],
    "additionalProperties": False,
}

ISSUES_SCHEMA = {
    "type": "object",
    "properties": {
        "duplicates": {"type": "array", "items": {"type": "object", "properties": {
            "reason": {"type": "string"}, "issues": {"type": "array", "items": {"type": "string"}}},
            "required": ["reason", "issues"], "additionalProperties": False}},
        "stale_or_done": {"type": "array", "items": {"type": "object", "properties": {
            "reason": {"type": "string"}, "issue": {"type": "string"}},
            "required": ["reason", "issue"], "additionalProperties": False}},
        "vague_done_when": {"type": "array", "items": {"type": "object", "properties": {
            "suggested_done_when": {"type": "string"}, "issue": {"type": "string"}},
            "required": ["suggested_done_when", "issue"], "additionalProperties": False}},
        "placement": {"type": "array", "items": {"type": "object", "properties": {
            "why": {"type": "string"},
            "issue": {"type": "string"},
            "app": {"type": "string", "enum": ["Chappa'ai", "Puddle Jumper", "MALP", "Shared library"]},
            "release": {"type": "string", "enum": ["0.9.0", "1.0", "Later"]}},
            "required": ["why", "issue", "app", "release"], "additionalProperties": False}},
        "next_ten": {"type": "array", "items": {"type": "object", "properties": {
            "why": {"type": "string"}, "issue": {"type": "string"}},
            "required": ["why", "issue"], "additionalProperties": False}},
    },
    "required": ["duplicates", "stale_or_done", "vague_done_when", "placement", "next_ten"],
    "additionalProperties": False,
}


def git(repo: pathlib.Path, *args: str) -> str:
    r = subprocess.run(["git", "-C", str(repo), *args], capture_output=True, text=True,
                       encoding="utf-8", errors="replace", env=git_env())
    if r.returncode != 0:
        raise SystemExit(f"git {' '.join(args)} failed: {r.stderr.strip()}")
    return r.stdout


def tracked(repo: pathlib.Path, globs: list[str]) -> list[str]:
    files = [p for p in git(repo, "ls-files", "-z").split("\0") if p]
    out = []
    for p in files:
        if SKIP.search(p):
            continue
        name = p.rsplit("/", 1)[-1]
        if any(fnmatch.fnmatch(name, g) or fnmatch.fnmatch(p, g) for g in globs):
            out.append(p)
    return out


def numbered(text: str) -> str:
    return "\n".join(f"{i}\t{line}" for i, line in enumerate(text.splitlines(), 1))


def params(model: str, system: str, user: str, schema: dict, effort: str, max_tokens: int):
    return MessageCreateParamsNonStreaming(
        model=model,
        max_tokens=max_tokens,
        system=[{"type": "text", "text": system, "cache_control": {"type": "ephemeral"}}],
        messages=[{"role": "user", "content": user}],
        output_config={"effort": effort, "format": {"type": "json_schema", "schema": schema}},
    )


def strings(value):
    """Every piece of text in a JSON value, names and numbers included, as the person wrote it (not escaped)."""
    if isinstance(value, str):
        yield value
    elif isinstance(value, (int, float)) and not isinstance(value, bool):
        yield str(value)
    elif isinstance(value, dict):
        for k, v in value.items():
            yield k
            yield from strings(v)
    elif isinstance(value, list):
        for v in value:
            yield from strings(v)


def unchanged(repo: pathlib.Path, tree: str, shown: list) -> set:
    """The names of the files that tree holds with these very lines, whatever their line endings."""
    ids = {}
    for entry in git(repo, "ls-tree", "-r", "-z", "--full-tree", tree).split("\0"):
        meta, _, path = entry.partition("\t")
        parts = meta.split()
        if len(parts) == 3 and parts[1] == "blob":
            ids[path] = parts[2]
    held = review.blobs(repo, [ids[name] for name, _, data in shown if data is not None and name in ids])
    return {name for name, _, data in shown if data is not None and name in ids
            and held[ids[name]].replace(b"\r\n", b"\n") == data.replace(b"\r\n", b"\n")}


def forms(data: bytes) -> set:
    """This content as it stands, and with either line ending, with and without a byte-order mark: a copy of a file
    is a copy however git or an editor saved it."""
    mark = b"\xef\xbb\xbf"
    plain = data.removeprefix(mark).replace(b"\r\n", b"\n")
    return {data} | {start + text for start in (b"", mark) for text in (plain, plain.replace(b"\n", b"\r\n"))}


def refuse_secrets(repos: list, shown: list) -> None:
    """Refuse the whole batch when a text of it, each (name, text, the file's bytes or None), holds what review.py
    would not send. The key-like files are those of every repository in repos: in the checkout, at HEAD, on origin's
    default branch and in each commit between. What that branch's other files already show is no secret. HEAD's are
    not enough for that: a value committed here and not yet pushed has been shown to no one. A repository git cannot
    read stops the batch."""
    for name, text, _ in shown:
        if review.secret_in(text):
            raise SystemExit(f"{name} holds text that looks like a private key or an access token. Nothing was sent.")
    parts, trees, same = [], [], set()
    for repo in repos:
        pushed = next((r for r in ("refs/remotes/origin/HEAD", "refs/remotes/origin/main")
                       if review.git_ok(repo, "rev-parse", "--verify", "--quiet", f"{r}^{{commit}}")), None)
        old = pushed or "HEAD"
        parts.append((repo, old, "HEAD", review.span_of(repo, old, "HEAD"), f"{repo.name}/" if len(repos) > 1 else ""))
        if pushed:
            trees.append((repo, pushed))
            same |= unchanged(repo, pushed, shown)
    secret, marks = review.key_like(parts)
    kinds = {review.object_format(repo) for repo in repos}
    for name, _, data in shown:
        if data is not None and any(review.blob_id(kind, form) in secret for kind in kinds for form in forms(data)):
            raise SystemExit(f"{name} holds the same content as a file that looks like a secret file. Nothing was sent.")
    review.refuse_marks(marks, [(name, text) for name, text, _ in shown if name not in same], trees)


def read_issues(path: str) -> list:
    try:
        issues = json.loads(pathlib.Path(path).read_text(encoding="utf-8-sig"))
    except (OSError, ValueError) as e:
        raise SystemExit(f"The issues file could not be read ({e}). Nothing was sent.")
    if not isinstance(issues, list) or not all(isinstance(i, dict) for i in issues):
        raise SystemExit("The issues file is not a list of issues. Nothing was sent.")
    return issues


def submit(a) -> int:
    requests: list[Request] = []
    meta: dict = {"job": a.job, "model": a.model, "items": {}}

    if a.job == "issues" and not (a.repo and a.issues_json):  # never the current folder by default: it is one repository of several
        raise SystemExit("The issues job needs --issues-json and --repo for each repository the issues belong to. Nothing was sent.")
    repos = [pathlib.Path(git(pathlib.Path(r), "rev-parse", "--show-toplevel").strip()) for r in a.repo or ["."]]

    if a.job in ("wording", "readmes"):
        if len(repos) > 1:
            raise SystemExit(f"The {a.job} job reads one repository: give --repo once.")
        repo = repos[0]
        meta["repo"] = repo.name
        meta["commit"] = git(repo, "rev-parse", "HEAD").strip()
        if a.job == "wording":
            files = tracked(repo, a.globs or WORDING_GLOBS)
            system, schema = WORDING_SYSTEM, FINDINGS_SCHEMA
        else:
            files = [p for p in tracked(repo, ["*.md"]) if "/" not in p or p.lower().startswith("docs/")]
            system, schema = README_SYSTEM, FINDINGS_SCHEMA
        skipped, shown = [], []
        blocked = [p for p in files if review.is_blocked(p)]
        if blocked:
            print(f"Left out {len(blocked)} file(s) that look like secret files.", file=sys.stderr)
        for i, p in enumerate(p for p in files if p not in blocked):
            try:
                data = (repo / p).read_bytes()
            except OSError:  # deleted here and not yet in a commit, for one
                skipped.append(p)
                continue
            text = data.decode("utf-8", errors="replace")
            if not text.strip() or len(text) > MAX_FILE_CHARS:
                skipped.append(p)
                continue
            shown.append((p, f"{p}\n{review.as_text(data)}", data))
            cid = f"f{i}"
            meta["items"][cid] = p
            user = f"File: {p}\n<file>\n{numbered(text)}\n</file>"
            requests.append(Request(custom_id=cid, params=params(a.model, system, user, schema, a.effort, 16000)))
        refuse_secrets(repos, shown)
        if skipped:
            print(f"Left out (empty, not readable here, or over {MAX_FILE_CHARS:,} characters): {', '.join(skipped)}", file=sys.stderr)
    elif a.job == "issues":
        issues = read_issues(a.issues_json)
        meta["repo"] = "sgc-labs"
        meta["items"]["issues"] = f"{len(issues)} open issues"
        refuse_secrets(repos, [(i.get("id") or "An issue", "\n".join(strings(i)), None) for i in issues])
        user = "<issues>\n" + json.dumps(issues, ensure_ascii=False) + "\n</issues>"
        requests.append(Request(custom_id="issues", params=params(a.model, ISSUES_SYSTEM, user, ISSUES_SCHEMA, a.effort, 32000)))
    else:
        raise SystemExit(f"Unknown job {a.job}")

    if not requests:
        print("Nothing to send.", file=sys.stderr)
        return 2
    if a.dry_run:
        print(f"{len(requests)} requests would be sent ({a.job}, {a.model}).")
        return 0
    client = anthropic.Anthropic(max_retries=4)
    batch = client.messages.batches.create(requests=requests)
    STATE.mkdir(parents=True, exist_ok=True)
    (STATE / f"{batch.id}.json").write_text(json.dumps(meta, indent=1), encoding="utf-8")
    print(f"Sent {len(requests)} requests as batch {batch.id} ({a.job}, {a.model}).")
    print(f"Read it back with: Invoke-ClaudeBulk.ps1 -Collect {batch.id}")
    return 0


# the long properties, printed last in a report (the lists hold them first: see FINDINGS_SCHEMA)
LONG = {"reason": 1, "why": 1, "suggested_done_when": 1}


def cache_notes(succeeded: int, used: list[int]) -> list[str]:
    """The standing cache check for a batch. A batch cannot carry cache diagnostics (every request
    is made before any response id exists to chain to), so the usage totals are all there is.
    `used` is [input, output, cache read, cache write]."""
    return cachediag.batch_lines(succeeded, used[2], used[3])


def collect(a) -> int:
    client = anthropic.Anthropic(max_retries=4)
    meta_file = STATE / f"{a.batch_id}.json"
    if not meta_file.exists():
        raise SystemExit(f"No saved details for batch {a.batch_id} in {STATE}.")
    meta = json.loads(meta_file.read_text(encoding="utf-8"))
    while True:
        b = client.messages.batches.retrieve(a.batch_id)
        if b.processing_status == "ended":
            break
        if not a.wait:
            c = b.request_counts
            print(f"Still running: {c.processing} waiting, {c.succeeded} done. Try again later, or add -Wait.")
            return 3
        time.sleep(60)

    p_in, p_out, p_cr, p_cw = PRICES.get(meta["model"], PRICES["claude-sonnet-5-6"])
    used = [0, 0, 0, 0]
    succeeded = 0
    rows: dict[str, dict] = {}
    problems: list[str] = []
    for r in client.messages.batches.results(a.batch_id):
        name = meta["items"].get(r.custom_id, r.custom_id)
        if r.result.type != "succeeded":
            problems.append(f"{name}: {r.result.type}")
            continue
        msg = r.result.message
        succeeded += 1
        u = msg.usage
        used[0] += u.input_tokens or 0
        used[1] += u.output_tokens or 0
        used[2] += u.cache_read_input_tokens or 0
        used[3] += u.cache_creation_input_tokens or 0
        if msg.stop_reason == "refusal":
            problems.append(f"{name}: declined (refusal)")
            continue
        if msg.stop_reason == "max_tokens":
            problems.append(f"{name}: answer cut off (max_tokens)")
            continue
        if msg.stop_reason != "end_turn":
            # schema_enforcement_failed, for one: the text may be JSON and still not fit the schema.
            problems.append(f"{name}: answer not finished ({msg.stop_reason})")
            continue
        text = next((blk.text for blk in msg.content if blk.type == "text"), "")
        try:
            rows[name] = json.loads(text)
        except json.JSONDecodeError:
            problems.append(f"{name}: answer was not valid JSON")

    cost = (used[0] * p_in + used[1] * p_out + used[2] * p_cr + used[3] * p_cw) / 1e6
    lines = [f"# {meta['job'].capitalize()} report: {meta['repo']}", ""]
    if meta.get("commit"):
        lines.append(f"Commit {meta['commit'][:12]}, model {meta['model']}, batch {a.batch_id}.")
    lines.append("Proposals only: check each against the code or the issue before acting.\n")

    if meta["job"] == "issues":
        d = rows.get(meta["items"]["issues"]) or next(iter(rows.values()), {})
        for key, title in (("duplicates", "Likely duplicates"), ("stale_or_done", "Done or stale?"),
                           ("vague_done_when", "Vague 'done when'"), ("placement", "App and release"),
                           ("next_ten", "Suggested next ten")):
            lines.append(f"## {title}")
            for item in d.get(key, []):
                lines.append("- " + "; ".join(f"{k}: {', '.join(v) if isinstance(v, list) else v}"
                                               for k, v in sorted(item.items(), key=lambda kv: LONG.get(kv[0], 0))))
            lines.append("")
    else:
        total = 0
        for name in sorted(rows):
            found = rows[name].get("findings", [])
            if not found:
                continue
            total += len(found)
            lines.append(f"## {name} ({len(found)})")
            for f in sorted(found, key=lambda x: x["line"]):
                lines.append(f"- **{name}:{f['line']}** [{f['kind']}] \"{f['quote']}\"")
                lines.append(f"  - Problem: {f['problem']}")
                lines.append(f"  - Suggest: {f['suggestion']}")
            lines.append("")
        lines.insert(3, f"{total} findings in {sum(1 for n in rows if rows[n].get('findings'))} of {len(rows)} files.\n")
    if problems:
        lines.append("## Not read")
        lines += [f"- {p}" for p in problems]
        lines.append("")
    lines.append(f"---\nTokens: {used[0]:,} in, {used[2]:,} cache read, {used[3]:,} cache write, {used[1]:,} out; "
                 f"about ${cost:.{2 if cost >= 0.1 else 3}f} (batch price).")
    lines += [f"Cache: {line}" for line in cache_notes(succeeded, used)]

    REPORTS.mkdir(parents=True, exist_ok=True)
    out = pathlib.Path(a.out) if a.out else REPORTS / f"{meta['job']}-{meta['repo']}-{a.batch_id[-8:]}.md"
    out.write_text("\n".join(lines) + "\n", encoding="utf-8", newline="\r\n")
    print(f"Report: {out}  (about ${cost:.{2 if cost >= 0.1 else 3}f})")
    return 0


def main() -> int:
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = ap.add_subparsers(dest="cmd", required=True)
    s = sub.add_parser("submit")
    s.add_argument("job", choices=["wording", "readmes", "issues"])
    s.add_argument("--repo", action="append",
                   help="The repository to read; for issues, each repository the issues belong to (give it again for each)")
    s.add_argument("--globs", nargs="*")
    s.add_argument("--issues-json")
    s.add_argument("--model", default="claude-sonnet-5-6")
    s.add_argument("--effort", default="medium", choices=["low", "medium", "high", "xhigh", "max"])
    s.add_argument("--dry-run", action="store_true")
    c = sub.add_parser("collect")
    c.add_argument("batch_id")
    c.add_argument("--wait", action="store_true")
    c.add_argument("--out", default="")
    a = ap.parse_args()
    return submit(a) if a.cmd == "submit" else collect(a)


if __name__ == "__main__":
    sys.exit(main())
