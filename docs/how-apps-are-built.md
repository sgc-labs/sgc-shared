<!-- SPDX-License-Identifier: GPL-3.0-or-later
     Copyright (C) 2026 SGC Labs contributors -->

# How SGC Labs apps are built

SGC Labs makes free Windows apps: Puddle Jumper, Chappa'ai and MALP, and a library they share (this repository). They are free software under the GPL, version 3 or later.

## Who does the work

The apps are written with a lot of help from AI. Most of the code, tests and documentation are written by Claude, an AI model made by Anthropic, working as the project's developer. A person runs the project: they decide what each app is for, what it should and should not do, how it should look, and whether a release goes out.

We say this up front because you should know how the software you run was made. The files in each repository that read like instructions (`AGENTS.md` and `CLAUDE.md`) are exactly that: the rules the AI works under. They are public on purpose.

## How the work is checked

AI makes mistakes, so nothing is trusted because it was written with confidence. Every change goes through the same checks:

- **Tests.** Each repository has a full check: its automated tests, including tests of the windows, and the project's own rule checks. It has to pass on the exact commit before that commit is pushed. GitHub builds and tests it again.
- **A second, independent reader.** At each milestone and before every release, an AI model from a different company (Google's Gemini, run through its Antigravity tool) reads the code, the pictures of the windows and the installer pages against the published rules. It gets only those files and the rules, not our explanations. Every serious finding is fixed and the review runs again. A finding we disagree with goes to the person who runs the project to decide.
- **The real installer, on real Windows.** Before an app with an installer is released, the exact setup file that will be published is installed, repaired, updated and removed in test virtual machines. Puddle Jumper's test runs on Windows 10 and Windows 11 and includes sharing for real, over the internet.
- **A release needs a person's yes.** The rules say nothing is tagged or published until the person who runs the project approves it.

The pictures of the windows are made by scripts from the real app, not drawn by hand. Commits are signed.

## What this does not promise

Checks catch a lot, not everything. The apps are not code-signed yet, so Windows may warn before it runs them. Windows 10 and Windows 11 are tested in virtual machines, not on every kind of PC. If something is wrong, open an issue. If it is a security problem, report it privately, as SECURITY.md says.
