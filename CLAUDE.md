# sgc-shared

The SGC Labs family's shared library. This file is binding in every session; read and follow it before any work (`DESIGN_SYSTEM.md` before any UI, wording, installer or documentation work):

@AGENTS.md

The pre-release gate (AGENTS.md, section 7) is non-negotiable: run it unasked before any version bump, final build, tag or release, and never work around it. The hooks that check it are a guard against mistakes and run only where they are switched on, so a hook that says nothing is not a pass.
