"""A fenced-in coding worker on the Claude Agent SDK, paid from the API credits (#11).

Run by Invoke-ClaudeWorker.ps1, which makes a fresh git worktree for the job, puts the key in
ANTHROPIC_API_KEY for this process only, and points CLAUDE_CONFIG_DIR at a folder of its own so
the worker never sees the person's Claude login, settings, hooks or memory.

The fence (a PreToolUse hook; a hook's deny holds in every permission mode):
- Read, Glob, Grep, Edit, Write: only inside the job's worktree, never .git, .githooks or the
  library submodule (changes to the library belong in its own repository).
- Bash: only git read and stage commands, one at a time: no ; & | ` $( > <, and no option that
  runs a program, writes a file or reads outside the worktree (--no-index, -O, --output, ...).
  No builds or tests: a build or test runs code the worker wrote, as the person, outside any
  fence (security review of #11, 5 Dec 2026). The reviewer reads the changes first, then builds
  and runs the checks. No commit, no push, no network, no service or process control.
- No web tools, no subagents, no questions to a person (there is nobody to answer).
The worker leaves its changes uncommitted; a person or agent reviews them and commits them signed.
"""

from __future__ import annotations

import argparse
import asyncio
import os
import pathlib
import re
import sys

from claude_agent_sdk import (
    AssistantMessage,
    ClaudeAgentOptions,
    HookMatcher,
    ResultMessage,
    TextBlock,
    ToolUseBlock,
    query,
)

ALLOWED_TOOLS = ["Read", "Glob", "Grep", "Edit", "Write", "Bash", "TodoWrite"]
DENIED_TOOLS = ["WebFetch", "WebSearch", "Agent", "Task", "AskUserQuestion", "NotebookEdit",
                "Skill", "Monitor", "ExitPlanMode"]

BASH_ALLOW = [re.compile(p, re.IGNORECASE) for p in (
    r"^git (status|diff|log|show|add|rm|mv|restore|ls-files|blame|rev-parse|branch --show-current)( |$)",
)]
BASH_FORBIDDEN_CHARS = re.compile(r"[;&|`<>\r\n]|\$\(")
BASH_FORBIDDEN_WORDS = re.compile(
    r"(--output|--exec|--ext-diff|--textconv|--no-index|--open-files-in-pager|(^| )-O|-c |core\.|"
    r"--git-dir|--work-tree|--source|--pathspec-from-file|\bpush\b|\bcommit\b|\bconfig\b)",
    re.IGNORECASE,
)
PATH_KEYS = ("file_path", "path", "notebook_path")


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


def make_fence(root: pathlib.Path, log):
    protected = [root / ".git", root / ".githooks", root / "lib" / "sgc-shared"]

    def deny(event: str, why: str):
        log(f"  refused: {why}")
        return {"hookSpecificOutput": {"hookEventName": event, "permissionDecision": "deny",
                                       "permissionDecisionReason": why}}

    async def fence(input_data, tool_use_id, context):
        event = input_data["hook_event_name"]
        tool = input_data["tool_name"]
        args = input_data.get("tool_input") or {}
        if tool in DENIED_TOOLS:
            return deny(event, f"{tool} is not available in this job.")
        if tool in ("Read", "Glob", "Grep", "Edit", "Write"):
            for k in PATH_KEYS:
                if k in args and args[k] is not None:
                    r = inside(root, str(args[k]))
                    if r is None:
                        return deny(event, f"{args[k]} is outside this job's folder.")
                    if tool in ("Edit", "Write") and any(r == p or p in r.parents for p in protected):
                        return deny(event, f"{args[k]} may not be changed in this job.")
                    if r == root / ".git" or (root / ".git") in r.parents:
                        return deny(event, "The .git folder is off limits.")
            pattern = str(args.get("pattern", "")) if tool in ("Glob", "Grep") else ""
            if ".." in pattern or re.match(r"^([A-Za-z]:|[\\/~])", pattern):
                return deny(event, "Patterns must stay inside the job's folder: no .., drive or leading slash.")
            return {}
        if tool == "Bash":
            cmd = str(args.get("command", "")).strip()
            if BASH_FORBIDDEN_CHARS.search(cmd):
                return deny(event, "One command at a time: no ; & | ` $( > < or line breaks.")
            if BASH_FORBIDDEN_WORDS.search(cmd):
                return deny(event, "That command or option is not allowed in this job.")
            if not any(p.search(cmd) for p in BASH_ALLOW):
                return deny(event, "Only git read and stage commands are allowed: no builds or tests "
                                   "(the reviewer runs them after reading your changes).")
            return {}
        if tool == "TodoWrite":
            return {}
        return deny(event, f"{tool} is not available in this job.")

    return fence


SYSTEM_APPEND = """
You are working unattended for a small team that ships free Windows apps for beginners. Nobody \
can answer questions: decide, and write down what you decided and why. You are inside a fresh git \
worktree made for this job; stay in it. You cannot commit or push: leave your changes \
uncommitted, and a reviewer will check and commit them.

Work like this: read the issue and the code it touches; make the smallest complete change that \
meets the issue's "done when"; add or update tests that would fail without the change. You \
cannot build or run tests (only git read and stage commands): read your change carefully instead, \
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
        tools=ALLOWED_TOOLS,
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
