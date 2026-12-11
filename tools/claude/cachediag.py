# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
"""Cache diagnostics for the Claude API wrappers (review.py, bulk.py).

The usage numbers on every response say THAT the prompt cache missed; the opt-in `diagnostics`
object says WHERE the prompt changed since the previous request (model, system, tools or
messages). Docs: https://platform.claude.com/docs/en/build-with-claude/cache-diagnostics.md

How it is used (read from those docs on 12 Dec 2026, and from the pinned SDK's types):
- Send `diagnostics={"previous_message_id": None}` on the first request and the previous
  response's `id` on each later one, in a chain. Every request must carry it: the server keeps a
  fingerprint only for requests that opted in. No beta header.
- The response's `diagnostics` is None (nothing diverged before the last breakpoint, or no
  opt-in), `{"cache_miss_reason": None}` (comparison not ready: inconclusive), or a reason whose
  `type` is one of model_changed, system_changed, tools_changed, messages_changed (these four also
  carry `cache_missed_input_tokens`, an estimate), previous_message_not_found, unavailable.
- It never fails a request, and it only reports what it can compare. It cannot be threaded through
  a Message Batch: a batch's requests are all made before any response id exists.

This module holds only the plain logic, so the tests need no network (test_cachediag.py).
"""

from __future__ import annotations

from dataclasses import dataclass, field

# Reasons that mean the request itself changed (a bug in how the prompt is built, to fix).
CHANGED = ("model_changed", "system_changed", "tools_changed", "messages_changed")
# Reasons that mean no comparison was made: not evidence of a change.
NO_COMPARISON = ("previous_message_not_found", "unavailable")

WHAT = {
    "model_changed": "the model differs from the previous request",
    "system_changed": "the system prompt differs (a timestamp or id inside it?)",
    "tools_changed": "the tool list differs (order, or a schema written differently each time?)",
    "messages_changed": "an earlier message was altered, reordered or dropped instead of appended to",
    "previous_message_not_found": "the server holds no record of the previous request",
    "unavailable": "the server could not compare (another setting differs, or the chat is very long)",
}


def first_turn():
    """The opt-in for a run's first request."""
    return {"previous_message_id": None}


def after(message_id: str):
    """The opt-in for the request that follows the response `message_id`."""
    return {"previous_message_id": message_id}


def reason_of(message):
    """(type, cache_missed_input_tokens) from a response, or None when it has no reason to show
    (no diagnostics, nothing diverged, or the comparison was not ready)."""
    d = getattr(message, "diagnostics", None)
    r = getattr(d, "cache_miss_reason", None) if d is not None else None
    if r is None:
        return None
    return getattr(r, "type", None), getattr(r, "cache_missed_input_tokens", None)


@dataclass
class Tally:
    """What a run learned about its cache, turn by turn."""

    turns: int = 0
    cache_read: int = 0
    reasons: list = field(default_factory=list)  # (turn number, type, estimated tokens or None)

    def add(self, message):
        self.turns += 1
        self.cache_read += getattr(message.usage, "cache_read_input_tokens", 0) or 0
        found = reason_of(message)
        if found is not None and found[0] is not None:
            self.reasons.append((self.turns, found[0], found[1]))

    def lines(self):
        """Footer lines for a report: empty when the cache behaved (or there is nothing to say)."""
        out = []
        changed = [r for r in self.reasons if r[1] in CHANGED]
        no_look = [r for r in self.reasons if r[1] in NO_COMPARISON]
        for turn, kind, missed in changed:
            size = f", about {missed:,} tokens after it" if isinstance(missed, int) else ""
            out.append(f"Cache miss on request {turn}: {kind}, {WHAT[kind]}{size}.")
        if no_look:
            kinds = ", ".join(sorted({r[1] for r in no_look}))
            out.append(f"Cache diagnostics could not compare {len(no_look)} request(s) ({kinds}).")
        if self.turns >= 2 and self.cache_read == 0 and not changed:
            out.append(
                f"No cache reads in {self.turns} requests and no reason given: the prompt may be shorter than "
                "the model's minimum cacheable length, or the cache expired between requests."
            )
        return out


def chain(runner, message):
    """Point the runner's NEXT request at this response, so the chain of diagnostics continues.
    Call it once per response, before the runner is asked for the next one."""
    mid = getattr(message, "id", None)
    if not mid:
        return
    runner.set_messages_params(lambda params: {**params, "diagnostics": after(mid)})


def batch_lines(requests: int, cache_read: int, cache_write: int):
    """The standing check for a Message Batch, which cannot carry diagnostics. Its requests share
    one system prompt, so after the first few it should read from the cache; caching in a batch is
    best-effort, so a lone zero is a prompt to look, not a failure."""
    if requests < 2 or cache_read > 0:
        return []
    if cache_write == 0:
        why = "nothing was written to it either, so the shared prompt may be under the model's minimum cacheable length"
    else:
        why = "yet it wrote to it, so the requests may have run too far apart, or the shared prompt differs between them"
    return [f"No cache reads across {requests} requests; {why}. Batch caching is best-effort, and a batch cannot carry cache diagnostics."]
