# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
"""A fenced-in coding worker on the Claude Agent SDK, paid from the API credits (#11).

Run by Invoke-ClaudeWorker.ps1, which makes a fresh git worktree for the job, puts the key in
ANTHROPIC_API_KEY for this process only, and points CLAUDE_CONFIG_DIR at a folder of its own so
the worker never sees the person's Claude login, settings, hooks or memory.

The fence (a PreToolUse hook; a hook's deny holds in every permission mode):
- Read, Glob, Grep, Edit, Write: only inside the job's worktree. Edit and Write never touch .git,
  .githooks, the library submodule, the files git reads its rules from (.gitattributes, .lfsconfig,
  .gitmodules) or the scripts the hooks run (tools/Test-PersonalData.ps1).
- No shell at all. A list of allowed shell commands could not be made safe: the shell expands
  $VAR, ~ and ${...}, and git has too many option spellings (security reviews of #11, 5 Dec 2026).
  Instead the worker has one tool of its own, git (run_git): a few fixed operations, run without a
  shell, with fixed options, every path checked against the worktree, no API key in git's
  environment, no system or global git settings and no LFS downloads.
- No builds or tests: they run code the worker wrote, as the person. The reviewer reads the
  changes first, then builds and runs the checks.
- No web tools, no subagents, no questions to a person (there is nobody to answer).
The worker leaves its changes uncommitted; a person or agent reviews them and commits them signed.
"""

from __future__ import annotations

import argparse
import asyncio
import os
import pathlib
import re
import subprocess
import sys

from claude_agent_sdk import (
    AssistantMessage,
    ClaudeAgentOptions,
    HookMatcher,
    ResultMessage,
    TextBlock,
    ToolUseBlock,
    create_sdk_mcp_server,
    query,
    tool,
)

GIT_TOOL = "mcp__git__git"
BUILTIN_TOOLS = ["Read", "Glob", "Grep", "Edit", "Write", "TodoWrite"]
ALLOWED_TOOLS = BUILTIN_TOOLS + [GIT_TOOL]
DENIED_TOOLS = ["Bash", "BashOutput", "KillShell", "WebFetch", "WebSearch", "Agent", "Task",
                "AskUserQuestion", "NotebookEdit", "Skill", "Monitor", "ExitPlanMode"]
PATH_KEYS = ("file_path", "path", "notebook_path")
# never changed by the worker: git's own folder and rules, the hooks and what they run, the library
PROTECTED = (".git", ".githooks", "lib/sgc-shared", ".gitattributes", ".lfsconfig", ".gitmodules",
             "tools/Test-PersonalData.ps1")
REV = re.compile(r"^(HEAD|[0-9a-f]{7,40})([~^][0-9]{0,3}){0,8}$")
GIT_OPS = ("status", "diff", "log", "show", "add", "rm", "ls-files")
OUTPUT_CAP = 100_000


class Refused(Exception):
    pass


def inside(root: pathlib.Path, raw: str) -> pathlib.Path | None:
    """The resolved path if it is inside root (symlinks and .. resolved), else None."""
    if not raw:
        return root
    p = pathlib.Path(raw.replace("/", os.sep))
    if not p.is_absolute():
        p = root / p
    try:
        r = p.resolve(strict=False)
    except OSError:
        return None
    try:
        r.relative_to(root)
    except ValueError:
        return None
    return r


def is_protected(root: pathlib.Path, r: pathlib.Path) -> bool:
    for rel in PROTECTED:
        p = root.joinpath(*rel.split("/"))
        if r == p or p in r.parents:
            return True
    return False


def holds_protected(root: pathlib.Path, r: pathlib.Path) -> bool:
    """True if r is a folder a protected path is in (the job's folder itself, tools, lib): rm -r or add of it
    would reach the protected path too (sgc-shared#20). Only add and rm ask this; reading "." stays allowed."""
    return any(r in root.joinpath(*rel.split("/")).parents for rel in PROTECTED)


def git_paths(root: pathlib.Path, paths, writes: bool) -> list[str]:
    """The paths as git pathspecs relative to root; refuses anything that is not a plain path inside it."""
    out = []
    for raw in paths or []:
        s = str(raw)
        if not s or s.startswith(("-", ":", "~")) or any(c in s for c in "\0\r\n"):
            raise Refused(f"{s!r} is not a plain path: no leading -, : or ~, no line breaks.")
        r = inside(root, s)
        if r is None:
            raise Refused(f"{s} is outside this job's folder.")
        if r == root / ".git" or (root / ".git") in r.parents:
            raise Refused("The .git folder is off limits.")
        if writes and any(c in s for c in "*?"):   # never in a Windows file name; [ and ] can be, and literal pathspecs keep them plain
            raise Refused(f"{s} has a wildcard: add and rm take plain paths only.")
        if writes and (is_protected(root, r) or holds_protected(root, r)):
            raise Refused(f"{s} may not be changed in this job.")
        rel = r.relative_to(root).as_posix()
        out.append(rel if rel != "." else ".")
    return out


def git_argv(root: pathlib.Path, a: dict) -> list[str]:
    """The git command for one call of the worker's git tool, or Refused. Options are fixed here,
    never taken from the worker: it chooses only the operation, paths inside its worktree, a
    revision of a strict form and a few switches."""
    op = str(a.get("op", ""))
    if op not in GIT_OPS:
        raise Refused(f"op must be one of {', '.join(GIT_OPS)}.")
    # --literal-pathspecs: a path is only ever itself to git, never a glob (sgc-shared#20)
    base = ["git", "--no-pager", "--literal-pathspecs", "-c", "core.fsmonitor=false", "-c", "core.hooksPath=" + os.devnull,
            "-c", "diff.external=", "-c", "core.pager=cat", "-c", "protocol.allow=never"]
    paths = a.get("paths") or []
    if not isinstance(paths, list):
        raise Refused("paths must be a list.")
    rev = str(a.get("rev") or "")
    if rev and not REV.match(rev):
        raise Refused("rev must be HEAD or a commit id, optionally with ~n or ^ (for example HEAD~2).")
    stat = ["--stat"] if a.get("stat") else []
    nofx = ["--no-ext-diff", "--no-textconv", "--no-color"]
    if op == "status":
        return base + ["status", "--short", "--untracked-files=all"]
    if op == "diff":
        if rev:
            raise Refused("diff compares the worktree with the index (or with cached: true, the index with HEAD); use show for a commit.")
        return base + ["diff"] + nofx + (["--cached"] if a.get("cached") else []) + stat + ["--"] + git_paths(root, paths, False)
    if op == "log":
        n = a.get("count", 20)
        if not isinstance(n, int) or isinstance(n, bool) or not 1 <= n <= 100:
            raise Refused("count must be a whole number from 1 to 100.")
        return base + ["log", "--no-color", "--oneline", f"-n{n}"] + ([rev] if rev else []) + ["--"] + git_paths(root, paths, False)
    if op == "show":
        return base + ["show"] + nofx + stat + [rev or "HEAD", "--"] + git_paths(root, paths, False)
    if op == "ls-files":
        return base + ["ls-files", "--"] + git_paths(root, paths, False)
    if not paths:
        raise Refused(f"{op} needs at least one path.")
    if op == "add":
        return base + ["add", "--"] + git_paths(root, paths, True)
    return base + ["rm", "-q", "-r", "--"] + git_paths(root, paths, True)   # rm


def git_env() -> dict:
    """git's environment: no API key or other secret the worker's process holds, no system or global
    settings (they could name filters, pagers or helpers), no LFS downloads, no prompts."""
    env = {k: v for k, v in os.environ.items()
           if not re.match(r"^(ANTHROPIC_|CLAUDE_|GH_|GITHUB_|GIT_|SSH_|AWS_|AZURE_)", k, re.IGNORECASE)}
    env.update({"GIT_CONFIG_NOSYSTEM": "1", "GIT_CONFIG_GLOBAL": os.devnull, "GIT_ATTR_NOSYSTEM": "1",
                "GIT_LFS_SKIP_SMUDGE": "1", "GIT_TERMINAL_PROMPT": "0", "GIT_PAGER": "cat", "PAGER": "cat",
                "GIT_OPTIONAL_LOCKS": "0"})
    return env


def run_git(root: pathlib.Path, a: dict) -> str:
    argv = git_argv(root, a)
    try:
        p = subprocess.run(argv, cwd=root, env=git_env(), capture_output=True, timeout=60,
                           stdin=subprocess.DEVNULL, shell=False)
    except subprocess.TimeoutExpired:
        return "git took over a minute and was stopped."
    text = (p.stdout + p.stderr).decode("utf-8", errors="replace")
    if len(text) > OUTPUT_CAP:
        text = text[:OUTPUT_CAP] + f"\n[cut at {OUTPUT_CAP} characters: name fewer paths or use stat]"
    return (text or "(no output)") + ("" if p.returncode == 0 else f"\n[git exit code {p.returncode}]")


def make_git_server(root: pathlib.Path, log):
    schema = {
        "type": "object",
        "properties": {
            "op": {"type": "string", "enum": list(GIT_OPS),
                   "description": "status, diff (worktree against the index; cached: index against HEAD), log, show (a commit), add, rm (deletes the files and stages it), ls-files"},
            "paths": {"type": "array", "items": {"type": "string"},
                      "description": "paths inside the worktree, relative to it (needed for add and rm)"},
            "rev": {"type": "string", "description": "for log and show: HEAD or a commit id, optionally with ~n or ^"},
            "cached": {"type": "boolean", "description": "diff only: the staged changes"},
            "stat": {"type": "boolean", "description": "diff and show: file names and counts only"},
            "count": {"type": "integer", "description": "log only: how many commits, 1 to 100 (default 20)"},
        },
        "required": ["op"],
    }

    @tool("git", "Runs one fixed git operation in this job's worktree, without a shell. "
                 "No commit, push, fetch, branch changes or other options.", schema)
    async def git(args):
        try:
            text = run_git(root, args)
        except Refused as e:
            log(f"  refused: {e}")
            return {"content": [{"type": "text", "text": f"Refused: {e}"}], "is_error": True}
        return {"content": [{"type": "text", "text": text}]}

    return create_sdk_mcp_server(name="git", version="1.0.0", tools=[git])


def make_fence(root: pathlib.Path, log):
    def deny(event: str, why: str):
        log(f"  refused: {why}")
        return {"hookSpecificOutput": {"hookEventName": event, "permissionDecision": "deny",
                                       "permissionDecisionReason": why}}

    async def fence(input_data, tool_use_id, context):
        event = input_data["hook_event_name"]
        tool_name = input_data["tool_name"]
        args = input_data.get("tool_input") or {}
        if tool_name in DENIED_TOOLS:
            return deny(event, f"{tool_name} is not available in this job.")
        if tool_name in ("Read", "Glob", "Grep", "Edit", "Write"):
            for k in PATH_KEYS:
                if k in args and args[k] is not None:
                    r = inside(root, str(args[k]))
                    if r is None:
                        return deny(event, f"{args[k]} is outside this job's folder.")
                    if tool_name in ("Edit", "Write") and is_protected(root, r):
                        return deny(event, f"{args[k]} may not be changed in this job.")
                    if r == root / ".git" or (root / ".git") in r.parents:
                        return deny(event, "The .git folder is off limits.")
            # a Glob pattern is a path pattern (a Grep pattern is a regular expression, checked through path)
            pattern = str(args.get("pattern", "")) if tool_name == "Glob" else ""
            if ".." in pattern or re.match(r"^([A-Za-z]:|[\\/~])", pattern):
                return deny(event, "Glob patterns must stay inside the job's folder: no .., drive or leading slash.")
            return {}
        if tool_name in (GIT_TOOL, "TodoWrite"):
            return {}   # the git tool checks its own arguments (git_argv)
        return deny(event, f"{tool_name} is not available in this job.")

    return fence

SYSTEM_APPEND = """
You are working unattended for a small team that ships free Windows apps for beginners. Nobody \
can answer questions: decide, and write down what you decided and why. You are inside a fresh git \
worktree made for this job; stay in it. You have no shell: use the git tool (status, diff, log, \
show, add, rm, ls-files) and the file tools. You cannot commit or push: leave your changes \
uncommitted, and a reviewer will check and commit them.

Work like this: read the issue and the code it touches; make the smallest complete change that \
meets the issue's "done when"; add or update tests that would fail without the change. You \
cannot build or run tests: read your change carefully instead, \
and list in the hand-over exactly which tests the reviewer should run and what they should show. \
If a command is refused, it is outside your fence: find another way or report it.

Your final message is the hand-over report, in Markdown:
# Hand-over
- **Issue:** the issue, and whether it is fully done or what is left
- **Changes:** each file and what changed, in a line each
- **Tests:** the tests you added or changed, and the commands the reviewer should run
- **Decisions:** anything you chose that the reviewer should know
- **Risks:** what the reviewer should look at hardest
"""


async def run(a) -> int:
    root = pathlib.Path(a.worktree).resolve()
    rules = pathlib.Path(a.rules).read_text(encoding="utf-8") if a.rules else ""
    task = pathlib.Path(a.task_file).read_text(encoding="utf-8")
    log_lines: list[str] = []

    def log(s: str):
        print(s, file=sys.stderr, flush=True)
        log_lines.append(s)

    options = ClaudeAgentOptions(
        cwd=str(root),
        model=a.model,
        effort=a.effort,
        system_prompt={"type": "preset", "preset": "claude_code", "append": SYSTEM_APPEND + "\n" + rules},
        tools=BUILTIN_TOOLS,
        mcp_servers={"git": make_git_server(root, log)},
        allowed_tools=ALLOWED_TOOLS,
        disallowed_tools=DENIED_TOOLS,
        permission_mode="acceptEdits",
        setting_sources=[],
        max_turns=a.max_turns,
        max_budget_usd=a.budget,
        hooks={"PreToolUse": [HookMatcher(matcher=None, hooks=[make_fence(root, log)])]},
    )

    result: ResultMessage | None = None
    last_text = ""
    async for m in query(prompt=task, options=options):
        if isinstance(m, AssistantMessage):
            for b in m.content:
                if isinstance(b, ToolUseBlock):
                    brief = ", ".join(f"{k}={str(v)[:70]!r}" for k, v in (b.input or {}).items() if k != "content")
                    log(f"  {b.name}({brief})")
                elif isinstance(b, TextBlock) and b.text.strip():
                    last_text = b.text
        elif isinstance(m, ResultMessage):
            result = m

    out = pathlib.Path(a.out)
    out.parent.mkdir(parents=True, exist_ok=True)
    if result is None:
        out.write_text("# Hand-over\nThe worker ended without a result.\n", encoding="utf-8", newline="\r\n")
        return 1
    body = result.result or last_text or "(no report)"
    cost = result.total_cost_usd or 0.0
    footer = (
        f"\n\n---\nWorker: {a.model}, effort {a.effort}; {result.num_turns} turns; ended: {result.subtype}"
        f" ({result.terminal_reason or 'n/a'}); about ${cost:.{2 if cost >= 0.1 else 3}f} of API credit (client estimate)."
        f"\nWorktree: {root}\nRefused tool calls: {sum(1 for l in log_lines if 'refused:' in l)}\n"
    )
    out.write_text(body + footer, encoding="utf-8", newline="\r\n")
    print(f"Hand-over: {out}  (about ${cost:.{2 if cost >= 0.1 else 3}f}, {result.subtype})")
    return 0 if result.subtype == "success" and not result.is_error else 1


def main() -> int:
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("--worktree", required=True)
    ap.add_argument("--task-file", required=True)
    ap.add_argument("--rules", default="")
    ap.add_argument("--out", required=True)
    ap.add_argument("--model", default="claude-sonnet-5-5")
    ap.add_argument("--effort", default="high", choices=["low", "medium", "high", "xhigh", "max"])
    ap.add_argument("--max-turns", type=int, default=200)
    ap.add_argument("--budget", type=float, default=10.0, help="Stop at about this many US dollars")
    a = ap.parse_args()
    return asyncio.run(run(a))


if __name__ == "__main__":
    sys.exit(main())
