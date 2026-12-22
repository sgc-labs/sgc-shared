<!-- SPDX-License-Identifier: GPL-3.0-or-later
     Copyright (C) 2026 SGC Labs contributors -->

# Claude API tools

Scripts that do review and bulk work with Claude through the Claude API, using your own API key. Each run costs money, billed to the account the key belongs to. These are developer tools only: nothing here is part of an app.

| Script | What it does | Default model | Changes anything? |
|---|---|---|---|
| `Set-ClaudeKey.ps1` | Saves the API key, once | - | Only the saved key |
| `Invoke-ClaudeReview.ps1` | Reviews the commits since a base (default `origin/main`) and writes a report | Opus 5.6 | No: it can only read tracked files |
| `Invoke-ClaudeBulk.ps1` | Half-price batch jobs: `wording`, `readmes`, `issues` | Sonnet 5.6 | No: it only writes a report of proposals |

The commands below assume the four repositories are cloned side by side in `$HOME\sgc-labs`. Change the paths if yours are elsewhere.

## Setting it up

1. **Sign in** to the Claude Console (platform.claude.com).
2. **Make a key** under **Settings → API keys**.
   - Under **Settings → Limits**, set a monthly spend limit, so a mistake can't run up a bill.
3. **Save the key.** In an ordinary PowerShell window, run:

   ```powershell
   & "$HOME\sgc-labs\sgc-shared\tools\claude\Set-ClaudeKey.ps1"
   ```

   Paste the key when asked; it won't show on screen. The script checks the key with one tiny request, then saves it.

The first run also sets up the Python packages in `requirements.txt`, which takes about a minute. It needs Python 3.11 or later from python.org, with the `py` launcher. Every package there is pinned with its hashes, so pip installs nothing else and nothing whose download does not match, and it takes only ready-built packages (wheels), so no package runs its own build on your PC. The file is made from `requirements.in` with `pip-compile --generate-hashes --strip-extras requirements.in` (from `pip-tools`); change `requirements.in`, never the list itself.

## Where things are kept

Everything lives in `$HOME\.sgc-labs`, outside every repository:

| Path | What |
|---|---|
| `claude-key.dat` | The key, encrypted with Windows DPAPI: only your Windows account on this PC can read it |
| `claude-venv\` | The Python environment with the pinned packages |
| `reports\` | Review reports and batch reports |
| `batches\` | What is needed to read a batch back |

It's not in AppData, because the Claude desktop app keeps its own private copy of AppData. A key saved from there would be invisible to an ordinary PowerShell window, and the other way round.

The key is never written to a file in plain text, never printed and never set for your whole Windows account. Claude Code reads `ANTHROPIC_API_KEY` too, and with the key set account-wide it would bill its own sessions to the key instead of your usual sign-in. The scripts put the key in that variable for the one Python process that needs it, and take it out again straight after. To delete the saved key:

```powershell
& "$HOME\sgc-labs\sgc-shared\tools\claude\Set-ClaudeKey.ps1" -Remove
```

## Using them

Review the commits on the current branch that aren't on `origin/main`:

```powershell
& "$HOME\sgc-labs\sgc-shared\tools\claude\Invoke-ClaudeReview.ps1" -Repo "$HOME\sgc-labs\PuddleJumper" -Focus 'the new elevation path'
```

- The reviewer reads the diff, then whichever **tracked** files it needs: what git tracks is what GitHub holds, so untracked notes and keys are out of reach. Key-like files are refused even when tracked, and the diff it is sent leaves them out, in the repository and in each submodule the change moves: every name the audit runner refuses, and more (`review.py` lists them: key, certificate and password-store types and their `.bak`-style copies, SSH and Tor key names, credential files, and `.env` files and folders), in any letter case. The list of changed files leaves them out too and says only how many. A change that would send such a file's content under any name is refused whole: a file moved or copied to an ordinary name, in the change as a whole or in any one of its commits, a file with exactly the content of a key-like file, or diff text that holds 16 characters in a row of one with no space among them, a whole line of 20 or more, or a whole value of 8 or more after a name, unless ordinary files at the base already show it. A bare web address does not count, nor, unless its name says it is a secret, does a .NET type name, a NAME_IN_CAPITALS, a plain word, a version, a host name or a media type (`NODE_ENV=development`). The key-like files of the repository and of every submodule the change moves count together, and so do those the checkouts hold but no commit does: an ignored `.env`, one only staged, an edit not committed (up to 1 MiB each; they are read here and never sent). A value cut into shorter pieces, one of 8 to 15 characters split over two lines, or one encoded another way, is not recognised. The commit messages, the checklist and `-Focus` are held against the same values. An edit not committed in a file the tools read is tested only for key and token formats. Nothing that looks like a private key or an access token is sent either, whatever file it is in: the review stops before sending if the diff, the commit messages or the list of changed files holds one, or if any file the diff shows holds one anywhere in it, and the tools do not show a file that does. git runs without the key in its environment.
- It writes `reports\review-<repo>-<commit>.md` and prints an estimate of the cost.
- Each finding names a file, a line and a failure. Check every finding against the code before acting on it: the review is a second pair of eyes, not a gate.

Send a batch, then read it back (batches usually finish within the hour, always within 24 hours):

```powershell
& "$HOME\sgc-labs\sgc-shared\tools\claude\Invoke-ClaudeBulk.ps1" -Job wording -Repo "$HOME\sgc-labs\PuddleJumper"
```
```powershell
& "$HOME\sgc-labs\sgc-shared\tools\claude\Invoke-ClaudeBulk.ps1" -Collect msgbatch_... -Wait
```

The jobs:

- `wording` sends one request per user-facing file and checks it against the house rules for beginner wording.
- `readmes` reads each README and doc as a stranger would.
- `issues` (your GitHub sign-in needs access to all four repositories) reads every open issue in them and proposes a tidy-up.

A batch follows the same rules as a review: key-like files are left out, and the whole batch is refused when a text in it looks like a key or a token, is a copy of a key-like file in `-Repo`, or holds one of its values that it does not find in an ordinary file already on `origin`. The `issues` job uses the key-like files of all four repositories, so their folders must be in or beside `-Repo`.

`-DryRun` counts the requests without sending any, but it still needs the saved key. A batch costs half the normal price.

## Costs

Each script prints an estimate, worked out on your PC from the token counts. The Console's **Usage** and **Billing** pages show what was actually charged. Measured on the first real runs (5 Dec 2026):

- A review of a 36-line change on Sonnet at `low` effort: about $0.03. Opus costs twice as much per token as Sonnet, and higher effort reads more, so a real Opus review at `high` effort costs several times that.
- A `wording` batch of one 6 KB file on Sonnet at `low` effort: under one cent. A `wording` batch over Chappa'ai covers about 110 files, many of them larger.

## Cache diagnostics

The report's last lines say how the prompt cache behaved, so a silent regression in how a prompt is built shows up as a line, not as a bigger bill.

- **Review** (`Invoke-ClaudeReview.ps1`) opts in to the API's cache diagnostics on every request, chained to the previous response (`cachediag.py`; docs: platform.claude.com, "Cache diagnostics"). When a request misses the cache because the model, the system prompt, the tools or an earlier message changed, the footer names which and about how many tokens. It also says so when no request read from the cache and no reason was given. Nothing is printed when the cache worked.
- **Bulk** (`Invoke-ClaudeBulk.ps1`) cannot chain: a batch's requests are all made before any response exists to point at. It only prints a note when a batch of two or more requests read nothing from the cache. Caching in a batch is best-effort, so that note is a prompt to look, not a fault.

`test_cachediag.py` runs both against a fake local API (no network, nothing charged): `& "$HOME\.sgc-labs\claude-venv\Scripts\python.exe" tools\claude\test_cachediag.py`. `tests\check.ps1` runs both files, and fails without Python. Run them yourself after changing these scripts. `test_review.py` checks what they hand out, in throwaway repositories: that the diff leaves key-like files out (submodules included) and covers every name the audit runner refuses, that a key moved to an ordinary name or written into an ordinary file is not sent, that the tools refuse them, that git runs without the key, and that every package is pinned with its hashes. Run it the same way.
