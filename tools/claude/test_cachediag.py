# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
"""Tests for cache diagnostics in the API wrappers (cachediag.py, review.py, bulk.py). No network and
nothing charged: the reviewer's loop runs against a fake transport that answers like the API. Run with
the tools' own Python:
    & "$HOME\\.sgc-labs\\claude-venv\\Scripts\\python.exe" tools\\claude\\test_cachediag.py
Exits with the number of failures."""

import json
import pathlib
import sys

import anthropic
import httpx2 as httpx
from anthropic import beta_tool

sys.path.insert(0, str(pathlib.Path(__file__).resolve().parent))
import cachediag  # noqa: E402
import review  # noqa: E402

fails = 0


def check(label, got, want):
    global fails
    if got != want:
        fails += 1
        print(f"FAIL  {label}: {got!r}, wanted {want!r}")


def msg(mid, text="ok", read=0, write=0, diagnostics=None, stop="end_turn", content=None):
    body = {
        "id": mid, "type": "message", "role": "assistant", "model": "claude-opus-5-5",
        "content": content or [{"type": "text", "text": text}],
        "stop_reason": stop, "stop_sequence": None,
        "usage": {"input_tokens": 10, "output_tokens": 5, "cache_read_input_tokens": read,
                  "cache_creation_input_tokens": write},
    }
    if diagnostics is not None:
        body["diagnostics"] = diagnostics
    return body


def fake_client(replies):
    """A client whose requests are recorded in `seen` and answered from `replies`, in order."""
    seen = []

    def handler(request: httpx.Request):
        seen.append(json.loads(request.content))
        return httpx.Response(200, json=replies[len(seen) - 1])

    client = anthropic.Anthropic(api_key="test", http_client=httpx.Client(transport=httpx.MockTransport(handler)),
                                 max_retries=0)
    return client, seen


# ---- the plain logic
check("first turn opt-in", cachediag.first_turn(), {"previous_message_id": None})
check("later opt-in", cachediag.after("msg_1"), {"previous_message_id": "msg_1"})


def parsed(reply):
    return anthropic.types.beta.BetaMessage.model_validate(reply)


m_hit = parsed(msg("msg_a", read=900, diagnostics=None))
m_sys = parsed(msg("msg_b", diagnostics={"cache_miss_reason": {"type": "system_changed", "cache_missed_input_tokens": 41850}}))
m_pending = parsed(msg("msg_c", diagnostics={"cache_miss_reason": None}))
m_nf = parsed(msg("msg_d", diagnostics={"cache_miss_reason": {"type": "previous_message_not_found"}}))
check("no diagnostics -> nothing to show", cachediag.reason_of(m_hit), None)
check("pending comparison -> nothing to show", cachediag.reason_of(m_pending), None)
check("a reason with its size", cachediag.reason_of(m_sys), ("system_changed", 41850))
check("a reason without a size", cachediag.reason_of(m_nf), ("previous_message_not_found", None))

t = cachediag.Tally()
t.add(m_hit)
t.add(m_hit)
check("healthy loop says nothing", t.lines(), [])

t = cachediag.Tally()
t.add(parsed(msg("m1")))
t.add(m_sys)
out = t.lines()
check("a changed prompt is named once, with no second note", len(out), 1)
check("names the request, the part and the size",
      out[0].startswith("Cache miss on request 2: system_changed") and "41,850" in out[0], True)

t = cachediag.Tally()
t.add(parsed(msg("m1")))
t.add(parsed(msg("m2")))
check("zero reads with no reason is flagged", len(t.lines()), 1)
check("one request alone is never flagged", cachediag.Tally(turns=0).lines(), [])
t1 = cachediag.Tally()
t1.add(parsed(msg("m1")))
check("a single request says nothing", t1.lines(), [])

t = cachediag.Tally()
t.add(parsed(msg("m1", read=500)))
t.add(m_nf)
check("not-found is 'could not compare', not 'changed'",
      [("could not compare" in x) for x in t.lines()], [True])

check("batch with reads says nothing", cachediag.batch_lines(5, 100, 10), [])
check("a lone request says nothing", cachediag.batch_lines(1, 0, 0), [])
check("batch with no reads is flagged", len(cachediag.batch_lines(5, 0, 0)), 1)
check("batch writing but never reading is flagged differently",
      "wrote" in cachediag.batch_lines(5, 0, 900)[0], True)

# ---- the reviewer's loop sends the chain: null, then each response's id
calls = {"n": 0}


@beta_tool
def look(path: str) -> str:
    """Return a fixed answer."""
    calls["n"] += 1
    return "text"


tool_turn = msg("msg_1", stop="tool_use", write=900,
                content=[{"type": "tool_use", "id": "toolu_1", "name": "look", "input": {"path": "a"}}])
final = msg("msg_2", read=900, write=20,
            diagnostics={"cache_miss_reason": {"type": "tools_changed", "cache_missed_input_tokens": 1200}})
client, seen = fake_client([tool_turn, final])
runner = client.beta.messages.tool_runner(
    model="claude-opus-5-5", max_tokens=100, system="s", messages=[{"role": "user", "content": "hi"}],
    tools=[look], max_iterations=5, diagnostics=cachediag.first_turn(),
)
used, last, tally = review.run_turns(runner)
check("two requests were made", len(seen), 2)
check("first request opts in with null", seen[0].get("diagnostics"), {"previous_message_id": None})
check("second request names the first response", seen[1].get("diagnostics"), {"previous_message_id": "msg_1"})
# The SDK's runner continues a server-held thread: the second request carries the tool result and a link to the
# first response, not the whole history. Chaining diagnostics must leave that link, and the result, alone.
check("the thread link survives the chain", seen[1].get("thread"), {"type": "continue", "previous_message_id": "msg_1"})
check("the tool result is still sent", [m["role"] for m in seen[1]["messages"]], ["user"])
check("the tool ran once", calls["n"], 1)
check("usage is summed", (used["cr"], used["cw"], used["in"], used["out"]), (900, 920, 20, 10))
check("the last message is returned", last.id, "msg_2")
check("the reason is recorded", [(r[0], r[1], r[2]) for r in tally.reasons], [(2, "tools_changed", 1200)])

# ---- the footer text of the review names the miss
check("review footer carries the diagnostics lines",
      review.cache_notes(tally) == tally.lines() and len(tally.lines()) == 1, True)

# ---- bulk's standing check reads its own totals
import bulk  # noqa: E402

check("bulk reports its no-read note", len(bulk.cache_notes(5, [10, 5, 0, 0])), 1)
check("bulk is quiet when reads happen", bulk.cache_notes(5, [10, 5, 300, 0]), [])

print(f"{fails} failure(s)")
sys.exit(fails)
