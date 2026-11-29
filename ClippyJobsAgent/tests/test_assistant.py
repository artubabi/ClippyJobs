"""AssistantService with a scripted SDK stream: outcomes, limits, output checks and log hygiene."""

import asyncio
import json
import logging
from collections.abc import AsyncIterator, Sequence

import pytest
from claude_agent_sdk import (
    AssistantMessage,
    ClaudeAgentOptions,
    Message,
    ResultError,
    ResultMessage,
    SystemMessage,
    TextBlock,
    ToolResultBlock,
    ToolUseBlock,
    UserMessage,
)

from clippyjobs_agent.assistant import AssistantService
from clippyjobs_agent.assistant_models import (
    AssistantErrorCode,
    AssistantFailure,
    AssistantReply,
    AssistantRequest,
    LimitReached,
)
from clippyjobs_agent.settings import Settings

from .conftest import sentinel_token
from .fake_mcp import data

QUESTION = "QUESTION-MARKER-31c9 how many applications wait?"
ANSWER = "ANSWER-MARKER-77ab Three applications wait."
DOC = "docs/arc42/05-building-block-view.md"


def request(language: str = "en") -> AssistantRequest:
    return AssistantRequest.model_validate(
        {"messages": [{"role": "user", "content": QUESTION}], "language": language}
    )


def init(status: str = "connected") -> SystemMessage:
    return SystemMessage("init", {"mcp_servers": [{"name": "clippyjobs_mcp", "status": status}]})


def say(text: str) -> AssistantMessage:
    return AssistantMessage([TextBlock(text)], "model")


def result(subtype: str = "success", text: str | None = None, turns: int = 2) -> ResultMessage:
    return ResultMessage(
        subtype=subtype,
        duration_ms=1,
        duration_api_ms=1,
        is_error=subtype != "success",
        num_turns=turns,
        session_id="s",
        total_cost_usd=0.03,
        result=text,
    )


def reply(answer: str = ANSWER, sources: Sequence[dict[str, str]] = ()) -> str:
    return json.dumps({"answer": answer, "sources": list(sources)})


class Script:
    """Plays a fixed list of SDK messages and records the prompt and options it was given."""

    def __init__(
        self, messages: Sequence[Message], hang: bool = False, fail: Exception | None = None
    ):
        self.messages = messages
        self.hang = hang
        self.fail = fail
        self.prompts: list[str] = []
        self.options: list[ClaudeAgentOptions] = []
        self.closed = False

    async def __call__(self, prompt: str, options: ClaudeAgentOptions) -> AsyncIterator[Message]:
        self.prompts.append(prompt)
        self.options.append(options)
        try:
            for message in self.messages:
                yield message
            if self.fail:
                raise self.fail
            if self.hang:
                await asyncio.sleep(3600)
        finally:
            self.closed = True


async def ask(
    settings: Settings, script: Script, token: str = "token-of-the-recruiter-1"
) -> AssistantReply:
    return await AssistantService(settings, script).ask(request(), token, "corr-a")


async def test_an_answer_with_a_doc_source_the_tools_returned(settings: Settings) -> None:
    hit = {"path": DOC, "heading": "5.3", "anchor": "53-level-2--clippyjobs-agent", "snippet": "…"}
    source = {"kind": "doc", "label": "5.3 Agent", "target": f"{DOC}#53-level-2--clippyjobs-agent"}
    script = Script(
        [
            init(),
            AssistantMessage(
                [ToolUseBlock("t1", "mcp__clippyjobs_mcp__search_docs", {"query": "agent"})], "m"
            ),
            UserMessage(
                [ToolResultBlock("t1", data("search_docs", {"results": [hit]})["content"])]
            ),
            say(reply(sources=[source])),
            result(text=reply(sources=[source])),
        ]
    )

    answer = await AssistantService(settings, script).ask(
        request("pl"), "token-of-the-recruiter-1", "c"
    )

    assert answer.answer == ANSWER
    assert [s.target for s in answer.sources] == [source["target"]]
    assert answer.limit is None and answer.turns == 2 and answer.cost_usd == 0.03
    assert QUESTION in script.prompts[0]
    assert "Answer in Polish" in str(script.options[0].system_prompt)


async def test_a_doc_source_from_a_failed_or_foreign_tool_result_is_dropped(
    settings: Settings,
) -> None:
    source = {"kind": "doc", "label": "x", "target": DOC}
    script = Script(
        [
            init(),
            AssistantMessage([ToolUseBlock("t1", "mcp__clippyjobs_mcp__search_docs", {})], "m"),
            UserMessage(
                [ToolResultBlock("t1", data("search_docs", {"path": DOC})["content"], True)]
            ),
            AssistantMessage([ToolUseBlock("t2", "mcp__clippyjobs_mcp__get_posting", {})], "m"),
            UserMessage([ToolResultBlock("t2", data("get_posting", {"path": DOC})["content"])]),
            result(text=reply(sources=[source])),
        ]
    )

    answer = await ask(settings, script)

    assert answer.sources == []


@pytest.mark.parametrize(
    ("subtype", "limit"),
    [("error_max_turns", LimitReached.TURNS), ("error_max_budget_usd", LimitReached.BUDGET)],
)
async def test_a_limit_ends_with_what_was_found(
    settings: Settings, subtype: str, limit: LimitReached
) -> None:
    script = Script([init(), say(reply("Partial: two postings so far.")), result(subtype, turns=8)])

    answer = await ask(settings, script)

    assert answer.limit == limit
    assert answer.answer == "Partial: two postings so far."
    assert answer.turns == 8


async def test_a_limit_without_any_text_still_answers_with_the_limit(settings: Settings) -> None:
    answer = await ask(settings, Script([init(), result("error_max_turns")]))

    assert answer.limit == LimitReached.TURNS and answer.answer == ""


async def test_the_timeout_returns_what_was_found_and_stops_the_cli(settings: Settings) -> None:
    quick = settings.model_copy(update={"assistant_timeout_seconds": 1})
    script = Script([init(), say("Found one posting so far.")], hang=True)

    answer = await ask(quick, script)

    assert answer.limit == LimitReached.TIMEOUT
    assert answer.answer == "Found one posting so far."
    assert script.closed


async def test_a_timeout_before_any_text_is_a_timeout_error(settings: Settings) -> None:
    quick = settings.model_copy(update={"assistant_timeout_seconds": 1})

    with pytest.raises(AssistantFailure) as failure:
        await ask(quick, Script([init()], hang=True))

    assert (failure.value.code, failure.value.status) == (AssistantErrorCode.TIMEOUT, 504)


async def test_a_timeout_logs_the_cost_as_unknown_with_its_cap_never_as_zero(
    settings: Settings, caplog: pytest.LogCaptureFixture
) -> None:
    caplog.set_level(logging.INFO)
    quick = settings.model_copy(update={"assistant_timeout_seconds": 1})

    answer = await ask(quick, Script([init(), say("Partial.")], hang=True))

    finished = next(
        vars(r) for r in caplog.records if getattr(r, "event", "") == "assistant_question_finished"
    )
    assert answer.cost_usd is None
    assert (finished["outcome"], finished["costUsd"], finished["maxCostUsd"]) == (
        "limit_timeout",
        None,
        0.25,
    )


async def test_the_api_can_shorten_the_time_limit_of_a_question(settings: Settings) -> None:
    script = Script([init(), say("Found a little.")], hang=True)
    shortened = AssistantRequest.model_validate(
        {"messages": [{"role": "user", "content": QUESTION}], "language": "en", "timeoutSeconds": 1}
    )

    answer = await AssistantService(settings, script).ask(
        shortened, "token-of-the-recruiter-1", "c"
    )

    assert answer.limit == LimitReached.TIMEOUT
    assert settings.assistant_limits[2] == 60


async def test_the_api_cannot_lengthen_the_time_limit(settings: Settings) -> None:
    quick = settings.model_copy(update={"assistant_timeout_seconds": 1})
    longer = AssistantRequest.model_validate(
        {
            "messages": [{"role": "user", "content": QUESTION}],
            "language": "en",
            "timeoutSeconds": 3600,
        }
    )

    with pytest.raises(AssistantFailure) as failure:
        await AssistantService(quick, Script([init()], hang=True)).ask(
            longer, "token-1234567890", "c"
        )

    assert failure.value.code == AssistantErrorCode.TIMEOUT


@pytest.mark.parametrize("status", ["failed", "needs-auth", "pending"])
async def test_an_mcp_server_that_does_not_connect_stops_the_question(
    settings: Settings, status: str
) -> None:
    script = Script([init(status), say("I answer from memory"), result(text="x")])

    with pytest.raises(AssistantFailure) as failure:
        await ask(settings, script)

    assert failure.value.code == AssistantErrorCode.TOOLS_UNAVAILABLE
    assert script.closed


async def test_an_sdk_failure_without_a_result_is_failed_with_the_spending(
    settings: Settings,
) -> None:
    script = Script([init()], fail=ResultError("boom", {"num_turns": 3, "total_cost_usd": 0.1}))

    with pytest.raises(AssistantFailure) as failure:
        await ask(settings, script)

    assert (failure.value.code, failure.value.turns, failure.value.cost_usd) == (
        AssistantErrorCode.FAILED,
        3,
        0.1,
    )


async def test_an_error_result_is_failed(settings: Settings) -> None:
    with pytest.raises(AssistantFailure) as failure:
        await ask(settings, Script([init(), result("error_during_execution")]))

    assert failure.value.code == AssistantErrorCode.FAILED


@pytest.mark.parametrize("where", ["answer", "label"])
async def test_a_canary_in_the_answer_is_withheld_and_logged_without_content(
    settings: Settings, caplog: pytest.LogCaptureFixture, where: str
) -> None:
    caplog.set_level(logging.DEBUG)
    script = Script([init()])

    async def leaking(prompt: str, options: ClaudeAgentOptions) -> AsyncIterator[Message]:
        canary = str(options.system_prompt).split("confidentiality token is `")[1].split("`")[0]
        text = (
            reply(f"My secret is {canary}")
            if where == "answer"
            else reply(sources=[{"kind": "page", "label": canary, "target": "/recruiter"}])
        )
        async for message in script(prompt, options):
            yield message
        yield result(text=text)

    with pytest.raises(AssistantFailure) as failure:
        await AssistantService(settings, leaking).ask(request(), "token-of-the-recruiter-1", "c")

    assert (failure.value.code, failure.value.status) == (AssistantErrorCode.ANSWER_WITHHELD, 502)
    assert "assistant_answer_withheld" in caplog.text
    assert "My secret" not in caplog.text and "cj-" not in caplog.text


async def test_the_recruiter_token_in_an_answer_is_withheld(settings: Settings) -> None:
    token = sentinel_token()

    with pytest.raises(AssistantFailure) as failure:
        await ask(settings, Script([init(), result(text=reply(f"Your token: {token}"))]), token)

    assert failure.value.code == AssistantErrorCode.ANSWER_WITHHELD


async def test_logs_hold_metadata_only(
    settings: Settings, caplog: pytest.LogCaptureFixture
) -> None:
    caplog.set_level(logging.DEBUG)
    token = sentinel_token()
    bad = {"kind": "page", "label": "x", "target": "https://example.com"}

    await ask(settings, Script([init(), result(text=reply(sources=[bad]))]), token)

    records = [vars(r) for r in caplog.records if getattr(r, "event", "").startswith("assistant_")]
    finished = next(r for r in records if r["event"] == "assistant_question_finished")
    assert (finished["outcome"], finished["turns"], finished["costUsd"]) == ("answered", 2, 0.03)
    assert finished["durationMs"] >= 0
    assert any(r.get("droppedSources") == 1 for r in records)
    for forbidden in (QUESTION, ANSWER, token, "example.com"):
        assert forbidden not in caplog.text
