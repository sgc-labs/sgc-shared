# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
"""The environment these tools run git in: this process's own, less every ANTHROPIC_ variable.

The launcher (ClaudeTools.ps1) puts the API key in ANTHROPIC_API_KEY for the Python process only.
git can start other programs that a repository's own settings name (an fsmonitor hook for
`git status`, an external diff, a filter, a credential helper), and each would inherit the key, so
git never gets it."""

from __future__ import annotations

import os


def git_env() -> dict[str, str]:
    return {k: v for k, v in os.environ.items() if not k.upper().startswith("ANTHROPIC_")}
