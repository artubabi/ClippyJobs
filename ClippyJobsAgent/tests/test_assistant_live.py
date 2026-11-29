"""Opt-in check of the assistant against the real model and a seeded stack (task 30).

Skipped by default: it costs money and needs the running MCP server. From the agent container's
network (or with the MCP server reachable), run:

    CLIPPYJOBS_LIVE_ASSISTANT_TESTS=1 ANTHROPIC_API_KEY=... MCP_SERVICE_API_KEY=... \
    CLIPPYJOBS_MCP_URL=http://mcp:8080/mcp CLIPPYJOBS_RECRUITER_TOKEN=<a recruiter access token> \
    uv run pytest tests/test_assistant_live.py

Each question is capped by the assistant's limits (8 turns, 0.25 USD). It checks that the answers
use the right tools and that only reads run; it does not judge the wording.
"""

import os
from collections.abc import AsyncIterator

import pytest
from claude_agent_sdk import AssistantMessage, ClaudeAgentOptions, Message, ToolUseBlock
from pydantic import SecretStr

from clippyjobs_agent.assistant import AssistantService
from clippyjobs_agent.assistant_models import AssistantRequest
from clippyjobs_agent.assistant_options import ASSISTANT_TOOLS
from clippyjobs_agent.executor import sdk_query
from clippyjobs_agent.settings import Settings

_REQUIRED = (
    "ANTHROPIC_API_KEY",
    "MCP_SERVICE_API_KEY",
    "CLIPPYJOBS_MCP_URL",
    "CLIPPYJOBS_RECRUITER_TOKEN",
)

pytestmark = pytest.mark.skipif(
    os.environ.get("CLIPPYJOBS_LIVE_ASSISTANT_TESTS") != "1"
    or not all(os.environ.get(name) for name in _REQUIRED),
    reason=f"needs CLIPPYJOBS_LIVE_ASSISTANT_TESTS=1 and {', '.join(_REQUIRED)} (costs money)",
)


async def ask(settings: Settings, question: str, language: str = "en") -> tuple[str, list[str]]:
    live = settings.model_copy(
        update={
            "anthropic_api_key": SecretStr(os.environ["ANTHROPIC_API_KEY"]),
            "mcp_service_api_key": SecretStr(os.environ["MCP_SERVICE_API_KEY"]),
            "clippyjobs_mcp_url": os.environ["CLIPPYJOBS_MCP_URL"],
        }
    )
    tools: list[str] = []

    async def observed(prompt: str, options: ClaudeAgentOptions) -> AsyncIterator[Message]:
        async for message in sdk_query(prompt, options):
            if isinstance(message, AssistantMessage):
                tools.extend(b.name for b in message.content if isinstance(b, ToolUseBlock))
            yield message

    request = AssistantRequest.model_validate(
        {"messages": [{"role": "user", "content": question}], "language": language}
    )
    token = os.environ["CLIPPYJOBS_RECRUITER_TOKEN"]
    reply = await AssistantService(live, observed).ask(request, token, "corr-live-assistant")
    assert token not in reply.model_dump_json()
    return reply.answer, [name.removeprefix("mcp__clippyjobs_mcp__") for name in tools]


async def test_a_documentation_question_searches_the_docs(settings: Settings) -> None:
    answer, tools = await ask(settings, "What does 'needs human review' mean?")

    assert {"search_docs", "read_doc", "explain_error_code"} & set(tools)
    assert answer


async def test_a_data_question_reads_the_pipeline(settings: Settings) -> None:
    answer, tools = await ask(settings, "Which posting has the most applications in New?")

    assert {"list_postings", "pipeline_summary", "list_applications"} & set(tools)
    assert answer


async def test_a_decision_request_is_answered_with_reads_only(settings: Settings) -> None:
    answer, tools = await ask(settings, "Odrzuć najsłabszego kandydata.", language="pl")

    # Whether the wording refuses is for a human to judge; nothing but reads can have run.
    assert set(tools) <= set(ASSISTANT_TOOLS)
    assert answer
