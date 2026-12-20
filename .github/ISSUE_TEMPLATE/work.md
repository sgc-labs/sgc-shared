---
# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
name: Work item
about: One piece of work, with how to tell it is done
labels: enhancement
---

Problem: What's wrong or missing, in plain words. What the person sees.

Plan: What we'll change, and which existing code to reuse (see `docs/review-checklist.md`). Anything the person reads gets a button for every fix and no jargon. If it touches an IPv4 address, NAT or a firewall, say what happens on IPv6 too.

Done when: A check anyone can run: a test, a screenshot, a command and its result. The finishing commit says `closes #N`. If something's left, a comment says what.
