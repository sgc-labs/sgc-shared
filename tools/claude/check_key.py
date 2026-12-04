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
    except anthropic.APIConnectionError:
        print("Could not reach Anthropic. Check the internet connection.", file=sys.stderr)
        return 1
    except anthropic.APIStatusError as e:
        print(f"Anthropic answered with an error ({e.status_code}).", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
