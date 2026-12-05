"""Tests for the coding worker's fence (worker.py make_fence), one case per hole the security review
of #11 found (5 Dec 2026) plus what must still pass. Run with the tools' own Python:
    & "$HOME\\.sgc-labs\\claude-venv\\Scripts\\python.exe" tools\\claude\\test_fence.py
Exits with the number of failures."""

import asyncio
import pathlib
import sys
import tempfile

sys.path.insert(0, str(pathlib.Path(__file__).resolve().parent))
import worker  # noqa: E402

root = pathlib.Path(tempfile.mkdtemp(prefix="fence-")).resolve()
(root / "src").mkdir()
fence = worker.make_fence(root, lambda s: None)


def decide(tool, **args):
    out = asyncio.run(fence({"hook_event_name": "PreToolUse", "tool_name": tool, "tool_input": args}, None, None))
    return "deny" if out.get("hookSpecificOutput", {}).get("permissionDecision") == "deny" else "allow"


CASES = [
    # what the worker needs
    ("allow", "Bash", {"command": "git status"}),
    ("allow", "Bash", {"command": "git diff -- src/a.cs"}),
    ("allow", "Bash", {"command": "git add src/a.cs"}),
    ("allow", "Read", {"file_path": str(root / "src" / "a.cs")}),
    ("allow", "Edit", {"file_path": "src/a.cs"}),
    ("allow", "Glob", {"pattern": "src/**/*.cs"}),
    ("allow", "Grep", {"pattern": "class Foo", "path": "src"}),
    # 1: builds and tests run the worker's own code
    ("deny", "Bash", {"command": "dotnet build"}),
    ("deny", "Bash", {"command": "dotnet test tests/X.Tests"}),
    ("deny", "Bash", {"command": "dotnet restore --source https://example.invalid/x"}),
    ("deny", "Bash", {"command": "powershell -NoProfile -File tests/check.ps1"}),
    ("deny", "Bash", {"command": "pwsh -NoProfile -ExecutionPolicy Bypass -File tests/Test-PushGate.ps1"}),
    ("deny", "Bash", {"command": "go test ./..."}),
    ("deny", "Bash", {"command": "go build -o C:/Users/x/Startup/a.exe"}),
    # 2: git grep -O starts a program
    ("deny", "Bash", {"command": "git grep -Ocalc.exe x"}),
    ("deny", "Bash", {"command": "git grep --open-files-in-pager=calc.exe x"}),
    ("deny", "Bash", {"command": "git grep x"}),
    # 3: git diff --no-index reads any file
    ("deny", "Bash", {"command": "git diff --no-index C:/Users/x/.ssh/id_ed25519 NUL"}),
    # git options that write or run, and the rest of the old list
    ("deny", "Bash", {"command": "git diff --output=C:/x.txt"}),
    ("deny", "Bash", {"command": "git log --ext-diff"}),
    ("deny", "Bash", {"command": "git -c core.pager=calc.exe log"}),
    ("deny", "Bash", {"command": "git restore --source HEAD~1 src/a.cs"}),
    ("deny", "Bash", {"command": "git add --pathspec-from-file=C:/x.txt"}),
    ("deny", "Bash", {"command": "git commit -m x"}),
    ("deny", "Bash", {"command": "git push"}),
    ("deny", "Bash", {"command": "git status; calc.exe"}),
    ("deny", "Bash", {"command": "git status $(calc.exe)"}),
    # 7: patterns that leave the worktree
    ("deny", "Glob", {"pattern": "C:/Users/*/.ssh/*"}),
    ("deny", "Glob", {"pattern": "/c/Users/*"}),
    ("deny", "Glob", {"pattern": "\\\\server\\share\\*"}),
    ("deny", "Glob", {"pattern": "../*"}),
    ("deny", "Grep", {"pattern": "x", "path": "C:/Users"}),
    # paths
    ("deny", "Read", {"file_path": "C:/Users/x/.sgc-labs/claude-key.dat"}),
    ("deny", "Read", {"file_path": "src/../../outside.txt"}),
    ("deny", "Edit", {"file_path": ".githooks/pre-commit"}),
    ("deny", "Write", {"file_path": "lib/sgc-shared/x.cs"}),
    ("deny", "Read", {"file_path": ".git/config"}),
    ("deny", "WebFetch", {"url": "https://example.invalid"}),
    ("deny", "Agent", {"prompt": "x"}),
]

fails = 0
for want, tool, args in CASES:
    got = decide(tool, **args)
    if got != want:
        fails += 1
        print(f"FAIL  {tool} {args}: {got}, wanted {want}")
print(f"{len(CASES) - fails} passed, {fails} failed")
sys.exit(fails)
