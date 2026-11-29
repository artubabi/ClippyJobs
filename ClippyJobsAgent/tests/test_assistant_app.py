import json
from collections.abc import AsyncIterator

import httpx
from claude_agent_sdk import ClaudeAgentOptions, Message, ResultMessage, SystemMessage

from clippyjobs_agent.app import create_app
from clippyjobs_agent.settings import Settings

from .conftest import SERVICE_KEY, sentinel_token

QUESTION = {"messages": [{"role": "user", "content": "What does Assessed mean?"}], "language": "en"}
ANSWER = {
    "answer": "An agent assessed the application.",
    "sources": [{"kind": "page", "label": "Pipeline", "target": "/recruiter/pipeline"}],
}


def client_for(settings: Settings, calls: list[ClaudeAgentOptions]) -> httpx.AsyncClient:
    async def sdk(prompt: str, options: ClaudeAgentOptions) -> AsyncIterator[Message]:
        calls.append(options)
        yield SystemMessage(
            "init", {"mcp_servers": [{"name": "clippyjobs_mcp", "status": "connected"}]}
        )
        yield ResultMessage(
            subtype="success",
            duration_ms=1,
            duration_api_ms=1,
            is_error=False,
            num_turns=1,
            session_id="s",
            total_cost_usd=0.01,
            result=json.dumps(ANSWER),
        )

    app = create_app(settings, sdk)
    return httpx.AsyncClient(transport=httpx.ASGITransport(app=app), base_url="http://agent")


def headers(token: str | None = None) -> dict[str, str]:
    return {
        "X-Service-Key": SERVICE_KEY,
        "X-Recruiter-Token": token or sentinel_token(),
        "X-Correlation-Id": "corr-chat",
    }


async def test_a_question_is_answered_with_sources_turns_and_cost(settings: Settings) -> None:
    calls: list[ClaudeAgentOptions] = []
    token = sentinel_token()
    async with client_for(settings, calls) as client:
        response = await client.post("/assistant", json=QUESTION, headers=headers(token))

    assert response.status_code == 200
    assert response.json() == {**ANSWER, "limit": None, "turns": 1, "costUsd": 0.01}
    assert calls[0].env["CLIPPYJOBS_RECRUITER_TOKEN"] == token
    assert "corr-chat" in json.dumps(calls[0].mcp_servers)
    assert token not in response.text


async def test_without_the_service_key_it_is_unauthorized(settings: Settings) -> None:
    calls: list[ClaudeAgentOptions] = []
    async with client_for(settings, calls) as client:
        missing = await client.post(
            "/assistant", json=QUESTION, headers={"X-Recruiter-Token": "x" * 20}
        )
        wrong = await client.post(
            "/assistant", json=QUESTION, headers={**headers(), "X-Service-Key": "no"}
        )

    assert (missing.status_code, wrong.status_code) == (401, 401)
    assert calls == []


async def test_a_missing_or_malformed_recruiter_token_is_an_invalid_request(
    settings: Settings,
) -> None:
    calls: list[ClaudeAgentOptions] = []
    async with client_for(settings, calls) as client:
        missing = await client.post(
            "/assistant", json=QUESTION, headers={"X-Service-Key": SERVICE_KEY}
        )
        spaced = await client.post(
            "/assistant", json=QUESTION, headers=headers("abc def ghi jkl mno p")
        )
        injected = await client.post(
            "/assistant", json=QUESTION, headers=headers("tok${HOME}tokentoken")
        )

    for response in (missing, spaced, injected):
        assert (response.status_code, response.json()) == (
            422,
            {"code": "assistant.invalid_request"},
        )
    assert calls == []


async def test_an_invalid_body_is_refused_without_echoing_the_question(settings: Settings) -> None:
    question_marker = "QUESTION-MARKER-5d1e"
    bodies = [
        {"messages": [], "language": "en"},
        {"messages": [{"role": "system", "content": question_marker}], "language": "en"},
        {"messages": [{"role": "user", "content": question_marker}], "language": "de"},
        {"messages": [{"role": "assistant", "content": question_marker}], "language": "en"},
        {"messages": [{"role": "user", "content": question_marker * 200}], "language": "en"},
        {"messages": [{"role": "user", "content": "q"}] * 21, "language": "en"},
    ]
    calls: list[ClaudeAgentOptions] = []
    async with client_for(settings, calls) as client:
        responses = [
            await client.post("/assistant", json=body, headers=headers()) for body in bodies
        ]
        not_json = await client.post("/assistant", content=b"{", headers=headers())

    for response in [*responses, not_json]:
        assert (response.status_code, response.json()) == (
            422,
            {"code": "assistant.invalid_request"},
        )
        assert question_marker not in response.text
    assert calls == []


async def test_without_the_mcp_key_the_assistant_is_not_configured(settings: Settings) -> None:
    unconfigured = Settings.model_validate({**settings.model_dump(), "mcp_service_api_key": None})
    calls: list[ClaudeAgentOptions] = []
    async with client_for(unconfigured, calls) as client:
        health = await client.get("/health")
        response = await client.post("/assistant", json=QUESTION, headers=headers())

    assert health.json() == {"status": "ok", "model": "configured", "assistant": "unconfigured"}
    assert (response.status_code, response.json()) == (503, {"code": "assistant.not_configured"})
    assert calls == []


async def test_without_the_model_key_the_agent_is_not_configured(settings: Settings) -> None:
    unconfigured = Settings.model_validate({**settings.model_dump(), "anthropic_api_key": None})
    async with client_for(unconfigured, []) as client:
        response = await client.post("/assistant", json=QUESTION, headers=headers())

    assert (response.status_code, response.json()) == (503, {"code": "agent.not_configured"})


async def test_health_reports_the_assistant_as_configured(settings: Settings) -> None:
    async with client_for(settings, []) as client:
        health = await client.get("/health")

    assert health.json() == {"status": "ok", "model": "configured", "assistant": "configured"}
