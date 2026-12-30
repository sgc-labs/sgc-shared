<!-- SPDX-License-Identifier: GPL-3.0-or-later
     Copyright (C) 2026 SGC Labs contributors -->

# Claude API tools

Scripts for the developer that review code and texts with Claude, through the Claude API and with your own key. Each run costs money, billed to the account of that key. Nothing here is part of an app.

| Script | What it does | Default model | Changes anything? |
|---|---|---|---|
| `Set-ClaudeKey.ps1` | Saves the API key, once. `-Remove` deletes it | - | Only the saved key |
| `Invoke-ClaudeReview.ps1` | Reviews the commits since a base (default `origin/main`) and writes a report | Opus 5.6 | No: it can only read tracked files |
| `Invoke-ClaudeBulk.ps1` | Half-price batch jobs: `wording`, `readmes`, `issues` | Sonnet 5.6 | No: it only writes a report of proposals |

## Setting it up

1. In the Claude Console (platform.claude.com), make a key under **Settings → API keys**, and set a monthly limit under **Settings → Limits**.
2. Run `Set-ClaudeKey.ps1` and paste the key. It does not show on screen. One tiny request checks it.

You need Python 3.11 or later from python.org, with the `py` launcher. The first run installs the packages of `requirements.txt`, each pinned with its hashes and taken ready-built only, so no package runs a build of its own on your PC. To change one, change `requirements.in` and run `pip-compile --generate-hashes --strip-extras requirements.in`.

Everything is kept in `$HOME\.sgc-labs`, outside every repository: the key, the Python environment, reports and batches. The key is encrypted with Windows DPAPI, so only your Windows account on this PC can read it. It is never printed, never in a file in plain text, and never set for the whole account: Claude Code reads `ANTHROPIC_API_KEY` too, and would bill its own sessions to the key.

## Using them

```powershell
.\tools\claude\Invoke-ClaudeReview.ps1 -Repo <repository> -Focus 'the new elevation path'
.\tools\claude\Invoke-ClaudeBulk.ps1 -Job wording -Repo <repository>
.\tools\claude\Invoke-ClaudeBulk.ps1 -Collect msgbatch_... -Wait
```

- Check every finding against the code before you act on it. The review is a second pair of eyes, not a gate.
- A batch is usually ready within the hour, and always within 24 hours.
- `-DryRun` counts a batch's requests and sends none. It still needs the saved key.
- `issues` reads the open issues of `Chappaai`, `PuddleJumper`, `MALP` and `sgc-shared`. Your GitHub sign-in must have access to them, and their folders must be in or beside `-Repo`.
- Each script prints an estimate of the cost. The Console shows what was charged.
- The end of a report says when the prompt cache did not work, and why if the API says so.

## What is sent, and what is held back

A review can read only what git tracks. `review.py` holds the exact lists of what is never sent:

- **Key-like files,** by name, also when tracked: keys, certificates, password stores, credential and `.env` files and their backup copies, in the repository and in each submodule the change moves.
- **A change that carries such a file's content under another name,** or a piece of it, is refused whole. The key-like files that are ignored or not committed are compared as well, up to 1 MiB each. Content that an ordinary file already shows at the base does not count.
- **Anything that looks like a private key or an access token** in the diff, in a file it shows, in the list of files or in the commit messages stops the run before it sends. A file with one that the reviewer asks for later is not shown to it.
- **The commit messages, the checklist and `-Focus`** are held against the same values.

A batch follows the same rules: the whole batch is refused when one text in it breaks them.

**What it cannot recognise:**
- A value cut into short pieces, one of 8 to 15 characters split over two lines, one under 8 characters, or one encoded another way.
- A value that looks harmless: a plain word, a version, a host name, a media type, a .NET type name, a NAME_IN_CAPITALS or a bare web address. It counts only when the setting's name says it is a secret.
- An edit that is not committed, in a file the tools read, is tested only for key and token formats.

Look for those yourself.

`test_review.py` and `test_cachediag.py` check this without a network or a cost. `tests\check.ps1` runs both, and fails without Python.
