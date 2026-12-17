<!-- SPDX-License-Identifier: GPL-3.0-or-later
     Copyright (C) 2026 SGC Labs contributors -->

# Claude API tools

Scripts that do review and bulk work with Claude through the Claude API, using your own API key. Each run costs money, billed to the account the key belongs to. These are developer tools only: nothing here is part of an app.

| Script | What it does | Default model | Changes anything? |
|---|---|---|---|
| `Set-ClaudeKey.ps1` | Saves the API key, once | - | Only the saved key |
| `Invoke-ClaudeReview.ps1` | Reviews the commits since a base (default `origin/main`) and writes a report | Opus 5.5 | No: it can only read tracked files |
| `Invoke-ClaudeBulk.ps1` | Half-price batch jobs: `wording`, `readmes`, `issues` | Sonnet 5.5 | No: it only writes a report of proposals |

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

The first run also sets up the Python packages in `requirements.txt`, which takes about a minute. It needs Python 3.10 or later from python.org, with the `py` launcher.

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

- The reviewer reads the diff, then whichever **tracked** files it needs: what git tracks is what GitHub holds, so untracked notes and keys are out of reach. Key-like file types are refused even when tracked.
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

`-DryRun` counts the requests without sending any, but it still needs the saved key. A batch costs half the normal price.

## Costs

Each script prints an estimate, worked out on your PC from the token counts. The Console's **Usage** and **Billing** pages show what was actually charged. Measured on the first real runs (5 Dec 2026):

- A review of a 36-line change on Sonnet at `low` effort: about $0.03. Opus costs twice as much per token as Sonnet, and higher effort reads more, so a real Opus review at `high` effort costs several times that.
- A `wording` batch of one 6 KB file on Sonnet at `low` effort: under one cent. A `wording` batch over Chappa'ai covers about 110 files, many of them larger.

## Cache diagnostics

The report's last lines say how the prompt cache behaved, so a silent regression in how a prompt is built shows up as a line, not as a bigger bill.

- **Review** (`Invoke-ClaudeReview.ps1`) opts in to the API's cache diagnostics on every request, chained to the previous response (`cachediag.py`; docs: platform.claude.com, "Cache diagnostics"). When a request misses the cache because the model, the system prompt, the tools or an earlier message changed, the footer names which and about how many tokens. It also says so when no request read from the cache and no reason was given. Nothing is printed when the cache worked.
- **Bulk** (`Invoke-ClaudeBulk.ps1`) cannot chain: a batch's requests are all made before any response exists to point at. It only prints a note when a batch of two or more requests read nothing from the cache. Caching in a batch is best-effort, so that note is a prompt to look, not a fault.

`test_cachediag.py` runs both against a fake local API (no network, nothing charged): `& "$HOME\.sgc-labs\claude-venv\Scripts\python.exe" tools\claude\test_cachediag.py`. Run it after changing these scripts.
