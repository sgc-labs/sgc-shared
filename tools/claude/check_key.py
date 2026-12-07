# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
"""Checks that the saved Claude API key works, with the smallest request there is (#11).

Run by Set-ClaudeKey.ps1 through ClaudeTools.ps1, which puts the key in ANTHROPIC_API_KEY for
this process only. Prints nothing about the key itself.
"""

import sys

import anthropic


def main() -> int:
    client = anthropic.Anthropic()
    try:
        client.models.retrieve("claude-haiku-5-5")
    except anthropic.AuthenticationError:
        print("The key was refused by Anthropic (wrong, revoked or mistyped).", file=sys.stderr)
        return 1
    except anthropic.PermissionDeniedError:
        print("The key works but has no permission to use the API.", file=sys.stderr)
        return 1
    except anthropic.APIConnectionError as e:
        # The underlying error says why (proxy, certificate, name lookup, timeout); it holds no key.
        cause = e.__cause__ or e.__context__
        detail = f"{type(cause).__name__}: {cause}" if cause else str(e)
        print(f"Could not reach Anthropic at {client.base_url}. Check the internet connection.\n"
              f"  Details: {detail[:500]}", file=sys.stderr)
        return 1
    except anthropic.APIStatusError as e:
        print(f"Anthropic answered with an error ({e.status_code}).", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
