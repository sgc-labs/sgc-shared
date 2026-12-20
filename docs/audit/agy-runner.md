<!-- SPDX-License-Identifier: GPL-3.0-or-later
     Copyright (C) 2026 SGC Labs contributors -->

# The audit runner and agy: what it relies on

`tools/Invoke-AgyAudit.ps1` runs agy (the Antigravity CLI) for the family's audits (AGENTS.md, section 5); `tools/AgyKey.psm1` starts the agy process. This page lists what the runner takes as true about agy and about Windows, and how each fact was checked. Checked against agy 1.6.1 (`agy --version`), installed by winget (package `Google.AntigravityCLI`), on 19 and 20 Dec 2026. A new agy version is checked against this list before the runner is trusted with it.

## agy 1.6.1

| Fact the runner relies on | How it was checked |
|---|---|
| `--mode plan` runs agy read-only; `--print-timeout` limits a print-mode run; `--settings` takes settings for that session only, never saved, inline or as a file path; `--log-file` moves agy's log; `--no-server` runs agy on its own, not attached to a shared agy server. Each goes before the subcommand (`agy --no-server --settings <file> models`). | `agy --help` on 1.6.1, and every run made while building `-UseApiKey`. |
| agy signs in with a Gemini API key only when its settings say `"modelProvider": "gemini"` and the key is in `GEMINI_API_KEY`. | Antigravity's install page (antigravity.google/docs/cli/install), then one run of `agy models` with the key on 19 Dec: its log said `ChainedAuth: authenticated via gemini_api_key`. |
| Without those, agy signs in with the account it was set up with, and its log says `keyring`. | The same log line, in runs without the key. |
| `Get-AgySignIn` reads the last `ChainedAuth: authenticated via … (effective: …)` line of agy's log; that is how the runner knows which sign-in a run used. | The log of each run above. agy's log also names the signed-in account, so the runner keeps it only in the run's own folder, reads that one line, and deletes it with the folder. |
| Other ways agy signs in, or moves its folder: `GOOGLE_API_KEY`, `AGY_ADC_AUTH`, `GOOGLE_APPLICATION_CREDENTIALS`, `GEMINI_HOME`, `ANTIGRAVITY_APP_DATA_DIR`; `AGY_CLI_DISABLE_AUTO_UPDATE` turns its self-update off. A key run leaves the first five out of agy's environment and sets the last. | The names as they appear in agy 1.6.1's program file. Not documented by Antigravity; looked for again in each new version. |
| `agy models` lists the models a sign-in may use, one per line, the model's id first and a tab after it. With the key, the list has no `helium` models. | `agy models` with the key and without it, 19 Dec. |
| In a key run, `agy -p "/usage"` ends with exit code 2: the key has no plan allowance to show. | One run with the key, 19 Dec. |
| agy is a Go program and writes UTF-8. | Its output read as UTF-8 in every run; `AgyKey.psm1` reads it that way. |

## Windows

| Fact the runner relies on | How it was checked |
|---|---|
| A job object with `JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE` ends every process in it, and in any job nested in it, when its last handle is closed (also when the PowerShell holding it ends); `TerminateJobObject` ends them at once. | Microsoft Learn: "Job Objects" and "Nested Jobs". |
| A process started by a process in a job joins that job by default, so everything agy starts after it is put in the job is ended with it. agy is started first and put in the job a moment later (.NET cannot start a process suspended), so a process agy started in that moment is not in the job and is not ended with it; covering that too would need agy started suspended (`CREATE_SUSPENDED`) and resumed once it is in the job. | Microsoft Learn: "Job Objects", "AssignProcessToJobObject". |
| A process may be put in a job that is itself in another job (Windows 8 and later), so a runner started inside a job still works. | Microsoft Learn: "Nested Jobs", "AssignProcessToJobObject". |
| `AssignProcessToJobObject` needs `PROCESS_SET_QUOTA` and `PROCESS_TERMINATE` on the process, which a process's own starter has. | Microsoft Learn: "AssignProcessToJobObject". |
| Only if no job can be made, or agy cannot be put in it, the runner ends agy and what it started with `Process.Kill(true)` in PowerShell 7 and with `taskkill /T /F` in Windows PowerShell 5.1. Both follow the tree down from a running agy, so they reach what agy started only while agy is still running: once agy has ended, what it left running cannot be found this way and is not ended. | `Process.Kill(Boolean)` is found by reflection and used only where it exists (Microsoft Learn's search could not be reached for it on 20 Dec, so its documentation is still to be read); `taskkill /T` by its own help. The tests make the runner take this way (a hidden `-NoJob` switch of `Invoke-AgyProcess`, for the tests only) at the time limit, in PowerShell 7 and 5.1, with a stand-in agy that is still running, and check that it and the process it started are both gone. |
| Ctrl+C in PowerShell stops the pipeline and still runs every `finally` block in full, so the key search, the deletions and the clean-up still happen. | A probe in PowerShell 7 and 5.1 (`[powershell]::Create()` then `Stop()`, which is what Ctrl+C does), and the runner's own test of a stopped run. |
| Credential Manager keeps a generic credential's password as UTF-16 text, as `cmdkey` and the Credential Manager window store it. | `CredReadW` on a credential added by `cmdkey` in the tests. |
