# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
"""A read-only Opus review of the changes since a base commit, with the user's own API key.

Run by Invoke-ClaudeReview.ps1, which puts the key in ANTHROPIC_API_KEY for this process only.

What the reviewer can do: read the diff it is given, list and read the repository's tracked
files (submodules included), search them, and read a file as it was at the base commit. It
cannot write, run or fetch anything. Tracked files only: what git tracks is what GitHub holds,
so nothing private on the PC (untracked notes, keys, the bridge's files) is in reach, and key-like
files are refused even when tracked. The diff leaves the same key-like files out, in the
repository and in each submodule it changes, so a key committed on the branch is not sent; the
list of changed files leaves them out too and gives only their number. A key-like file's content under
another name is not sent either: moved or copied, in the change or in any one of its commits, or 16
characters in a row of it with no space among them, a whole line of 20 or more, or a whole value of 8 or
more after a name (class Marks says what does not count). That goes for the key-like files of the
repository and of every submodule the change moves, and for those the checkouts hold but no commit does.
A value cut into shorter pieces or encoded another way is not recognised. Key or token text anywhere in a file the diff shows is not sent: the review stops, or the
tool does not show that file. git runs without the API key in its environment.

The report is Markdown. Every finding must name a file and line and a concrete failure, and the
person or agent pushing checks each one before acting on it: this is a second pair of eyes, not
a gate.
"""

from __future__ import annotations

import argparse
import fnmatch
import hashlib
import itertools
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
from gitenv import git_env  # noqa: E402

# Normal prices per million tokens: input, output, cache read, cache write (5-minute). bulk.py has the batch
# prices, half of these. From platform.claude.com/docs/en/about-claude/pricing, read on 22 Dec 2026. Only for
# the estimate printed at the end; the Console's usage page is the real bill.
PRICES = {
    "claude-opus-5-6": (4.00, 20.00, 0.20, 5.00),
    "claude-sonnet-5-6": (2.00, 10.00, 0.10, 2.50),
    "claude-fable-5-2": (8.00, 40.00, 0.20, 10.00),
}

# Key-like files, by name. Every name the audit runner refuses (Invoke-AgyAudit.ps1, $SecretNames) is here
# too, and test_review.py checks that it stays so. Letter case is ignored.
SECRET_EXTS = ("clixml", "pfx", "p12", "pem", "key", "snk", "keystore", "jks", "kdbx", "dat", "ppk", "p8", "pvk",
               "publishsettings", "env")
SECRET_COPIES = ("", ".bak", ".old", ".orig", ".backup", ".save", ".tmp", "~")  # a key's copy is a key
SECRET_STEMS = ("id_rsa", "id_dsa", "id_ecdsa", "id_ed25519", "secret_id_key", "secret_onion_key")
SECRET_FILES = (".npmrc", ".netrc", ".git-credentials", ".envrc", "credentials.json", "secrets.json")
SECRET_FOLDERS = (".env", "authorized_clients")  # a file of that name, and everything inside a folder of it

BLOCKED = [
    re.compile(p, re.IGNORECASE)
    for p in (
        r"(^|/)\.git(/|$)",
        r"\.(" + "|".join(SECRET_EXTS) + r")(" + "|".join(re.escape(c) for c in SECRET_COPIES if c) + r")?$",
        r"(^|/)(" + "|".join(SECRET_STEMS) + r")[^/]*$",
        r"_secret_key$",
        r"(^|/)(" + "|".join(re.escape(n) for n in SECRET_FILES) + r")$",
        r"(^|/)(" + "|".join(re.escape(n) for n in SECRET_FOLDERS) + r")(/|$)",
        r"(^|/)\.env\.",
    )
]

# The same files as git pathspecs, which leave them out of the diff. git never tracks a path through a
# .git folder, so the first pattern has no counterpart here. A glob's * stops at a /, so a file inside a
# folder named .env or .env.<anything> needs its own line. test_review.py checks that both lists block the
# same names.
BLOCKED_DIFF = [
    f":(exclude,icase,glob){g}"
    for g in (
        *(f"**/*.{ext}{c}" for ext in SECRET_EXTS for c in SECRET_COPIES),
        *(f"**/{s}*" for s in SECRET_STEMS),
        "**/*_secret_key",
        *(f"**/{n}" for n in SECRET_FILES),
        *(f"**/{n}" for n in SECRET_FOLDERS),
        *(f"**/{n}/**" for n in SECRET_FOLDERS),
        "**/.env.*",
        "**/.env.*/**",
    )
]

# Text that is a private key or an access token, whatever file it is in: the audit runner's $SecretText
# (test_review.py checks it is here word for word), then a Tor relay's or onion service's ed25519 key.
# Nothing that matches is sent: not in the diff, the log or a file a tool reads.
SECRET_TEXT = re.compile(
    r"---- ?BEGIN [A-Z0-9 ]*PRIVATE KEY( BLOCK)? ?----|PuTTY-User-Key-File-[0-9]+:|sk-ant-[A-Za-z0-9_-]{10,}|gh[pousr]_[A-Za-z0-9_]{30,}|npm_[A-Za-z0-9]{30,}|github_pat_[A-Za-z0-9_]{30,}|AKIA[0-9A-Z]{16}|AIza[0-9A-Za-z_-]{30,}"
    r"|== ed25519v1-secret: type[0-9]+ ==",
    re.IGNORECASE,
)
HIDDEN = "That file holds text that looks like a private key or an access token, so it is not shown."

ZERO = re.compile(r"^0+$")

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


def git(repo: pathlib.Path, *args: str, check: bool = True, stdin: str = "") -> str:
    r = subprocess.run(
        ["git", "-C", str(repo), *args],
        input=stdin,
        capture_output=True,
        text=True,
        encoding="utf-8",
        errors="replace",
        env=git_env(),
    )
    if check and r.returncode != 0:
        raise SystemExit(f"git {' '.join(args)} failed: {r.stderr.strip()}")
    return r.stdout


def git_ok(repo: pathlib.Path, *args: str) -> bool:
    return subprocess.run(["git", "-C", str(repo), *args], capture_output=True, env=git_env()).returncode == 0


MOVE_FLAGS = ["--name-status", "-z", "--no-ext-diff", "-M", "-C", "--find-copies-harder", "-l0"]
STATUS = re.compile(r"[ACDMRTUXB][0-9]*")


def refuse_moves(repo: pathlib.Path, old: str, new: str, prefix: str = "") -> None:
    """Refuse when a key-like file is renamed or copied to an ordinary name: the diff would show it whole as
    an added file, its old name being left out. Looked for across the whole change and in each commit of it,
    since a file added and then moved inside the change shows in the whole change as an ordinary added file.
    Every file counts as a copy source (--find-copies-harder), not only changed ones, and no file count stops
    the search (-l0). A move git does not pair is caught by refuse_content, which goes by content."""
    lists = [git(repo, "diff", *MOVE_FLAGS, old, new, "--", ".")]
    lists.append(git(repo, "log", "--format=", *log_flags(), *MOVE_FLAGS, span_of(repo, old, new), "--", "."))
    for listing in lists:
        fields = [f for f in listing.split("\0")]
        i = 0
        while i < len(fields):
            status = fields[i].strip("\n")
            if not status:
                i += 1
                continue
            if not STATUS.fullmatch(status):
                raise SystemExit(f"git listed a change this script cannot read ({status[:40]!r}). Nothing was sent.")
            if status[:1] in ("R", "C"):
                if i + 2 >= len(fields):
                    raise SystemExit("git listed a move this script cannot read. Nothing was sent.")
                src, dst = fields[i + 1], fields[i + 2]
                if is_blocked(src) and not is_blocked(dst):
                    raise SystemExit(f"{prefix}{dst} was moved or copied from {prefix}{src}, which looks like a secret file. Nothing was sent.")
                i += 3
            else:
                i += 2


WINDOW = 16  # this many characters in a row of a value in a key-like file, found in the diff, count as its text
SHORT_VALUE = 8  # a whole value after a name this long, found whole in the diff, counts too
WHOLE_LINE = 20  # and so does a whole line this long, whatever it holds
READ_CAP = 1 << 20  # larger files are not read for their text
# a run of text a value can be cut to: no space, quote or angle bracket, so a value is found however it is quoted
TOKEN = re.compile("[^\\s\"'`<>\\x00-\\x1f\\x7f\\ufffd]{%d,}" % WINDOW)
SQUASH = re.compile("[\\s\"'`]+")
# NAME=value, NAME: value and "name": "value", anywhere in a line, a commented-out one and each of a line's too; and the pairs of a .netrc
# (400 characters of the value are enough to know it by: a longer one is found by its windows)
ASSIGN = re.compile(r"""(?<![\w.\-])(?=["']?([A-Za-z_][\w.\-]*)["']?\s*[:=]\s*(\S.{0,400}))""")
ELEMENT = re.compile(r"""<([\w:.\-]{1,100})(?:\s[^<>]{0,400}?\b(?:N|name|key)=["']([^"'<>]{1,100})["'])?[^<>]{0,400}>([^<>]+)<""")  # <name>value</name>, <S N="name">value</S>
PAIR = re.compile(r"(?i)(?<![\w.\-])(login|password|passwd|pwd|account|token|secret)\s+(\S+)")
URL_LOGIN = re.compile(r"://[^\s:/@]*:([^\s/@]+)@")
ARMOUR = re.compile(r"-----(?:BEGIN|END)\b[A-Z0-9 \-]*-----|^\s*-----(?:BEGIN|END)\b[A-Z0-9 \-]*$")  # says what the file is, not what it holds
SECRET_NAME = re.compile(r"(?i)pass|pwd|psk|secret|token|key|cred|auth|login|private|seed|session(?!_(?:driver|store|name|timeout|lifetime))|cookie|jwt|bearer|salt|signing|signature|hash|hook|conn(?![a-z])|connection(?!s)|(?<!de)(?<!as)sign(?:in)?(?![a-z])|dsn|phrase|licen[cs]e|serial|pin(?![a-z])|pin_?code|(?:^|[_.\-])(?:pw|pat|sig|otp|code)(?:$|[_.\-])")
# a value that says nothing by itself unless its name says it is a secret: a word, a version, a host's name or a media type
PLAIN_VALUE = re.compile(r"[A-Za-z]{1,15}|(?:text|application|image|audio|video|font|multipart)/[a-z][a-z0-9.+\-]{1,40}|v?\d{1,5}(?:\.\d{1,5}){1,3}|(?=.{1,60}$)(?:(?:[a-z][a-z\-]*\.)+[a-z]{2,10}|(?:(?=[^.])[a-z\-]*\d{0,3}[a-z\-]*\.)+(?:com|net|org|io|dev|app|cloud|edu|gov|local|lan|internal|example|test)(?:\.[a-z]{2})?)")
CAPITALS = r"(?![A-Z0-9_]*\d_?[A-Z][A-Z_]*\d)[A-Z]+\d{0,3}(?:_(?:[A-Z]+\d{0,3}|\d{1,2}))+"  # a setting's or a variable's name: AWS_S3_BUCKET, not AB12CD34_EF56 or ABCD12_EFGH34
# a site's own address with nothing after it, .NET's own type names and a NAME_IN_CAPITALS are not values of the file
COMMON = re.compile(r"https?://[a-z0-9.\-]{1,60}(?::\d+)?/?|(?:System|Microsoft)(?:\.[A-Za-z]{1,40}){1,6}|" + CAPITALS)
# a site's name in an address with no login in it; what follows it may be a secret
SITE = re.compile(r"https?://[A-Za-z0-9.\-]+(?::\d+)?(?=[/?#,;)\]}]|$)")
# the name a setting's value follows (in .npmrc after the registry's address), which code may well use
NAME = re.compile(r"(?://[^\s=]*:)?([A-Za-z_][\w.\-]*)[=:](?!/)(?=[^=])")
# a "name" that mixes capitals, small letters and digits, or is long with a digit and not a NAME_IN_CAPITALS, is as likely a value
# with = or : in it
MIXED = re.compile(rf"(?!{CAPITALS}$)(?:(?=.*[a-z])(?=.*[A-Z])(?=.*\d)|(?=.*\d).{{16}})")


def blobs(repo: pathlib.Path, ids) -> dict:
    """The contents of these blobs, read in one go (git cat-file --batch)."""
    ids = sorted(set(ids))
    if not ids:
        return {}
    r = subprocess.run(["git", "-C", str(repo), "cat-file", "--batch"], input=("\n".join(ids) + "\n").encode(),
                       capture_output=True, env=git_env())
    if r.returncode != 0:
        raise SystemExit(f"git cat-file failed: {r.stderr.decode(errors='replace').strip()}. Nothing was sent.")
    out, data, pos = {}, r.stdout, 0
    for want in ids:
        end = data.index(b"\n", pos)
        head = data[pos:end].decode(errors="replace").split()
        if len(head) != 3 or head[0] != want:
            raise SystemExit(f"git could not give the content of {want[:12]}. Nothing was sent.")
        size = int(head[2])
        out[want] = data[end + 1:end + 1 + size]
        pos = end + 2 + size
    return out


def as_text(data: bytes) -> str:
    # a byte-order mark is not part of the first line, and UTF-16 text of plain characters reads as itself
    return data.decode("utf-8", errors="replace").replace("\0", "").removeprefix("\ufeff").removeprefix("\ufffd\ufffd")


def readings(data: bytes) -> list:
    """A key-like file's text as each encoding it may be in reads it: UTF-8, and UTF-16 where its first bytes say so,
    or Windows-1252 where it is not UTF-8 (a password with a letter outside ASCII, saved by an older editor)."""
    out = [as_text(data)]
    if data[:2] in (b"\xff\xfe", b"\xfe\xff"):
        out.append(data.decode("utf-16", errors="replace"))
    elif "\ufffd" in out[0]:
        out.append(data.decode("cp1252", errors="replace"))
    return out


def log_flags() -> list:
    # every commit of every side (no history simplification), each merge against each parent, whatever
    # log.diffMerges says (-m alone takes its format from it)
    return ["--full-history", "--diff-merges=separate"]


def secret_ids(repo: pathlib.Path, old: str, new: str, span: str, prefix: str = "") -> dict:
    """Every blob a key-like path holds at the base, at the end, or in any commit between, with that path:
    what may not be sent under any name. A submodule at a key-like path is not a blob and is left out."""
    ids = {}
    for tree in (old, new):
        for entry in git(repo, "ls-tree", "-r", "-z", "--full-tree", tree).split("\0"):
            meta, _, path = entry.partition("\t")
            parts = meta.split()
            if len(parts) == 3 and parts[1] == "blob" and is_blocked(path):
                ids.setdefault(parts[2], prefix + path)
    fields = git(repo, "log", "--format=", "--raw", "-z", "--no-abbrev", *log_flags(), "--no-renames", span, "--", ".").split("\0")
    i = 0
    while i < len(fields):
        meta = fields[i].strip("\n")
        if not meta.startswith(":"):
            i += 1
            continue
        path = fields[i + 1] if i + 1 < len(fields) else ""
        if is_blocked(path):
            head = meta[1:].split()
            for mode, x in zip(head[0:2], head[2:4]):
                if mode != "160000" and not ZERO.match(x):
                    ids.setdefault(x, prefix + path)
        i += 2
    return ids


def checkout_secrets(repo: pathlib.Path, prefix: str = "") -> list:
    """The key-like files as the checkout and the index hold them now, committed or not: those git does not
    track, ignored ones included (a .env beside the code), those only staged, and edits not yet committed:
    (name, blob id, content). Their content may not be sent under a tracked name either. A file in the
    checkout larger than READ_CAP, or one that cannot be read, is left out. Every submodule checked out
    under it counts, moved by the change or not."""
    found, staged = [], {}
    for entry in git(repo, "ls-files", "-s", "-z").split("\0"):
        meta, _, path = entry.partition("\t")
        parts = meta.split()
        if len(parts) == 3 and parts[0] == "160000":
            if (repo / path / ".git").exists() and git_ok(repo / path, "rev-parse", "--git-dir"):
                found += checkout_secrets(repo / path, f"{prefix}{path}/")
        elif len(parts) == 3 and is_blocked(path):
            staged.setdefault(parts[1], path)
    for x, data in blobs(repo, staged).items():
        found.append((prefix + staged[x], x, data))
    kind = object_format(repo)
    listed = {p: " (not in git)" for p in git(repo, "ls-files", "-o", "-z").split("\0") if p and is_blocked(p)}
    listed.update({p: "" for p in staged.values()})
    for name, note in listed.items():
        f = repo / name
        try:
            if not f.is_file() or f.stat().st_size > READ_CAP:
                continue
            data = f.read_bytes()
        except OSError:
            continue
        found.append((f"{prefix}{name}{note}", blob_id(kind, data), data))
    return found


def blob_id(kind: str, data: bytes) -> str:
    """The id git gives this content; kind is the repository's object format (sha1 or sha256)."""
    return hashlib.new(kind, b"blob %d\0" % len(data) + data).hexdigest()


def object_format(repo: pathlib.Path) -> str:
    return git(repo, "rev-parse", "--show-object-format").strip()


def says_nothing(key: str, value: str) -> bool:
    """Whether a value (each part of it, where commas part it) is one anyone may write: COMMON, or PLAIN_VALUE
    after a name. After a name that says it is a secret, only a site's address is."""
    parts = [p.strip("\"'` ") for p in value.rstrip(",;").split(",")]
    if key and SECRET_NAME.search(key):
        return all(SITE.fullmatch(p.rstrip("/")) for p in parts)
    return all(COMMON.fullmatch(p) or (key and PLAIN_VALUE.fullmatch(p)) for p in parts)


def squash(text: str) -> str:
    return SQUASH.sub("", text)


class Marks:
    """What of the key-like files' text the diff may not hold, each mark with the file it is from: every
    WINDOW characters in a row that no space, quote or angle bracket breaks; each whole line of WHOLE_LINE
    characters or more, its spaces and quotes aside; and each whole value of SHORT_VALUE characters or more
    after a name (or alone in its file). PEM armour, a setting's name and a web address's site do not count; nor,
    unless after a name that says it is a secret, does a .NET type name, a NAME_IN_CAPITALS, a plain word, a
    version or a host name."""

    def __init__(self):
        # lines and short by how each mark starts, so a long text is gone through once, not once for each
        self.windows, self.lines, self.short = {}, {}, {}

    def add(self, name: str, text: str) -> None:
        lines = [ARMOUR.sub(" ", line).strip().strip("\x1a") for line in text.splitlines()]
        lines = [line for line in lines if line]
        for line in lines:
            for tok in TOKEN.findall(line):
                named = NAME.match(tok)
                if named and MIXED.match(named.group(1)):
                    named = None
                value = tok[named.end():] if named else tok
                if not says_nothing(named.group(1) if named else "", value):
                    for piece in SITE.split(value):
                        for i in range(len(piece) - WINDOW + 1):
                            self.windows.setdefault(piece[i:i + WINDOW], name)
            if any(ord(c) < 32 and c != "\t" for c in line):
                continue  # a binary file's bytes: what looks like a name and a value there is chance
            if len(lines) == 1 and not re.search(r"\s", line):
                self.value(name, "", line)
            for whole in {line, line.lstrip("#;/ \t")}:
                named = NAME.match(whole)
                if len(whole) >= WHOLE_LINE and not (named and says_nothing(named.group(1), whole[named.end():].strip())):
                    self.keep(self.lines, squash(whole), name)
            for m in ELEMENT.finditer(line):
                self.value(name, m.group(2) or m.group(1), m.group(3))
            for m in ASSIGN.finditer(line):
                rest = m.group(2).strip().rstrip(",;")
                self.value(name, m.group(1), rest)
                self.value(name, m.group(1), re.split(r"""[\s,;&]|(?<=.)["']""", rest.strip("\"'"))[0])
            for m in PAIR.finditer(line):
                self.value(name, m.group(1), m.group(2))
            for m in URL_LOGIN.finditer(line):
                self.value(name, "password", m.group(1))

    @staticmethod
    def keep(kept: dict, mark: str, name: str) -> None:
        kept.setdefault(mark[:SHORT_VALUE], {}).setdefault(mark, name)

    def value(self, name: str, key: str, value: str) -> None:
        value = value.strip().strip("\"'`")
        if len(value) < SHORT_VALUE or says_nothing(key, value):
            return
        if len(value) >= WINDOW and re.search(r"\s", value):
            self.keep(self.lines, squash(value), name)
        else:
            self.keep(self.short, value, name)

    def found_in(self, text: str) -> dict:
        """The marks in this text (whole lines and pieces with its spaces, quotes and line ends aside, so a value
        wrapped over lines is found), each with the key-like file it is from."""
        packed, found = squash(text), {}
        for i in range(len(packed) - WINDOW + 1):
            piece = packed[i:i + WINDOW]
            if piece in self.windows:
                found[piece] = self.windows[piece]
        for kept, where, has in ((self.lines, packed, lambda t, m: m in t), (self.short, text, holds)):
            if not kept:
                continue
            for start in {where[i:i + SHORT_VALUE] for i in range(len(where) - SHORT_VALUE + 1)} & kept.keys():
                found.update({mark: name for mark, name in kept[start].items() if has(where, mark)})
        return found


def holds(text: str, value: str) -> bool:
    """Whether the text holds this value by itself, not inside a longer word."""
    return value in text and re.search(rf"(?<![A-Za-z0-9]){re.escape(value)}(?![A-Za-z0-9])", text) is not None


def public_text(repo: pathlib.Path, tree: str) -> str:
    """The text of every ordinary file at the base (key-like files and files over READ_CAP left out): what
    the repository already shows anyone."""
    ids = []
    for entry in git(repo, "ls-tree", "-r", "-l", "-z", "--full-tree", tree).split("\0"):
        meta, _, path = entry.partition("\t")
        parts = meta.split()
        if len(parts) == 4 and parts[1] == "blob" and not is_blocked(path) and parts[3].isdigit() and int(parts[3]) <= READ_CAP:
            ids.append(parts[2])
    return "\n".join(as_text(b) for b in blobs(repo, ids).values())


def sides(diff: str) -> list:
    """The diff as text, by file: (name, the lines of its old side, the lines of its new side), without the
    column git puts before each line."""
    out = []
    for part in re.split(r"(?m)^(?=diff --git )", diff):
        m = re.match(r"diff --git a/(.*?) b/", part)
        old, new, hunk = [], [], False
        for line in part.split("\n"):
            hunk = hunk or line.startswith("@@")
            if not hunk or line[:1] not in ("+", "-", " "):
                old.append(line)
                new.append(line)
                continue
            if line[0] != "+":
                old.append(line[1:])
            if line[0] != "-":
                new.append(line[1:])
        out.append((m.group(1) if m else "the diff", "\n".join(old), "\n".join(new)))
    return out


def key_like(parts: list) -> tuple:
    """What the key-like files of these repositories hold: ({blob id: name}, their Marks). Each part is
    (repo, old, new, span, prefix): the files git tracks at old, at new and in any commit of the span, and those
    in each checkout and its index, committed or not."""
    secret, marks, seen = {}, Marks(), set()
    for repo, old, new, span, prefix in parts:
        ids = secret_ids(repo, old, new, span, prefix)
        held = [(ids[x], x, data) for x, data in blobs(repo, [x for x in ids if x not in secret]).items()]
        key = str(repo.resolve())
        if key not in seen:
            seen.add(key)
            held += checkout_secrets(repo, prefix)
        for name, x, data in held:
            if x not in secret and data.strip():  # an empty file holds nothing: an ordinary empty one is not a copy
                secret[x] = name
                for text in readings(data):
                    marks.add(name, text)
    return secret, marks


def refuse_marks(marks: Marks, shown, trees: list) -> None:
    """Refuse when a text holds a key-like file's values. shown gives each text's name, then the text (its sides,
    for a diff). What the ordinary files of trees, each (repo, tree), already show anyone is no secret: a licence
    line, a common word, a setting's default."""
    public = None
    for name, *text in shown:
        for side in text:
            hits = marks.found_in(side)
            if hits and public is None:
                public = "\n".join(public_text(repo, tree) for repo, tree in trees)
                packed = "\n".join(squash(line) for line in public.splitlines())  # each line by itself: no mark is made up of two
            for mark, source in sorted(hits.items()):
                start = mark[:SHORT_VALUE]
                known = (holds(public, mark) if mark in marks.short.get(start, ()) else
                         mark in packed if mark in marks.lines.get(start, ()) else mark in public)
                if not known:
                    raise SystemExit(f"{name} holds text of {source}, which looks like a secret file. Nothing was sent.")


def shown_text(found: list):
    """Each text of the change: the diff's own, and the whole of each file it shows (the tools read whole files,
    and git shows one it takes for binary by its name alone)."""
    for repo, _, _, files, diff, prefix in found:
        whole = blobs(repo, [x for _, a, b in files for x in (a, b) if not ZERO.match(x)])
        yield from sides(diff)
        for path, a, b in files:
            yield (prefix + path, *(as_text(whole.get(x, b"")) for x in (a, b)))


def refuse_content(found: list, more=()) -> None:
    """Refuse the change, whatever git paired, when the diff would carry a key-like file's content or key text.
    found holds each part of the diff (the repository's, then each submodule's) as (repo, old, new, files,
    diff, prefix). One set of key-like files serves every part, so a key in the repository copied into a
    submodule counts as one in the submodule: those git tracks at the base, at the end and in any commit
    between, and those in each checkout and its index, committed or not. Refused: a file sent (either side) with a
    key-like name, with a key-like file's very blob, or whose whole content holds key or token text even
    where the hunk shown does not; and diff text that holds a key-like file's values (a copy edited past
    git's pairing, part of one, or one quoted or wrapped another way). more is what else goes with the diff,
    each (name, text), held against the same values."""
    for _, _, _, files, _, prefix in found:
        for path, _, _ in files:
            if is_blocked(path):
                raise SystemExit(f"{prefix}{path} looks like a secret file and git did not leave it out. Nothing was sent.")
    secret, marks = key_like([(repo, old, new, span_of(repo, old, new), prefix) for repo, old, new, _, _, prefix in found])
    for repo, _, _, files, _, prefix in found:
        sent = {}
        for path, old_id, new_id in files:
            for x in (old_id, new_id):
                if not ZERO.match(x):
                    sent.setdefault(x, path)
        for x, path in sent.items():
            if x in secret:
                raise SystemExit(f"{prefix}{path} holds the same content as a file that looks like a secret file. Nothing was sent.")
        for x, data in blobs(repo, sent).items():
            if secret_in(as_text(data)):
                raise SystemExit(f"{prefix}{sent[x]} holds text that looks like a private key or an access token. Nothing was sent.")
    refuse_marks(marks, itertools.chain(shown_text(found), more), [(repo, old) for repo, old, _, _, _, _ in found])


def span_of(repo: pathlib.Path, old: str, new: str) -> str:
    # old is the merge base, or the base commit of a submodule (which may have moved back, so the commits left
    # behind count too: old...new), or the empty tree for a submodule the change adds: then every commit of new
    return f"{old}...{new}" if git_ok(repo, "rev-parse", "--verify", "--quiet", f"{old}^{{commit}}") else new


def changes(repo: pathlib.Path, old: str, new: str, prefix: str = "", more=()) -> str:
    """The diff old..new without the key-like files, then the same for each submodule the change
    moves, its paths shown under the submodule's folder; refused as a whole (refuse_content) when any
    part would carry a key-like file's content, or when more (each (name, text) sent beside it) would."""
    found = []
    text = diff_parts(repo, old, new, prefix, found)
    refuse_content(found, more)
    return text


def diff_parts(repo: pathlib.Path, old: str, new: str, prefix: str, found: list) -> str:
    """The diff old..new of one repository, and of each submodule it moves, each part added to found for
    refuse_content. git's own --submodule=diff would show a submodule's files without the pathspecs, so
    each submodule is diffed here, in its own checkout."""
    flags = ["--no-color", "--no-ext-diff", "--no-textconv"]
    if prefix:
        flags += [f"--src-prefix=a/{prefix}", f"--dst-prefix=b/{prefix}"]
    refuse_moves(repo, old, new, prefix)
    parts = [git(repo, "diff", *flags, "-M", "--submodule=short", old, new, "--", ".", *BLOCKED_DIFF)]
    fields = git(repo, "diff", "--raw", "-z", "--no-abbrev", "--no-renames", old, new, "--", ".", *BLOCKED_DIFF).split("\0")
    files = []
    for meta, path in zip(fields[0::2], fields[1::2]):
        if not meta.startswith(":"):
            continue
        old_mode, new_mode, old_id, new_id = meta[1:].split()[:4]
        files.append((path, old_id if old_mode != "160000" else "0", new_id if new_mode != "160000" else "0"))
    found.append((repo, old, new, files, parts[0], prefix))
    for meta, path in zip(fields[0::2], fields[1::2]):
        if not meta.startswith(":"):
            continue
        old_mode, new_mode, old_id, new_id = meta[1:].split()[:4]
        if "160000" not in (old_mode, new_mode):
            continue
        name = f"{prefix}{path}"
        if new_mode != "160000":
            parts.append(f"Submodule {name}: removed, so its files are not shown.\n")
            continue
        sub = repo / path
        # an empty folder is a submodule that was never checked out: git would answer there for the outer repository
        if not ((sub / ".git").exists() and git_ok(sub, "rev-parse", "--git-dir")):
            parts.append(f"Submodule {name}: not checked out here, so its changes are not shown.\n")
            continue
        # a submodule the change adds is shown from the empty tree, as git shows an added file
        start = old_id if old_mode == "160000" and not ZERO.match(old_id) else git(sub, "hash-object", "-t", "tree", "--stdin").strip()
        if not all(git_ok(sub, "cat-file", "-e", f"{c}^{{tree}}") for c in (start, new_id)):
            parts.append(f"Submodule {name} {old_id[:7]}..{new_id[:7]}: its commits are not in the checkout, so its changes are not shown.\n")
            continue
        parts.append(f"Submodule {name} {old_id[:7]}..{new_id[:7]}:\n")
        parts.append(diff_parts(sub, start, new_id, f"{name}/", found))
    return "".join(parts)


def clean(path: str) -> str:
    p = path.replace("\\", "/")
    while p.startswith("./"):
        p = p[2:]
    return p


def is_blocked(path: str) -> bool:
    return any(p.search(path) for p in BLOCKED)


def secret_in(text: str) -> bool:
    return bool(SECRET_TEXT.search(text.replace("\0", "")))


def secret_part(diff: str) -> str:
    """The file of the diff whose text looks like a key or token, for the message; '' if none."""
    for part in re.split(r"(?m)^(?=diff --git )", diff):
        if secret_in(part):
            first = part.split("\n", 1)[0]
            m = re.match(r"diff --git a/.* b/(.*)$", first)
            return m.group(1) if m else first[:200]
    return ""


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
        if secret_in(text):
            return HIDDEN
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
        # a folder would list its files' names, the key-like ones too
        if git(repo, "cat-file", "-t", f"{base}:{p}", check=False).strip() != "blob":
            return f"{path} is not a file at the base commit (or is in a submodule)."
        r = subprocess.run(
            ["git", "-C", str(repo), "show", f"{base}:{p}"],
            capture_output=True,
            text=True,
            encoding="utf-8",
            errors="replace",
            env=git_env(),
        )
        if r.returncode != 0:
            return f"{path} did not exist at the base commit (or is in a submodule)."
        if secret_in(r.stdout):
            return HIDDEN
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
            text = data.decode("utf-8", errors="replace")
            if secret_in(text):
                continue
            for n, line in enumerate(text.splitlines(), 1):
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
    ap.add_argument("--model", default="claude-opus-5-6")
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

    log = git(repo, "log", "--no-color", "--format=%h %s", f"{merge_base}..{head}")
    stat = git(repo, "diff", "--no-color", "--no-ext-diff", "--no-textconv", "--stat=200", "-M", f"{merge_base}..{head}", "--", ".", *BLOCKED_DIFF)
    every = git(repo, "diff", "--name-only", "-z", "--no-renames", merge_base, head, "--", ".").split("\0")
    shown = git(repo, "diff", "--name-only", "-z", "--no-renames", merge_base, head, "--", ".", *BLOCKED_DIFF).split("\0")
    left_out = len({p for p in every if p} - {p for p in shown if p})
    if left_out:
        stat += f"{left_out} file(s) that look like secret files are left out, by name and content.\n"
    dirty = git(repo, "-c", "core.fsmonitor=false", "status", "--porcelain", "--untracked-files=no").strip()

    checklist = ""
    for cand in ("docs/review-checklist.md", "lib/sgc-shared/docs/review-checklist.md"):
        f = repo / cand
        if f.exists():
            checklist = f.read_text(encoding="utf-8", errors="replace")
            break

    diff = changes(repo, merge_base, head, more=[
        ("A commit message", log), ("The list of changed files", stat), ("The checklist", checklist), ("--focus", a.focus)])
    if len(diff) > MAX_DIFF_CHARS:
        print(
            f"The diff is {len(diff):,} characters, over the {MAX_DIFF_CHARS:,} this review takes in one go. "
            "Review it in parts (a nearer --base).",
            file=sys.stderr,
        )
        return 2

    user = (
        f"<rules>\n{EXTRA_RULES}\n</rules>\n\n"
        + (f"<checklist>\n{checklist}\n</checklist>\n\n" if checklist else "")
        + f"<commits>\n{log}</commits>\n\n<stat>\n{stat}</stat>\n\n<diff>\n{diff}</diff>\n\n"
        + f"The base commit for read_file_at_base is {merge_base[:12]}.\n"
        + (f"Look especially hard at: {a.focus}\n" if a.focus else "")
        + "Review these changes and write the report."
    )
    if secret_in(user):
        where = secret_part(diff) or "the commit messages, the file list, the checklist or --focus"
        print(f"Nothing was sent: {where} holds text that looks like a private key or an access token.", file=sys.stderr)
        return 2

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

    p_in, p_out, p_cr, p_cw = PRICES.get(a.model, PRICES["claude-opus-5-6"])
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
        f"{used['out']:,} out; about ${cost:.{2 if cost >= 0.1 else 3}f}."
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
