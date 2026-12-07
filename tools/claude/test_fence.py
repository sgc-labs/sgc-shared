# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
"""Tests for the coding worker's fence (worker.py): the hook on the file tools, and the git tool's own
checks, one case for each hole the two security reviews of #11 found (5 Dec 2026), plus what must
still work. Run with the tools' own Python:
    & "$HOME\\.sgc-labs\\claude-venv\\Scripts\\python.exe" tools\\claude\\test_fence.py
Exits with the number of failures. Its scratch repository is under $HOME\\.sgc-labs and is removed."""

import asyncio
import os
import pathlib
import shutil
import subprocess
import sys
import uuid

sys.path.insert(0, str(pathlib.Path(__file__).resolve().parent))
import worker  # noqa: E402

fails = 0


def check(label, got, want):
    global fails
    if got != want:
        fails += 1
        print(f"FAIL  {label}: {got}, wanted {want}")


scratch = pathlib.Path.home() / ".sgc-labs" / ("fence-test-" + uuid.uuid4().hex[:8])
try:
    scratch.mkdir(parents=True)
    root = scratch.resolve()
    git = ["git", "-c", "user.name=t", "-c", "user.email=", "-c", "commit.gpgsign=false"]
    subprocess.run(git + ["init", "-q"], cwd=root, check=True)
    (root / "src").mkdir()
    (root / "src" / "a.cs").write_text("class A {}\n", encoding="utf-8")
    (root / "tools").mkdir()
    (root / "tools" / "Test-PersonalData.ps1").write_text("exit 0\n", encoding="utf-8")
    (root / ".githooks").mkdir()
    (root / ".githooks" / "pre-commit").write_text("#!/bin/sh\n", encoding="utf-8")
    (root / ".gitattributes").write_text("* text=auto\n", encoding="utf-8")
    protected_files = ["tools/Test-PersonalData.ps1", ".githooks/pre-commit", ".gitattributes"]
    subprocess.run(git + ["add", "."], cwd=root, check=True)
    subprocess.run(git + ["commit", "-q", "-m", "x", "--no-verify"], cwd=root, check=True)
    fence = worker.make_fence(root, lambda s: None)

    def hook(tool, **args):
        out = asyncio.run(fence({"hook_event_name": "PreToolUse", "tool_name": tool, "tool_input": args}, None, None))
        return "deny" if out.get("hookSpecificOutput", {}).get("permissionDecision") == "deny" else "allow"

    # ---- the hook on the built-in tools
    for want, tool, args in [
        ("allow", "Read", {"file_path": str(root / "src" / "a.cs")}),
        ("allow", "Edit", {"file_path": "src/a.cs"}),
        ("allow", "Glob", {"pattern": "src/**/*.cs"}),
        ("allow", "Grep", {"pattern": r"\bclass\s+A\b", "path": "src"}),   # a regular expression, not a path
        ("allow", "Grep", {"pattern": "/// <summary>"}),
        ("allow", worker.GIT_TOOL, {"op": "status"}),
        ("deny", "Bash", {"command": "git status"}),                        # no shell at all
        ("deny", "Bash", {"command": "git rev-parse --sq-quote $ANTHROPIC_API_KEY"}),
        ("deny", "BashOutput", {}),
        ("deny", "Glob", {"pattern": "C:/Users/*/.ssh/*"}),
        ("deny", "Glob", {"pattern": "/c/Users/*"}),
        ("deny", "Glob", {"pattern": "~/*"}),
        ("deny", "Glob", {"pattern": "\\\\server\\share\\*"}),
        ("deny", "Glob", {"pattern": "../*"}),
        ("deny", "Grep", {"pattern": "x", "path": "C:/Users"}),
        ("deny", "Read", {"file_path": "C:/Users/x/.sgc-labs/claude-key.dat"}),
        ("deny", "Read", {"file_path": "src/../../outside.txt"}),
        ("deny", "Read", {"file_path": ".git/config"}),
        ("deny", "Edit", {"file_path": ".githooks/pre-commit"}),
        ("deny", "Write", {"file_path": "lib/sgc-shared/x.cs"}),
        ("deny", "Write", {"file_path": ".gitattributes"}),
        ("deny", "Write", {"file_path": ".lfsconfig"}),
        ("deny", "Write", {"file_path": ".gitmodules"}),
        ("deny", "Edit", {"file_path": "tools/Test-PersonalData.ps1"}),
        ("deny", "WebFetch", {"url": "https://example.invalid"}),
        ("deny", "Agent", {"prompt": "x"}),
        ("deny", "NewToolNobodyListed", {}),
    ]:
        check(f"hook {tool} {args}", hook(tool, **args), want)

    # ---- the git tool's own checks: argv built, or refused
    def argv(**a):
        try:
            return worker.git_argv(root, a)
        except worker.Refused:
            return "refused"

    for label, a in [
        ("unknown op", {"op": "commit"}), ("push", {"op": "push"}), ("restore", {"op": "restore"}),
        ("blame", {"op": "blame"}), ("grep", {"op": "grep"}), ("mv", {"op": "mv"}), ("config", {"op": "config"}),
        ("diff outside path (implicit --no-index)", {"op": "diff", "paths": ["C:/Users/x/.ssh/id_ed25519", "src/a.cs"]}),
        ("diff home path", {"op": "diff", "paths": ["~/.ssh/id_ed25519"]}),
        ("diff climbing path", {"op": "diff", "paths": ["../x"]}),
        ("option as a path", {"op": "diff", "paths": ["--no-index"]}),
        ("short option as a path", {"op": "add", "paths": ["-s"]}),
        ("pathspec from file", {"op": "add", "paths": ["--pathspec-from-file=C:/x"]}),
        ("pathspec magic", {"op": "ls-files", "paths": [":(top)"]}),
        ("line break in a path", {"op": "add", "paths": ["src/a.cs\n--global"]}),
        ("add into .githooks", {"op": "add", "paths": [".githooks/pre-commit"]}),
        ("rm the hook's script", {"op": "rm", "paths": ["tools/Test-PersonalData.ps1"]}),
        ("add .gitattributes", {"op": "add", "paths": [".gitattributes"]}),
        ("add inside .git", {"op": "add", "paths": [".git/config"]}),
        ("rm the library", {"op": "rm", "paths": ["lib/sgc-shared"]}),
        ("add with no path", {"op": "add"}),
        ("rev that is an option", {"op": "show", "rev": "--output=C:/x"}),
        ("rev with a path", {"op": "show", "rev": "HEAD:C:/x"}),
        ("rev with a range", {"op": "log", "rev": "HEAD..origin/main"}),
        ("diff with a rev", {"op": "diff", "rev": "HEAD"}),
        ("log count too big", {"op": "log", "count": 100000}),
        ("log count not a number", {"op": "log", "count": "5; calc"}),
        ("paths not a list", {"op": "add", "paths": "src/a.cs"}),
        # sgc-shared#20: a folder that holds a protected path, or a glob git would expand onto one
        ("rm the whole job folder", {"op": "rm", "paths": ["."]}),
        ("rm the folder the hook's script is in", {"op": "rm", "paths": ["tools"]}),
        ("rm the folder the library is in", {"op": "rm", "paths": ["lib"]}),
        ("rm a folder that climbs back to itself", {"op": "rm", "paths": ["tools/../tools"]}),
        ("rm the folder in another case", {"op": "rm", "paths": ["TOOLS"]}),
        ("rm everything by glob", {"op": "rm", "paths": ["*"]}),
        ("rm git's files by glob", {"op": "rm", "paths": [".git*"]}),
        ("rm the hook's script by glob", {"op": "rm", "paths": ["tools/Test-Personal*"]}),
        ("rm by one-letter glob", {"op": "rm", "paths": ["?ools/*"]}),
        ("add the whole job folder", {"op": "add", "paths": ["."]}),
    ]:
        check(f"git {label}", argv(**a), "refused")
    for label, a in [("status", {"op": "status"}), ("diff", {"op": "diff", "paths": ["src/a.cs"]}),
                     ("diff cached stat", {"op": "diff", "cached": True, "stat": True}),
                     ("log", {"op": "log", "count": 5, "rev": "HEAD~0"}), ("show", {"op": "show", "rev": "HEAD", "stat": True}),
                     ("add", {"op": "add", "paths": ["src/a.cs"]}), ("ls-files", {"op": "ls-files", "paths": ["src"]}),
                     ("rm of a plain file", {"op": "rm", "paths": ["src/a.cs"]}), ("add of a plain folder", {"op": "add", "paths": ["src"]}),
                     ("ls-files of the whole folder", {"op": "ls-files", "paths": ["."]}), ("diff of the whole folder", {"op": "diff", "paths": ["."]})]:
        got = argv(**a)
        check(f"git {label} allowed", "refused" if got == "refused" else "built", "built")
        if got != "refused":
            check(f"git {label} has the fixed safety options",
                  all(o in got for o in ("--no-pager", "--literal-pathspecs", "core.hooksPath=" + os.devnull, "diff.external=")), True)
    check("diff and show never run external diff or textconv",
          all(o in argv(op="show") for o in ("--no-ext-diff", "--no-textconv")) and all(o in argv(op="diff") for o in ("--no-ext-diff", "--no-textconv")), True)

    # ---- git's environment
    os.environ["ANTHROPIC_API_KEY"] = "sk-test-not-a-key"
    os.environ["GH_TOKEN"] = "x"
    env = worker.git_env()
    check("no API key in git's environment", "ANTHROPIC_API_KEY" in env, False)
    check("no GitHub token in git's environment", "GH_TOKEN" in env, False)
    check("no system or global git settings", (env.get("GIT_CONFIG_NOSYSTEM"), env.get("GIT_CONFIG_GLOBAL")), ("1", os.devnull))
    check("no LFS downloads", env.get("GIT_LFS_SKIP_SMUDGE"), "1")

    # ---- real runs in the scratch repository
    (root / "src" / "a.cs").write_text("class A { int x; }\n", encoding="utf-8")
    check("git diff shows the change", "int x" in worker.run_git(root, {"op": "diff"}), True)
    check("git add then status", worker.run_git(root, {"op": "add", "paths": ["src/a.cs"]}) is not None
          and "M  src/a.cs" in worker.run_git(root, {"op": "status"}), True)
    check("git log lists the commit", " x" in worker.run_git(root, {"op": "log", "count": 1}), True)
    check("a glob is only itself to git (literal pathspecs)", "src/a.cs" in worker.run_git(root, {"op": "ls-files", "paths": ["*"]}), False)
    check("a plain folder is still listed", "src/a.cs" in worker.run_git(root, {"op": "ls-files", "paths": ["src"]}), True)
    for paths in (["."], ["tools"], ["*"], [".git*"], ["tools/Test-Personal*"], ["?ools/*"], ["tools/../tools"]):
        try:
            worker.run_git(root, {"op": "rm", "paths": paths})
            check(f"real rm {paths} refused", "ran", "refused")
        except worker.Refused:
            pass
    worker.run_git(root, {"op": "rm", "paths": ["[t]ools"]})   # allowed: [ and ] may be in a real name, and to git it is only that name
    status = worker.run_git(root, {"op": "status"})
    check("no protected file staged for deletion after the refused calls", any(f in status for f in protected_files), False)
    check("every protected file still in place", all((root / f).is_file() for f in protected_files), True)
finally:
    def unlock(fn, path, _):   # git makes its object files read-only on Windows
        os.chmod(path, 0o666)
        fn(path)
    shutil.rmtree(scratch, onerror=unlock)
    check("scratch repository removed", scratch.exists(), False)

print(f"{'passed' if not fails else str(fails) + ' failed'}")
sys.exit(fails)
