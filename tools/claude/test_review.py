# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
"""Tests for what the review tools hand out (review.py, bulk.py, gitenv.py, the pinned packages). No
network and nothing charged: each test builds throwaway repositories in a temporary folder. Run with
the tools' own Python:
    & "$HOME\\.sgc-labs\\claude-venv\\Scripts\\python.exe" tools\\claude\\test_review.py
Exits with the number of failures."""

import os
import pathlib
import re
import subprocess
import sys
import tempfile
import time

sys.path.insert(0, str(pathlib.Path(__file__).resolve().parent))
import bulk  # noqa: E402
import review  # noqa: E402
from gitenv import git_env  # noqa: E402

HERE = pathlib.Path(__file__).resolve().parent
ran = fails = 0


def check(label, got, want):
    global ran, fails
    ran += 1
    if got != want:
        fails += 1
        print(f"FAIL  {label}: {got!r}, wanted {want!r}")


# git for the test repositories only: no signing, a fixed author, local submodules allowed, and none of
# the PC's own settings. These reach review.git too, through the environment it copies.
os.environ.update({
    "GIT_CONFIG_GLOBAL": os.devnull,
    "GIT_CONFIG_NOSYSTEM": "1",
    "GIT_CONFIG_COUNT": "5",
    "GIT_CONFIG_KEY_0": "commit.gpgsign", "GIT_CONFIG_VALUE_0": "false",
    "GIT_CONFIG_KEY_1": "user.name", "GIT_CONFIG_VALUE_1": "test",
    "GIT_CONFIG_KEY_2": "user.email", "GIT_CONFIG_VALUE_2": "nobody",
    "GIT_CONFIG_KEY_3": "protocol.file.allow", "GIT_CONFIG_VALUE_3": "always",
    "GIT_CONFIG_KEY_4": "init.defaultBranch", "GIT_CONFIG_VALUE_4": "main",
})


def run(repo, *args):
    r = subprocess.run(["git", "-C", str(repo), *args], capture_output=True, text=True,
                       encoding="utf-8", errors="replace")
    if r.returncode != 0:
        raise SystemExit(f"test setup: git {' '.join(args)} failed: {r.stderr.strip()}")
    return r.stdout.strip()


def write(repo, files):
    for name, text in files.items():
        f = repo / name
        f.parent.mkdir(parents=True, exist_ok=True)
        f.write_text(text, encoding="utf-8")


def commit(repo, msg):
    run(repo, "add", "-A")
    run(repo, "commit", "-q", "-m", msg)
    return run(repo, "rev-parse", "HEAD")


def new_repo(path, files):
    path.mkdir(parents=True)
    run(path, "init", "-q")
    write(path, files)
    commit(path, "start")
    return path


# Key-like names, each with its own marker as content: none of the markers may reach the diff.
SECRET_NAMES = ["top.key", "d/K.PEM", ".env", ".env.local", "d/e/.ENV.prod", "d/id_ed25519.pub", "id_rsa",
                "x/cert.Pfx", "a.p12", "s.snk", "j.keystore", "k.kdbx", "w.dat", "c.clixml",
                "cfg/.env.prod/keys.json", "d/.ENV/x.txt", ".env.d/a/b.txt",
                "keys/secret_id_key", "keys/ed25519_master_id_secret_key", "x.ppk", "prod.env", ".npmrc",
                "d/.git-credentials", "secrets.json", "id_ecdsa", ".envrc", "x.jks", "x.p8", "x.pvk", "a.pem.bak",
                "b.KEY~", "hs/authorized_clients/alice.auth", "credentials.json", ".netrc", "p.publishsettings"]
PLAIN_NAMES = ["readme.md", "d/code.ps1", "d/e/env.txt", "keys.txt", "id.txt", "a.env-example", "pem.md", "d/x.env/a.txt",
               "d/env/b.txt", "pem.bak.md", "secret_key_notes.md", "authorized_clients.md", "env.json", "credentials.md"]

# Key and token text, put together here so that this file holds none: the review must send none of it.
KEY_TEXT = ["-----BEGIN " + "OPENSSH PRIVATE KEY-----\nb3BlbnNzaA\n", "token: gh" + "p_" + "a1B2" * 9 + "\n",
            "PuTTY-User-" + "Key-File-3: ssh-ed25519\n", "x = 'sk-" + "ant-" + "api03-abcdefghijkl'\n",
            "== ed25519v1" + "-secret: type0 ==\n"]


def secrets(prefix):
    return {n: f"SECRET-{prefix}-{i}\n" for i, n in enumerate(SECRET_NAMES)}


def plain(prefix):
    return {n: f"plain-{prefix}-{i}\n" for i, n in enumerate(PLAIN_NAMES)}


def leaks(text):
    return sorted(set(re.findall(r"SECRET-[a-z]+-\d+", text)))


def plain_seen(text, prefix):
    return all(f"plain-{prefix}-{i}" in text for i in range(len(PLAIN_NAMES)))


with tempfile.TemporaryDirectory() as tmp:
    tmp = pathlib.Path(tmp)

    # 1. The diff leaves key-like files out: at the top, nested, in any letter case, inside a submodule the
    #    change moves, inside one it adds, and inside a submodule of a submodule.
    deep = new_repo(tmp / "deep", {"start.txt": "deep\n"})
    sub = new_repo(tmp / "sub", {"start.txt": "sub\n"})
    run(sub, "submodule", "add", "-q", str(deep), "inner")
    commit(sub, "inner")
    fresh = new_repo(tmp / "fresh", {"start.txt": "fresh\n"})
    write(fresh, {**secrets("fresh"), **plain("fresh")})
    commit(fresh, "fresh files")

    outer = new_repo(tmp / "outer", {"start.txt": "outer\n"})
    run(outer, "submodule", "add", "-q", str(sub), "lib/sub")
    run(outer, "submodule", "update", "-q", "--init", "--recursive")
    base = commit(outer, "with sub")

    write(outer, {**secrets("outer"), **plain("outer")})
    inner = outer / "lib/sub/inner"
    write(inner, {**secrets("deep"), **plain("deep")})
    commit(inner, "deep files")
    write(outer / "lib/sub", {**secrets("sub"), **plain("sub")})
    commit(outer / "lib/sub", "sub files")
    run(outer, "submodule", "add", "-q", str(fresh), "lib/fresh")
    head = commit(outer, "everything")

    got = review.changes(outer, base, head)
    check("no key-like file's content in the diff", leaks(got), [])
    for p in ("outer", "sub", "deep", "fresh"):
        check(f"the ordinary files of {p} are in the diff", plain_seen(got, p), True)
    check("a submodule's paths are shown under its folder", "b/lib/sub/readme.md" in got, True)
    check("a nested submodule's paths are shown under both folders", "b/lib/sub/inner/d/code.ps1" in got, True)
    check("an added submodule is shown from the empty tree", "b/lib/fresh/readme.md" in got, True)

    # The old way, for the record: git's own --submodule=diff ignores the pathspecs inside a submodule.
    old = review.git(outer, "diff", "--no-color", "-M", "--submodule=diff", base, head, "--", ".", *review.BLOCKED_DIFF)
    check("the old diff did leak a submodule's key files (so test 1 can fail)", bool(leaks(old)), True)

    # A diff text filter or external diff program set in the repository does not run.
    (outer / ".gitattributes").write_text("*.md diff=shout\n", encoding="utf-8")
    run(outer, "config", "diff.shout.textconv", "false")
    run(outer, "config", "diff.external", "false")
    write(outer, {"readme.md": "plain-changed\n"})
    head2 = commit(outer, "change readme")
    got2 = review.changes(outer, head, head2)
    check("the diff ignores textconv and external diff settings", "plain-changed" in got2, True)

    # 2. A submodule the checkout does not have is named, with nothing of its content.
    gone = new_repo(tmp / "gone", {"start.txt": "outer\n"})
    run(gone, "submodule", "add", "-q", str(sub), "lib/sub")
    g0 = commit(gone, "with sub")
    write(gone / "lib/sub", secrets("gone"))
    commit(gone / "lib/sub", "sub key")
    g1 = commit(gone, "bump")
    clone = tmp / "clone"
    subprocess.run(["git", "clone", "-q", str(gone), str(clone)], check=True, capture_output=True)
    got3 = review.changes(clone, g0, g1)
    check("an uncloned submodule shows no content", leaks(got3), [])
    check("an uncloned submodule is named", "Submodule lib/sub: not checked out here" in got3, True)
    run(gone, "rm", "-q", "lib/sub")
    g2 = commit(gone, "drop sub")
    got4 = review.changes(gone, g1, g2)
    check("a removed submodule shows no content", leaks(got4), [])
    check("a removed submodule is named", "Submodule lib/sub: removed" in got4, True)

    # 3. The pathspecs and the tools' own list block the same names.
    names = new_repo(tmp / "names", {**secrets("n"), **plain("n")})
    kept = set(run(names, "ls-files", "--", ".", *review.BLOCKED_DIFF).splitlines())
    for n in SECRET_NAMES + PLAIN_NAMES:
        check(f"{n}: blocked by the tools as by the diff", review.is_blocked(n), n not in kept)
    check("every key-like name is blocked by the tools", all(review.is_blocked(n) for n in SECRET_NAMES), True)
    check("no ordinary name is blocked by the tools", any(review.is_blocked(n) for n in PLAIN_NAMES), False)

    # Every name the audit runner refuses is refused here too, by the tools and by the diff, at the top and nested;
    # and the runner's key and token text is in this tool's test word for word, letter case ignored as -match does.
    agy = (HERE.parent / "Invoke-AgyAudit.ps1").read_text(encoding="utf-8")
    found = re.search(r"(?ms)^\$SecretNames = @\((.*?)\)\s*$", agy)
    agy_names = re.findall(r"'([^']+)'", found.group(1)) if found else []
    check("the audit runner's names were read", len(agy_names) >= 20, True)
    samples = [n.replace("*", "x") for n in agy_names]
    samples += ["d/" + s for s in samples]
    agyrepo = new_repo(tmp / "agynames", {s: "x\n" for s in samples})
    kept_agy = set(run(agyrepo, "ls-files", "--", ".", *review.BLOCKED_DIFF).splitlines())
    for s in samples:
        check(f"{s} (an audit runner name) is blocked by the tools", review.is_blocked(s), True)
        check(f"{s} (an audit runner name) is left out of the diff", s in kept_agy, False)
    text = re.search(r"(?m)^\$SecretText = '([^']+)'", agy)
    check("the audit runner's key text is here word for word", bool(text) and review.SECRET_TEXT.pattern.startswith(text.group(1) + "|"), True)
    check("the key text ignores letter case", bool(review.SECRET_TEXT.flags & re.IGNORECASE), True)
    for k in KEY_TEXT:
        check(f"key text is seen: {k[:14]!r}", review.secret_in(k), True)
    check("review.py's own source is not taken for a key", review.secret_in((HERE / "review.py").read_text(encoding="utf-8")), False)
    check("this test's source is not taken for a key", review.secret_in((HERE / "test_review.py").read_text(encoding="utf-8")), False)
    check("the audit runner's source is not taken for a key", review.secret_in(agy), False)

    # 4. The tools still refuse a tracked key file.
    tools = {t.name: t for t in review.make_tools(names, run(names, "rev-parse", "HEAD"))}
    for tool in ("read_file", "read_file_at_base"):
        try:
            out = tools[tool].call({"path": "d/K.PEM"})
        except Exception as e:  # noqa: BLE001
            out = str(e)
        check(f"{tool} refuses a key file", "SECRET" in str(out), False)
    check("list_files leaves key files out", "K.PEM" in str(tools["list_files"].call({"glob": "*"})), False)

    # 4b. A key moved or copied to an ordinary name is refused whole; key text in an ordinary file is not sent.
    moved = new_repo(tmp / "moved", {"server.key": "SECRET-moved-0\n" * 20, "readme.md": "plain\n"})
    m0 = run(moved, "rev-parse", "HEAD")
    run(moved, "mv", "server.key", "server-key.txt")
    m1 = commit(moved, "rename")
    try:
        out = review.changes(moved, m0, m1)
    except SystemExit as e:
        out = f"REFUSED {e}"
    check("a key renamed to an ordinary name is refused", out.startswith("REFUSED server-key.txt was moved or copied from server.key"), True)
    check("a key renamed to an ordinary name is not in the diff", leaks(out), [])

    def refused(repo, a, b):
        try:
            return f"SENT {review.changes(repo, a, b)}"
        except SystemExit as e:
            return f"REFUSED {e}"

    # a password file with no key or token format in it, copied while unchanged: git pairs a copy only from a
    # changed file unless every file is a source, and the text test would not catch a plain password
    copied = new_repo(tmp / "copied", {".env": "password=plain-words-0\n" * 20, "readme.md": "plain\n"})
    c0 = run(copied, "rev-parse", "HEAD")
    write(copied, {"env.txt": "password=plain-words-0\n" * 20})
    c1 = commit(copied, "copy")
    out = refused(copied, c0, c1)
    check("an unchanged key-like file copied to an ordinary name is refused", out.startswith("REFUSED env.txt was moved or copied from .env"), True)
    check("its copy is not in the diff", "plain-words" in out, False)
    # added, then moved, inside the change: the whole change shows only an added env.txt
    later = new_repo(tmp / "later", {"readme.md": "plain\n"})
    l0 = run(later, "rev-parse", "HEAD")
    write(later, {".env": "password=plain-words-1\n" * 20})
    commit(later, "add")
    run(later, "mv", ".env", "env.txt")
    l1 = commit(later, "move")
    out = refused(later, l0, l1)
    check("a key-like file added then moved inside the change is refused", out.startswith("REFUSED env.txt was moved or copied from .env"), True)
    check("its moved copy is not in the diff", "plain-words" in out, False)
    # an ordinary file copied or moved to an ordinary name still goes through
    write(later, {"copy.md": "plain\n"})
    run(later, "mv", "readme.md", "renamed.md")
    l2 = commit(later, "ordinary")
    out = refused(later, l1, l2)
    check("an ordinary copy and move are still sent", out.startswith("SENT") and "copy.md" in out and "renamed.md" in out, True)
    m2 = m1
    write(moved, {"notes.txt": "".join(KEY_TEXT), "readme.md": "plain-2\n"})
    m3 = commit(moved, "key text")
    out = refused(moved, m2, m3)
    check("key text in an ordinary file is refused, the file named", out, "REFUSED notes.txt holds text that looks like a private key or an access token. Nothing was sent.")
    check("secret_part still names the file of a diff with key text", review.secret_part("diff --git a/n.txt b/n.txt\n+" + KEY_TEXT[1]), "n.txt")
    old_argv = sys.argv
    sys.argv = ["review.py", "--repo", str(moved), "--base", m2, "--out", str(tmp / "never.md")]
    try:
        rc = review.main()
    except SystemExit as e:
        rc = f"stopped: {e}"
    finally:
        sys.argv = old_argv
    check("the review stops before sending key text", str(rc).startswith("stopped: notes.txt holds text"), True)
    check("the review wrote no report", (tmp / "never.md").exists(), False)

    # 4c. Content, not git's pairing, decides. A key-like file and an identical ordinary file added in one
    #     commit: git pairs nothing, both are additions.
    twin = new_repo(tmp / "twin", {"readme.md": "plain\n"})
    t0 = run(twin, "rev-parse", "HEAD")
    write(twin, {"prod.env": "password=plain-words-twin\n", "notes/config-copy.txt": "password=plain-words-twin\n"})
    t1 = commit(twin, "twins")
    out = refused(twin, t0, t1)
    check("an ordinary file with a key-like file's very content is refused", out, "REFUSED notes/config-copy.txt holds the same content as a file that looks like a secret file. Nothing was sent.")
    # the same blob already at the base, the ordinary copy only edited around: still the key-like content
    write(twin, {"readme.md": "plain, edited\n"})
    t2 = commit(twin, "edit")
    check("an ordinary change beside an unchanged key-like file is still sent", refused(twin, t1, t2).startswith("SENT"), True)
    # renamed and edited past half: git shows a deletion and an addition, not a move
    lines = [f"setting_{i:02d}=long-value-that-is-private-{i:02d}\n" for i in range(10)]
    edited = new_repo(tmp / "edited", {"prod.env": "".join(lines), "readme.md": "plain\n"})
    e0 = run(edited, "rev-parse", "HEAD")
    run(edited, "rm", "-q", "prod.env")
    write(edited, {"prod-settings.txt": "".join(lines[:3]) + "".join(f"other_{i:02d}=different-and-ordinary\n" for i in range(12))})
    e1 = commit(edited, "rename and edit")
    check("control: git does not pair this rename", "R" in run(edited, "diff", "--name-status", "-M", e0, e1).split()[0::2], False)
    out = refused(edited, e0, e1)
    check("a key-like file renamed and edited past git's pairing is refused", out, "REFUSED prod-settings.txt holds text of prod.env, which looks like a secret file. Nothing was sent.")
    check("its lines are not in the message", "long-value" in out, False)
    # one long line of a key-like file quoted in a document is enough when that is all the file has
    one = new_repo(tmp / "one", {".env": "API_PASSWORD=correct-horse-battery\n", "readme.md": "plain\n"})
    o0 = run(one, "rev-parse", "HEAD")
    prose = "".join(f"Step {i}: an ordinary line of the guide.\n" for i in range(12))
    write(one, {"docs.md": prose + "API_PASSWORD=correct-horse-battery\n"})
    o1 = commit(one, "doc")
    check("the only long line of a key-like file is refused", refused(one, o0, o1), "REFUSED docs.md holds text of .env, which looks like a secret file. Nothing was sent.")
    run(one, "reset", "-q", "--hard", o0)
    write(one, {"docs.md": prose + "API_PASSWORD=something-else-entirely\n"})
    o2 = commit(one, "other")
    check("a line that only looks alike is still sent", refused(one, o0, o2).startswith("SENT"), True)
    # a key-like file's values, not its lines: part of one, one quoted or wrapped another way, one split
    hexs = "".join(f"{(i * 2654435761) % 4294967296:08x}" for i in range(40))
    vals = new_repo(tmp / "vals", {"cred.clixml": f'<Objs><SS N="Password">{hexs}</SS></Objs>\n',
                                   ".env": "DB_PASSWORD=tr0ub4dor-and-3-more-words\nPIN=Zq7-pa55\n",
                                   "deploy.key": "Xb4" + hexs[100:161] + "\n", "readme.md": "plain\n"})
    v0 = run(vals, "rev-parse", "HEAD")

    def one_change(files):
        run(vals, "reset", "-q", "--hard", v0)
        write(vals, files)
        return refused(vals, v0, commit(vals, "change"))
    out = one_change({"notes.txt": "the saved one starts " + hexs[:40] + " and goes on\n"})
    check("part of a key-like file's value is refused", out, "REFUSED notes.txt holds text of cred.clixml, which looks like a secret file. Nothing was sent.")
    check("the value is not in the message", hexs[:16] in out, False)
    check("a value quoted another way is refused", one_change({"set.ps1": '$env:DB_PASSWORD = "tr0ub4dor-and-3-more-words"\n'}).startswith("REFUSED set.ps1 holds text of .env"), True)
    check("the start of a value is refused", one_change({"a.md": "begins tr0ub4dor-and-3-m\n"}).startswith("REFUSED a.md holds text of .env"), True)
    check("a short whole value is refused", one_change({"a.md": "the pin is Zq7-pa55 today\n"}).startswith("REFUSED a.md holds text of .env"), True)
    check("a short value inside a longer word is sent", one_change({"a.md": "Zq7-pa55x is another\n"}).startswith("SENT"), True)
    split = "Xb4" + hexs[100:161]
    check("a value split over two lines is refused", one_change({"a.md": split[:32] + "\n" + split[32:] + "\n"}).startswith("REFUSED a.md holds text of deploy.key"), True)
    check("control: an ordinary change is sent", one_change({"a.md": "nothing private here at all\n"}).startswith("SENT"), True)
    # what the repository already shows anyone does not count: a key-like file's header and PEM armour
    head = "# SPDX-License-Identifier: GPL-3.0-or-later\n# Copyright (C) 2026 SGC Labs contributors\n"
    hdr = new_repo(tmp / "hdr", {"tool.ps1": head + "Write-Output 1\n",
                                 "local.env": head + "SPDX-License-Identifier: GPL-3.0-or-later\nTOKEN=zz-not-public-value-zz\n",
                                 "ca.pem": "-----BEGIN CERTIFICATE-----\n" + hexs[:64] + "\n-----END CERTIFICATE-----\n"})
    d0 = run(hdr, "rev-parse", "HEAD")
    write(hdr, {"new.ps1": head + "Write-Output 2\n", "docs.md": "A file starts -----BEGIN CERTIFICATE----- and ends -----END CERTIFICATE-----\n"})
    d1 = commit(hdr, "header")
    check("a key-like file's licence header and PEM armour do not stop the review", refused(hdr, d0, d1).startswith("SENT"), True)
    write(hdr, {"docs.md": "zz-not-public-value-zz\n"})
    check("control: its value still does", refused(hdr, d0, commit(hdr, "value")).startswith("REFUSED docs.md holds text of local.env"), True)

    # key-like files git does not track count too: an ignored .env beside the code
    ign = new_repo(tmp / "ign", {".gitignore": ".env\n", "readme.md": "plain\n"})
    write(ign, {".env": "API_TOKEN=value-only-on-this-pc-1234\n"})
    g0 = run(ign, "rev-parse", "HEAD")
    write(ign, {"settings.txt": "API_TOKEN=value-only-on-this-pc-1234\n"})
    g1 = commit(ign, "copy")
    check("an ignored key-like file copied whole is refused", refused(ign, g0, g1), "REFUSED settings.txt holds the same content as a file that looks like a secret file. Nothing was sent.")
    write(ign, {"settings.txt": "# from the PC\nAPI_TOKEN=value-only-on-this-pc-1234\n"})
    g2 = commit(ign, "edit")
    check("an ignored key-like file's value is refused", refused(ign, g0, g2), "REFUSED settings.txt holds text of .env (not in git), which looks like a secret file. Nothing was sent.")

    # a key-like file seen only in merges: whatever log.diffMerges says
    evil = new_repo(tmp / "evil", {"readme.md": "plain\n"})
    run(evil, "config", "log.diffMerges", "off")
    ev0 = run(evil, "rev-parse", "HEAD")
    run(evil, "checkout", "-q", "-b", "side")
    write(evil, {"side.txt": "side\n"})
    commit(evil, "side")
    run(evil, "checkout", "-q", "main")
    write(evil, {"main.txt": "main\n"})
    commit(evil, "main")
    run(evil, "merge", "-q", "--no-commit", "side")
    write(evil, {"prod.env": "SECRET-evil-0 and a long private value\n"})
    commit(evil, "merge, a key added in it")
    run(evil, "checkout", "-q", "-b", "side2")
    write(evil, {"side2.txt": "side2\n"})
    commit(evil, "side2")
    run(evil, "checkout", "-q", "main")
    write(evil, {"main2.txt": "main2\n"})
    commit(evil, "main2")
    run(evil, "merge", "-q", "--no-commit", "side2")
    run(evil, "rm", "-q", "prod.env")
    write(evil, {"notes.txt": "SECRET-evil-0 and a long private value\n"})
    ev1 = commit(evil, "merge, the key moved in it")
    out = refused(evil, ev0, ev1)
    check("a key-like file only merges show is refused, log.diffMerges=off", out, "REFUSED notes.txt was moved or copied from prod.env, which looks like a secret file. Nothing was sent.")
    check("its content is not sent", leaks(out), [])

    # one set of key-like files for the repository and every submodule
    lib = new_repo(tmp / "lib", {"start.txt": "lib\n"})
    app = new_repo(tmp / "app", {"app.env": "SECRET-app-0 a password long enough\n"})
    run(app, "submodule", "add", "-q", str(lib), "lib")
    a0 = commit(app, "lib")
    write(app / "lib", {"config.txt": "SECRET-app-0 a password long enough\n"})
    commit(app / "lib", "copy into the submodule")
    a1 = commit(app, "bump")
    out = refused(app, a0, a1)
    check("the repository's key-like file copied into a submodule is refused", out, "REFUSED lib/config.txt holds the same content as a file that looks like a secret file. Nothing was sent.")
    check("its content is not sent", leaks(out), [])

    # a submodule moved back: the commits left behind count, a key added and renamed there among them
    back = new_repo(tmp / "back", {"start.txt": "back\n"})
    b0 = run(back, "rev-parse", "HEAD")
    write(back, {"prod.env": "SECRET-back-0 a password long enough\n"})
    commit(back, "key")
    run(back, "mv", "prod.env", "notes.txt")
    b2 = commit(back, "renamed")
    host = new_repo(tmp / "host", {"start.txt": "host\n"})
    run(host, "submodule", "add", "-q", str(back), "lib")
    h0 = commit(host, "at the rename")
    check("control: the submodule starts at the rename", run(host / "lib", "rev-parse", "HEAD"), b2)
    run(host / "lib", "checkout", "-q", b0)
    h1 = commit(host, "moved back")
    out = refused(host, h0, h1)
    check("a submodule moved back past a key renamed is refused", out, "REFUSED lib/notes.txt was moved or copied from lib/prod.env, which looks like a secret file. Nothing was sent.")
    check("its content is not sent", leaks(out), [])

    # a submodule at a key-like path is not a blob: it is left out, not read
    kp = new_repo(tmp / "kp", {"readme.md": "plain\n"})
    kp0 = run(kp, "rev-parse", "HEAD")
    run(kp, "submodule", "add", "-q", str(lib), "vault.key")
    kp1 = commit(kp, "a submodule named like a key")
    run(kp, "rm", "-q", "vault.key")
    kp2 = commit(kp, "gone")
    check("a submodule once at a key-like path does not stop the review", refused(kp, kp0, kp2).startswith("SENT"), True)

    # one line of a key-like file against one line of an ordinary one, through the whole diff
    NOT_A_TOKEN = "7f3c1d2e-aaaa" + "-4bbb-8ccc-1234567890ab"  # made up, in two parts so that no scanner takes it for a real one
    MARKS = [  # a line of a key-like file, a line of an ordinary one, whether the second may not be sent
     ("//npm.corp.example/:_authToken=" + NOT_A_TOKEN, "token " + NOT_A_TOKEN, 1),
     ("#DB_PASSWORD=tr0ub4dor-and-3-more-words", "$p = 'tr0ub4dor-and-3-more-words'", 1),
     ("DB_PASSWORD=correct horse battery staple", "DB_PASSWORD=correct horse battery staple", 1),
     ("DB_PASSWORD=correct horse battery staple", "say correct horse\nbattery staple", 1),
     ("DB_PASSWORD=Pq9(xT4;vB7)mK2,zL8{wR5}", "x Pq9(xT4;vB7)mK2,zL8{wR5}", 1),
     ('  "password": "hunter2hunter2",', "pw hunter2hunter2.", 1),
     ("machine h.example login bob password Zq7pa55Zq7pa", "$pw='Zq7pa55Zq7pa'", 1),
     ("PIN=Zq7-pa55", "Zq7-pa55", 1), ("PIN=Zq7-pa55", "the pin is Zq7-pa55.", 1), ("\ufeffPIN=Zq7-pa55", "Zq7-pa55", 1),
     ("API_KEY=c2VjcmV0MTI=", "API_KEY=c2VjcmV0MTI=", 1), ("BASIC_AUTH=deploy:Zq7pa55", "BASIC_AUTH=deploy:Zq7pa55", 1),
     ("U=https://deploy:Zq7-pa55" + "@" + "h.example/x", "use Zq7-pa55 there", 1),
     ("Zq7-pa55", "Zq7-pa55", 1), ("PW=\u043f\u0430\u0440\u043e\u043b\u044c\u0434\u043b\u044f\u0432\u0445\u043e\u0434\u0430", "x \u043f\u0430\u0440\u043e\u043b\u044c\u0434\u043b\u044f\u0432\u0445\u043e\u0434\u0430", 1),
     ("ADMIN_PASSWORD=lifecycle", "the lifecycle test", 1),
     ("Server=db;User=sa;Password=Zq7-pa55;", "Zq7-pa55", 1),
     ("HOOK=https://hooks.example/services/T0AAAA/B0BBBB/abcdefgh12345678", "https://hooks.example/services/T0AAAA/B0BBBB/abcdefgh12345678", 1),
     ("SECRET0123456789abcdefXYZ", "SECRET0123456789\nabcdefXYZ", 1),
     ("registry=https://registry.npmjs.org/", '"resolved": "https://registry.npmjs.org/a/-/a-1.0.0.tgz"', 0),
     ("//registry.npmjs.org/:_authToken=${TOKEN}", '"resolved": "https://registry.npmjs.org/a/-/a-1.0.0.tgz"', 0),
     ("<T>System.Management.Automation.PSCredential</T>", "[System.Management.Automation.PSCredential]", 0),
     ("NODE_ENV=development", "in development", 0), ("NODE_ENV=development", "run: NODE_ENV=development npm t", 0),
     ("TOR=0.4.9.18", "tor 0.4.9.18", 0), ("CLAUDE_CODE_MAX_OUTPUT_TOKENS=32000", "$env:CLAUDE_CODE_MAX_OUTPUT_TOKENS", 0),
     ("# See https://go.dev/doc/toolchain for details.", "https://go.dev/doc/faq#virus", 0),
     ("PIN=Zq7-pa55", "Zq7-pa55x", 0),
     ("Authorization: Basic QWxhZGRpbjpvcGVuIHNlc2FtZQ==", "$b = 'QWxhZGRpbjpvcGVuIHNlc2FtZQ=='", 1),
     ("- QWxhZGRpbjpvcGVuIHNlc2FtZQ==", "QWxhZGRpbjpvcGVuIHN", 1), ("Xk3mQ9vT2pL8wR5zB7nC4:1", "Xk3mQ9vT2pL8wR5zB", 1),
     ("API_KEY=AB12CD34_EF56GH78JK90", "AB12CD34_EF56GH78JK90", 1), ("WIFI_PSK=correcthorsebatterystaple", "correcthorsebatterystaple", 1),
     ("X=aB3-9xK2LmQ8.zQabcdefgh", "aB3-9xK2LmQ8.zQabcdefgh", 1), ("DB_PW=lifecycle", "the lifecycle test", 1),
     ("-----BEGIN THING-----MIIEabcdefgh1234567890-----END THING-----", "MIIEabcdefgh1234567890", 1),
     ("DB_PASSWORD=SUMMER_2026_PROD", "pw: SUMMER_2026_PROD", 1), ("DB_PASSWORD=BLUE_HORSE_STAPLE", "BLUE_HORSE_STAPLE", 1),
     ('"password": "SUMMER_2026_PROD"', "SUMMER_2026_PROD", 1), ("LICENCE=1234.5678.9012.3456", "1234.5678.9012.3456", 1),
     ("WIFI_PSK=correct-horse.battery-staple.xyz", "correct-horse.battery-staple.xyz", 1), ("PW=hunterhunter", "hunterhunter", 1),
     ("SEED=abandonability,ableabout", "abandonability,ableabout", 1), ("PASSPHRASE=lifecycle", "the lifecycle test", 1),
     ("API_SECRET = QUJDREVGR0hJSktMTU5PUA==", "QUJDREVGR0hJSktMTU5PUA", 1), ("API_SECRET = QUJDREVGR0hJSktMTU5PUA==", "xQUJDREVGR0hJSktMTU5PUA==y", 1),
     ("token abcdefgh12345678ijkl:prod", "abcdefgh12345678ijkl", 1), ("PASSWORD=Zq7\u00a3pa55word", "Zq7\u00a3pa55word", 1),
     ("AWS_S3_BUCKET_NAME=my-bucket", 'os.environ["AWS_S3_BUCKET_NAME"]', 0), ("AUTH0_CLIENT_SECRET=x", "# set AUTH0_CLIENT_SECRET first", 0),
     ("# set AWS_S3_BUCKET_NAME first", "AWS_S3_BUCKET_NAME", 0), ("SMTP_HOST=smtp.office365.com", "smtp.office365.com", 0),
     ("<script type='text/plain'>", "send text/plain back", 0), ("TOKEN=text/plain", "text/plain", 1), ("ENDPOINT=s3.amazonaws.com", "see s3.amazonaws.com", 0), ("DESIGN_MODE=development", "in development", 0),
     ("SESSION_DRIVER=database", "the database", 0), ("USERPIN=hunterhunter", "hunterhunter", 1), ("userPin: hunterhunter", "hunterhunter", 1),
     ("RECOVERY=ABCD12_EFGH34_IJKL56", "ABCD12_EFGH34_IJKL56", 1), ("- ABCDE123_FGHIJ456", "ABCDE123_FGHIJ456", 1),
     ("WIFI=correct.horse22.battery", "correct.horse22.battery", 1), ("DB_CONN=swordfishes", "swordfishes", 1), ("APP_SIGN=swordfishes", "swordfishes", 1),
     ("- AB12CD34_EF56GH78JK90", "AB12CD34_EF56GH78JK90", 1), ("NOTE=-----BEGIN Zq7pa55wordlong99", "Zq7pa55wordlong99", 1),
     ("-----BEGIN X-Y THING-----", "-----BEGIN X-Y THING-----", 0),
     ("<Password>Zq7-pa55</Password>", "Zq7-pa55", 1), ('<S N="Password">Zq7-pa55</S>', "Zq7-pa55", 1),
    ]
    marked = new_repo(tmp / "marked", {"readme.md": "plain\n"})
    mk0 = run(marked, "rev-parse", "HEAD")
    for key, text, want in MARKS:
        # alone in its file only where that is the case; the ordinary line starts at the diff's first column
        write(marked, {".env": key + ("" if key == "Zq7-pa55" else "\nOTHER=1") + "\n", "a.md": text + "\n"})
        run(marked, "reset", "-q", "--soft", mk0)
        run(marked, "add", "-A")
        run(marked, "commit", "-q", "-m", "case")
        check(f"{ascii(key)} against {ascii(text)}", refused(marked, mk0, run(marked, "rev-parse", "HEAD")).split(" ")[0], "REFUSED" if want else "SENT")

    # what the base shows only in pieces, over a space or a line end, is not shown
    cut = new_repo(tmp / "cut", {"readme.md": "abcdefgh 12345678 9\nabcdefgh\n123456789\n"})
    c0 = run(cut, "rev-parse", "HEAD")
    write(cut, {".env": "- abcdefgh123456789\n", "a.md": "abcdefgh123456789\n"})
    check("pieces in the base do not make a value public", refused(cut, c0, commit(cut, "a value")).startswith("REFUSED a.md holds text of .env"), True)

    # a key-like file's copy that no commit holds: only staged, or typed into a tracked one; and what it holds in a
    # submodule the change does not move
    live = new_repo(tmp / "live", {".env": "TOKEN=put-yours-here\n", "readme.md": "plain\n"})
    run(live, "submodule", "add", "-q", str(lib), "lib")
    l0 = commit(live, "lib")
    write(live, {"a.md": "it is real-value-typed-in-1234 now\n"})
    l1 = commit(live, "a value")
    check("control: no key-like file holds it yet", refused(live, l0, l1).startswith("SENT"), True)
    write(live, {".env": "TOKEN=real-value-typed-in-1234\n"})
    check("an uncommitted edit of a tracked key-like file counts", refused(live, l0, l1), "REFUSED a.md holds text of .env, which looks like a secret file. Nothing was sent.")
    write(live, {".env": "TOKEN=put-yours-here\n", "staged.env": "TOKEN=real-value-typed-in-1234\n"})
    run(live, "add", "staged.env")
    (live / "staged.env").unlink()
    check("a key-like file only staged counts", refused(live, l0, l1).startswith("REFUSED a.md holds text of staged.env"), True)
    run(live, "rm", "-q", "--cached", "staged.env")
    write(live / "lib", {"own.env": "TOKEN=real-value-typed-in-1234\n"})
    check("one in a submodule the change does not move counts", refused(live, l0, l1).startswith("REFUSED a.md holds text of lib/own.env (not in git)"), True)
    (live / "lib/own.env").unlink()
    # what git shows as binary, by its name alone, is still read by the tools
    write(live, {".env": "TOKEN=real-value-typed-in-1234\n", "a.md": "it is\n", "blob.txt": "\0x real-value-typed-in-1234\n"})
    run(live, "reset", "-q", "--soft", l0)
    run(live, "add", "a.md", "blob.txt")
    run(live, "commit", "-q", "-m", "binary")
    out = refused(live, l0, run(live, "rev-parse", "HEAD"))
    check("a value in a file the diff does not show is refused", out.startswith("REFUSED blob.txt holds text of .env"), True)

    # an empty key-like file holds nothing, so an ordinary empty one is not its copy
    empty = new_repo(tmp / "empty", {".gitignore": ".env\n"})
    write(empty, {".env": ""})
    n0 = run(empty, "rev-parse", "HEAD")
    write(empty, {"pkg/__init__.py": ""})
    check("an empty key-like file does not stop an empty ordinary one", refused(empty, n0, commit(empty, "empty")).startswith("SENT"), True)

    # one long line costs little: the names in it do not each keep the rest of it, and an open < is not looked past
    start = time.monotonic()
    review.Marks().add("k", "<" + "a1" * 200000)
    check("a long run after < is gone through once", time.monotonic() - start < 20, True)
    big = review.Marks()
    big.add("k", "{" + ",".join(f'"name{i}": "value-number-{i}"' for i in range(20000)) + "}")
    check("a long one-line file is not kept over and over", sum(len(m) for kept in (big.lines, big.short) for d in kept.values() for m in d) < 30_000_000, True)
    for data in ("PASSWORD=Zq7\u00a3pa55word\n".encode("cp1252"), "PASSWORD=Zq7\u00a3pa55word\n".encode("utf-16"), b"PASSWORD=Zq7\xc2\xa3pa55word\x1a"):
        coded = review.Marks()
        for reading in review.readings(data):
            coded.add("k", reading)
        check(f"a value is known whatever its file's encoding ({data[:6]!r})", "Zq7\u00a3pa55word" in coded.found_in("it is Zq7\u00a3pa55word"), True)
    late = review.Marks()
    late.add("k", "PASSWORD=Zq7-pa55 caf\ufffd")
    check("a byte that is not UTF-8 does not hide the line's value", "Zq7-pa55" in late.found_in("it is Zq7-pa55 here"), True)

    # the limit as documented: 16 characters in a row, not 15
    check("the limit is 16 in a row", (one_change({"a.md": hexs[60:76] + "\n"}).split(" ")[0], one_change({"a.md": hexs[60:75] + "\n"}).split(" ")[0]), ("REFUSED", "SENT"))
    # in a submodule the file is named once
    write(app / "lib", {"config.txt": "copied: SECRET-app-0 a password long enough\n"})
    commit(app / "lib", "edited copy")
    check("a submodule's file is named by its own path", refused(app, a0, commit(app, "bump 2")), "REFUSED lib/config.txt holds text of app.env, which looks like a secret file. Nothing was sent.")
    # key text in an ordinary file whose hunk shows none of the key's markers
    keyfile = "".join(KEY_TEXT[:1]) + "".join(f"QUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFB{i:02d}\n" for i in range(20)) + "-----END " + "OPENSSH PRIVATE KEY-----\n"
    hunk = new_repo(tmp / "hunk", {"deploy-notes.txt": keyfile, "readme.md": "plain\n"})
    h0 = run(hunk, "rev-parse", "HEAD")
    write(hunk, {"deploy-notes.txt": keyfile.replace("QUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFB10", "changed-middle-line")})
    h1 = commit(hunk, "edit the middle")
    check("control: the hunk alone shows no key marker", review.secret_in(run(hunk, "diff", h0, h1)), False)
    check("key text anywhere in a file the diff shows is refused", refused(hunk, h0, h1), "REFUSED deploy-notes.txt holds text that looks like a private key or an access token. Nothing was sent.")
    # a key-like name git's ASCII-only icase lets through (KELVIN SIGN for K) is still refused
    kelvin = new_repo(tmp / "kelvin", {"readme.md": "plain\n"})
    k0 = run(kelvin, "rev-parse", "HEAD")
    write(kelvin, {"a.\u212aey": "SECRET-kelvin-0\n"})
    k1 = commit(kelvin, "kelvin")
    out = refused(kelvin, k0, k1)
    check("a key-like name outside ASCII is refused", out.startswith("REFUSED a.\u212aey looks like a secret file"), True)
    check("its content is not in the message", leaks(out), [])
    # the list of changed files leaves key-like names out, and says how many
    statr = new_repo(tmp / "statr", {"readme.md": "plain\n"})
    s0 = run(statr, "rev-parse", "HEAD")
    write(statr, {"deploy/customer-acme-prod.pem": "SECRET-stat-0\n", "readme.md": "plain, more\n"})
    commit(statr, "stat")
    captured = {}

    class Stop(Exception):
        pass

    real = review.anthropic.Anthropic

    def fake(*a, **k):
        raise Stop()
    old_argv = sys.argv
    sys.argv = ["review.py", "--repo", str(statr), "--base", s0, "--out", str(tmp / "never2.md")]
    real_secret_in = review.secret_in

    def spy(text):
        if "<stat>" in text:
            captured["user"] = text
        return real_secret_in(text)
    review.anthropic.Anthropic = fake
    review.secret_in = spy
    try:
        review.main()
    except Stop:
        pass
    finally:
        review.anthropic.Anthropic = real
        review.secret_in = real_secret_in
        sys.argv = old_argv
    user = captured.get("user", "")
    check("the list of changed files reached the request", "readme.md" in user, True)
    check("the list of changed files leaves a key-like name out", "customer-acme" in user, False)
    check("the list says how many were left out", "1 file(s) that look like secret files are left out" in user, True)
    # read_file_at_base reads files only: a folder would list key-like names
    fb = {t.name: t for t in review.make_tools(names, run(names, "rev-parse", "HEAD"))}
    for p in ("", "./", "d", "d/"):
        out = str(fb["read_file_at_base"].call({"path": p}))
        check(f"read_file_at_base({p!r}) lists no folder", "K.PEM" in out or ".env" in out or "id_ed25519" in out, False)
    check("read_file_at_base still reads a file", "plain-" in str(fb["read_file_at_base"].call({"path": "readme.md"})), True)
    mt = {t.name: t for t in review.make_tools(moved, m2)}
    check("read_file does not show key text", str(mt["read_file"].call({"path": "notes.txt"})), review.HIDDEN)
    check("search does not show key text", "notes.txt" in str(mt["search"].call({"pattern": "."})), False)
    check("search still shows ordinary files", "readme.md" in str(mt["search"].call({"pattern": "."})), True)
    write(moved, {"notes.txt": "clean now\n"})
    commit(moved, "clean")
    mb = {t.name: t for t in review.make_tools(moved, m3)}
    check("read_file_at_base does not show key text", str(mb["read_file_at_base"].call({"path": "notes.txt"})), review.HIDDEN)
    check("read_file shows an ordinary file", "clean now" in str(mb["read_file"].call({"path": "notes.txt"})), True)

    # 5. What goes beside the diff is held against the key-like files' values too: a commit subject, the checklist
    #    (read from the working copy) and --focus. The same words without the value are sent.
    def outcome(call, *argv):
        """What the tool did: SENT and the texts of its requests, or REFUSED and why."""
        sent = []

        class Client:
            def __init__(self, *a, **k):
                self.messages = self.beta = self
                self.batches = self

            def create(self, requests):
                sent.extend(m["content"] for r in requests for m in r["params"]["messages"])
                raise Stop()

        def review_client(*a, **k):
            raise Stop()
        old = sys.argv, review.anthropic.Anthropic, bulk.anthropic.Anthropic
        try:
            sys.argv = [call.__module__, *map(str, argv)]
            review.anthropic.Anthropic = bulk.anthropic.Anthropic = Client if call is bulk.main else review_client
            code = call()
            return f"ENDED {code}"
        except Stop:
            return "SENT " + "\n".join(map(str, sent))
        except SystemExit as e:
            return f"REFUSED {e}"
        finally:
            sys.argv, review.anthropic.Anthropic = old[:2]
            bulk.anthropic.Anthropic = old[2]

    value = "orchid-" + "Lantern-4471"
    env_text = f"SERVICE_PASSWORD={value}\n"
    says = "which looks like a secret file. Nothing was sent."
    beside = new_repo(tmp / "beside", {"readme.md": "plain\n", ".gitignore": ".env\n", "docs/review-checklist.md": "Look at the tests.\n"})
    b0 = run(beside, "rev-parse", "HEAD")
    write(beside, {"readme.md": "plain, more\n", ".env": env_text})
    commit(beside, "more words")
    ask = ["--repo", beside, "--base", b0, "--out", tmp / "never3.md"]
    check("control: a review with nothing secret beside the diff is sent", outcome(review.main, *ask), "SENT ")
    check("--focus with a key-like file's value is refused", outcome(review.main, *ask, "--focus", f"does {value} still work"),
          f"REFUSED --focus holds text of .env (not in git), {says}")
    write(beside, {"docs/review-checklist.md": f"Look at the tests.\nSign in with {value}\n"})
    check("a checklist with a key-like file's value is refused", outcome(review.main, *ask),
          f"REFUSED The checklist holds text of .env (not in git), {says}")
    write(beside, {"docs/review-checklist.md": "Look at the tests.\n", "readme.md": "plain, more still\n"})
    commit(beside, f"use {value} for the test server")
    check("a commit subject with a key-like file's value is refused", outcome(review.main, *ask),
          f"REFUSED A commit message holds text of .env (not in git), {says}")

    # 6. bulk.py sends by the same rules: key-like files left out by name, and the whole batch refused for key or
    #    token text, a copy of a key-like file, or one of its values, unless origin already shows it.
    def batch(repo, job="readmes", *more):
        return outcome(bulk.main, "submit", job, "--repo", repo, *more)

    pages = new_repo(tmp / "pages", {"README.md": "A plain page.\n", ".gitignore": ".env\n", "docs/.env.d/notes.md": "SECRET-bulk-0\n"})
    out = batch(pages)
    check("control: an ordinary page is sent", out.startswith("SENT ") and "A plain page." in out, True)
    check("a key-like file is left out of a batch", (leaks(out), "notes.md" in out), ([], False))
    for text in KEY_TEXT:
        write(pages, {"docs/a.md": f"A page.\n{text}"})
        run(pages, "add", "-A")
        check(f"a batch with key text is refused ({text[:12]!r})", batch(pages),
              "REFUSED docs/a.md holds text that looks like a private key or an access token. Nothing was sent.")
    write(pages, {"docs/a.md": "SECRET-bulk-0\n"})
    check("a batch with a copy of a key-like file is refused", batch(pages),
          "REFUSED docs/a.md holds the same content as a file that looks like a secret file. Nothing was sent.")
    write(pages, {"docs/a.md": f"Sign in with {value} first.\n", ".env": env_text})
    held = f"REFUSED docs/a.md holds text of .env (not in git), {says}"
    check("a batch with a key-like file's value is refused", batch(pages), held)
    check("a dry run refuses what a real one would", batch(pages, "readmes", "--dry-run"), held)
    commit(pages, "the page")
    check("a value committed but shown to no one yet is still refused", batch(pages), held)
    run(pages, "update-ref", "refs/remotes/origin/main", "HEAD")
    check("a value origin already shows is sent", batch(pages).startswith("SENT "), True)
    # a rule under a heading reads as one long mark once its line end is gone: no line of origin holds that mark
    write(pages, {"docs/a.md": "A page\n" + "-" * 24 + "\n", ".env": "x=e" + "-" * 24 + "\n"})
    commit(pages, "a rule")
    check("control: a mark made of two lines is refused while it is new", batch(pages).startswith("REFUSED docs/a.md"), True)
    run(pages, "update-ref", "refs/remotes/origin/main", "HEAD")
    (pages / "docs/a.md").write_bytes(b"A page\r\n" + b"-" * 24 + b"\r\n")
    check("a file origin holds with the same lines is sent", batch(pages).startswith("SENT "), True)

    # a copy is a copy with the other line ending, or with a byte-order mark
    copied = b"FIRST=yes\nSECOND=no\n"
    for name, page in (("CRLF", copied.replace(b"\n", b"\r\n")), ("a byte-order mark", b"\xef\xbb\xbf" + copied)):
        for held, shown in ((copied, page), (page, copied)):
            (pages / ".env").write_bytes(held)
            (pages / "docs/a.md").write_bytes(shown)
            check(f"a copy that differs only by {name} is refused ({held[:4]!r}, {shown[:4]!r})", batch(pages),
                  "REFUSED docs/a.md holds the same content as a file that looks like a secret file. Nothing was sent.")

    # a key-like file committed and deleted again since the last push
    past = new_repo(tmp / "unpushed", {"README.md": "A plain page.\n"})
    run(past, "update-ref", "refs/remotes/origin/main", "HEAD")
    write(past, {".env": env_text})
    commit(past, "by mistake")
    (past / ".env").unlink()
    write(past, {"README.md": f"Sign in with {value} first.\n"})
    commit(past, "out again")
    check("a value of a key-like file that only an unpushed commit holds is refused", batch(past),
          f"REFUSED README.md holds text of .env, {says}")

    # a page deleted here and not yet in a commit
    gone = new_repo(tmp / "deleted", {"README.md": "A plain page.\n", "docs/b.md": "Another.\n"})
    (gone / "docs/b.md").unlink()
    out = batch(gone)
    check("a deleted page is left out and the rest is sent", (out.startswith("SENT "), "A plain page." in out), (True, True))

    def batch_file(repo, text, *more):
        f = tmp / "issues.json"
        f.write_text(text, encoding="utf-8")
        return batch(repo, "issues", "--issues-json", f, *more)

    def batch_issues(repo, body, *more):
        return batch_file(repo, bulk.json.dumps([{"id": "app#7", "title": "A title", "body": body, "labels": ["bug"]}]), *more)

    write(beside, {".env": f'SERVICE_PASSWORD={value}\nQUOTED=say"{value}"twice\n'})
    nowhere = tmp / "nowhere"
    nowhere.mkdir()
    bare = new_repo(tmp / "no-secrets", {"readme.md": "plain\n"})
    check("control: ordinary issues are sent", "Plain words." in batch_issues(beside, "Plain words."), True)
    check("issues are not sent from outside a repository", batch_issues(nowhere, "Plain words.").startswith("REFUSED git "), True)
    token = "REFUSED app#7 holds text that looks like a private key or an access token. Nothing was sent."
    for text in KEY_TEXT:
        check(f"issues with key text are refused ({text[:12]!r})", batch_issues(bare, f"First line.\n{text}"), token)
    check("issues with a key-like file's value are refused", batch_issues(beside, f"Sign in with {value}"),
          f"REFUSED app#7 holds text of .env (not in git), {says}")
    check("control: issues are sent when only another repository holds the value",
          batch_issues(bare, f"Sign in with {value}").startswith("SENT "), True)
    check("issues are held against every repository given", batch_issues(bare, f"Sign in with {value}", "--repo", beside),
          f"REFUSED app#7 holds text of beside/.env (not in git), {says}")
    check("issues stop when one of the repositories cannot be read",
          batch_issues(bare, "Plain words.", "--repo", nowhere).startswith("REFUSED git "), True)
    needs = "REFUSED The issues job needs --issues-json and --repo for each repository the issues belong to. Nothing was sent."
    os.chdir(bare)
    check("issues without a repository named are refused", outcome(bulk.main, "submit", "issues", "--issues-json", tmp / "issues.json"), needs)
    os.chdir(HERE)
    check("the issues job without its file is refused", batch(bare, "issues"), needs)
    # the launcher stops at a folder that is not there: nothing is fetched, and bulk.py is never started
    made = subprocess.run(["powershell", "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", str(HERE / "Invoke-ClaudeBulk.ps1"),
                           "-Job", "issues", "-Repo", str(tmp / "not-there"), "-DryRun"], capture_output=True, text=True)
    said = "".join((made.stdout + made.stderr).split())  # Windows PowerShell wraps its errors anywhere
    check("the launcher stops at a mistyped -Repo", (made.returncode, "PathNotFound" in said, "Nothingwassent" in said, "ghcouldnot" in said,
           "ClaudeAPIkey" in said),
          (1, True, False, False, False))
    check("a page job takes one repository", batch(bare, "readmes", "--repo", beside),
          "REFUSED The readmes job reads one repository: give --repo once.")
    write(bare, {".env": "SERVICE_PASSWORD=8350274619\n"})
    check("a value written as a number is refused", batch_issues(bare, 8350274619),
          f"REFUSED app#7 holds text of .env (not in git), {says}")
    for text in ('{"id": "app#7"}', '["app#7"]'):
        check(f"a file that is not a list of issues is refused ({text})", batch_file(bare, text),
              "REFUSED The issues file is not a list of issues. Nothing was sent.")
    check("a file that is not JSON is refused", batch_file(bare, "").startswith("REFUSED The issues file could not be read"), True)

    # a dry run sends nothing, so it makes no client
    def no_client(*a, **k):
        raise AssertionError("a client was made")
    old_argv, real = sys.argv, bulk.anthropic.Anthropic
    sys.argv = ["bulk.py", "submit", "readmes", "--repo", str(statr), "--dry-run"]
    bulk.anthropic.Anthropic = no_client
    try:
        check("a dry run makes no client", bulk.main(), 0)
    except AssertionError as e:
        check("a dry run makes no client", str(e), 0)
    finally:
        sys.argv, bulk.anthropic.Anthropic = old_argv, real

    # 7. git runs without the API key, in review.py and in bulk.py; a control shows git would see it.
    os.environ["ANTHROPIC_API_KEY"] = "sk-marker-not-a-key"
    os.environ["anthropic_other"] = "lower-marker"
    show = ["-c", "alias.showenv=!env", "showenv"]
    control = subprocess.run(["git", "-C", str(names), *show], capture_output=True, text=True).stdout
    check("control: git sees the key without the clean environment", "sk-marker-not-a-key" in control, True)
    check("review.git does not pass the key to git", "sk-marker-not-a-key" in review.git(names, *show), False)
    check("bulk.git does not pass the key to git", "sk-marker-not-a-key" in bulk.git(names, *show), False)
    check("git_env drops ANTHROPIC_ in any letter case", "lower-marker" in str(git_env()), False)
    check("git_env keeps the rest", git_env().get("GIT_CONFIG_COUNT"), "5")
    del os.environ["ANTHROPIC_API_KEY"], os.environ["anthropic_other"]

# 8. Every package is pinned with its hashes, and the installer insists on them.
req = (HERE / "requirements.txt").read_text(encoding="utf-8").replace("\r\n", "\n")
logical = req.replace("\\\n", " ").splitlines()
pins = [line for line in logical if line.strip() and not line.lstrip().startswith("#")]
check("every requirement line is a pin with hashes", all("==" in p and "--hash=" in p for p in pins), True)
check("requirements.txt pins anthropic", any(p.startswith("anthropic==") for p in pins), True)
for p in pins:
    name = p.split("==")[0].strip()
    check(f"{name} is pinned exactly", bool(re.match(r"^[A-Za-z0-9._-]+==[^\s;]+", p)), True)
    check(f"{name} has a hash", "--hash=sha256:" in p, True)
check("requirements.in names anthropic", "anthropic==" in (HERE / "requirements.in").read_text(encoding="utf-8"), True)
ps = (HERE / "ClaudeTools.ps1").read_text(encoding="utf-8")
install = [line for line in ps.splitlines() if "pip install" in line and not line.lstrip().startswith("#")]
check("ClaudeTools.ps1 installs once", len(install), 1)
check("the install needs the hashes", "--require-hashes" in install[0], True)
check("the install takes wheels only", "--only-binary ':all:'" in install[0], True)
# pip keeps a package already there at the pinned version without checking its hash, and never removes one the pins
# stopped naming: the environment is made again from empty before every install.
makes = [line for line in ps.splitlines() if "-m venv" in line and not line.lstrip().startswith("#")]
check("ClaudeTools.ps1 makes the environment once", len(makes), 1)
check("the environment is made from empty", "--clear" in makes[0] if makes else False, True)
check("the environment is made before the install", ps.find(makes[0]) < ps.find(install[0]) if makes else False, True)

# tests\check.ps1 reads this line: a run with none did not get to its end
print(f"{ran - fails} passed, {fails} failed")
sys.exit(fails)
