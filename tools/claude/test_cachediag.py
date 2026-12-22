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

ran = fails = 0


def check(label, got, want):
    global ran, fails
    ran += 1
    if got != want:
        fails += 1
        print(f"FAIL  {label}: {got!r}, wanted {want!r}")


def msg(mid, text="ok", read=0, write=0, diagnostics=None, stop="end_turn", content=None):
    body = {
        "id": mid, "type": "message", "role": "assistant", "model": "claude-opus-5-6",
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
    model="claude-opus-5-6", max_tokens=100, system="s", messages=[{"role": "user", "content": "hi"}],
    tools=[look], max_iterations=5, diagnostics=cachediag.first_turn(),
)
used, last, tally = review.run_turns(runner)
check("two requests were made", len(seen), 2)
check("first request opts in with null", seen[0].get("diagnostics"), {"previous_message_id": None})
check("second request names the first response", seen[1].get("diagnostics"), {"previous_message_id": "msg_1"})
# The SDK runner continues a server-held thread: the second request sends only the tool result
# and a link to the first response. Chaining diagnostics must leave both alone.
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

# ---- the batch prices are half of the normal ones, for every model in both tables
both = sorted(set(bulk.PRICES) & set(review.PRICES))
check("both price tables hold the current Opus and Sonnet", both, ["claude-opus-5-6", "claude-sonnet-5-6"])
check("a batch price is half of the normal one",
      [m for m in both if any(abs(b * 2 - n) > 1e-9 for b, n in zip(bulk.PRICES[m], review.PRICES[m]))], [])


# ---- every list of the batch schemas ends its items with a short required property, or a model later than 5.5 might stop after one
def item_ends(schema):
    if schema.get("type") == "array" and schema["items"].get("type") == "object":
        last = list(schema["items"]["properties"])[-1]
        yield last if last in schema["items"]["required"] else last + " (not required)"
    for part in list(schema.get("properties", {}).values()) + ([schema["items"]] if "items" in schema else []):
        yield from item_ends(part)


check("a finding ends with its kind", list(item_ends(bulk.FINDINGS_SCHEMA)), ["kind"])
check("each list about issues ends with a short property", list(item_ends(bulk.ISSUES_SCHEMA)),
      ["issues", "issue", "issue", "release", "issue"])

# ---- a batch answer that did not finish normally is listed as not read, even when its text is JSON
import io  # noqa: E402
import json  # noqa: E402
import pathlib  # noqa: E402
import tempfile  # noqa: E402
from contextlib import redirect_stdout  # noqa: E402
from types import SimpleNamespace as NS  # noqa: E402

FINDING = json.dumps({"findings": [{"line": 1, "quote": "q", "kind": "tone", "problem": "p", "suggestion": "s"}]})


def answer(cid, stop, text):
    use = NS(input_tokens=1, output_tokens=1, cache_read_input_tokens=1, cache_creation_input_tokens=0)
    return NS(custom_id=cid, result=NS(type="succeeded", message=NS(
        stop_reason=stop, usage=use, content=[NS(type="text", text=text)])))


answers = [answer("f0", "end_turn", FINDING), answer("f1", "schema_enforcement_failed", '["not the schema"]'),
           answer("f2", "max_tokens", '{"findings"'), answer("f3", "refusal", "")]
batches = NS(retrieve=lambda _id: NS(processing_status="ended"), results=lambda _id: answers)
kept = bulk.anthropic.Anthropic, bulk.STATE, bulk.REPORTS
with tempfile.TemporaryDirectory() as tmp:
    home = pathlib.Path(tmp)
    (home / "b1.json").write_text(json.dumps({"job": "wording", "model": "claude-sonnet-5-6", "repo": "r", "commit": "c" * 40,
                                              "items": {f"f{i}": f"file{i}.md" for i in range(4)}}), encoding="utf-8")
    try:
        bulk.anthropic.Anthropic = lambda **_kw: NS(messages=NS(batches=batches))
        bulk.STATE = bulk.REPORTS = home
        with redirect_stdout(io.StringIO()):
            code = bulk.collect(NS(batch_id="b1", wait=False, out=str(home / "out.md")))
        report = (home / "out.md").read_text(encoding="utf-8")
    finally:
        bulk.anthropic.Anthropic, bulk.STATE, bulk.REPORTS = kept
check("collect finishes", code, 0)
check("the finished answer is read", "file0.md:1" in report and "1 findings in 1 of 1 files" in report, True)
check("the others are listed under Not read", [n for n in ("file1.md: answer not finished (schema_enforcement_failed)",
      "file2.md: answer cut off (max_tokens)", "file3.md: declined (refusal)") if n not in report.split("## Not read")[-1]], [])

# tests\check.ps1 reads this line: a run with none did not get to its end
print(f"{ran - fails} passed, {fails} failed")
sys.exit(fails)
