from collections.abc import AsyncIterator

import httpx
import respx
from claude_agent_sdk import ClaudeAgentOptions, Message, ResultMessage

from clippyjobs_agent.app import create_app
from clippyjobs_agent.settings import Settings

from .conftest import API_URL, CANARY, RUN_ID, SERVICE_KEY

BODY = {"runId": str(RUN_ID), "mode": "Shortlist", "canaryToken": CANARY}
HEADERS = {"X-Service-Key": SERVICE_KEY, "X-Correlation-Id": "corr-9"}


def client_for(settings: Settings, calls: list[ClaudeAgentOptions]) -> httpx.AsyncClient:
    async def sdk(prompt: str, options: ClaudeAgentOptions) -> AsyncIterator[Message]:
        calls.append(options)
        yield ResultMessage(
            subtype="success",
            duration_ms=1,
            duration_api_ms=1,
            is_error=False,
            num_turns=3,
            session_id="s",
            total_cost_usd=0.1,
        )

    app = create_app(settings, sdk)
    return httpx.AsyncClient(transport=httpx.ASGITransport(app=app), base_url="http://agent")


async def test_health_is_anonymous(settings: Settings) -> None:
    async with client_for(settings, []) as client:
        response = await client.get("/health")

    assert response.status_code == 200


async def test_run_without_the_service_key_is_unauthorized(settings: Settings) -> None:
    calls: list[ClaudeAgentOptions] = []
    async with client_for(settings, calls) as client:
        missing = await client.post("/runs", json=BODY)
        wrong = await client.post("/runs", json=BODY, headers={"X-Service-Key": "nope"})

    assert (missing.status_code, wrong.status_code) == (401, 401)
    assert calls == []


async def test_run_is_accepted_executed_and_reported(
    settings: Settings, mock_api: respx.MockRouter
) -> None:
    completion = mock_api.post(f"{API_URL}/agent/runs/{RUN_ID}/completion").mock(
        return_value=httpx.Response(204)
    )
    calls: list[ClaudeAgentOptions] = []
    async with client_for(settings, calls) as client:
        response = await client.post("/runs", json=BODY, headers=HEADERS)

    assert response.status_code == 202
    assert len(calls) == 1
    assert completion.call_count == 1
    assert completion.calls.last.request.headers["X-Correlation-Id"] == "corr-9"


async def test_duplicate_run_id_is_a_conflict(
    settings: Settings, mock_api: respx.MockRouter
) -> None:
    mock_api.post(f"{API_URL}/agent/runs/{RUN_ID}/completion").mock(
        return_value=httpx.Response(204)
    )
    calls: list[ClaudeAgentOptions] = []
    async with client_for(settings, calls) as client:
        first = await client.post("/runs", json=BODY, headers=HEADERS)
        second = await client.post("/runs", json=BODY, headers=HEADERS)

    assert (first.status_code, second.status_code) == (202, 409)
    assert len(calls) == 1


async def test_invalid_body_is_rejected(settings: Settings) -> None:
    async with client_for(settings, []) as client:
        response = await client.post("/runs", json={**BODY, "mode": "Nope"}, headers=HEADERS)

    assert response.status_code == 422


def degraded(settings: Settings, **overrides: object) -> Settings:
    return Settings.model_validate({**settings.model_dump(), **overrides})


async def test_openapi_and_docs_pages_are_not_served(settings: Settings) -> None:
    async with client_for(settings, []) as client:
        paths = ["/docs", "/redoc", "/openapi.json"]
        statuses = [(await client.get(path)).status_code for path in paths]

    assert statuses == [404, 404, 404]


async def test_missing_model_key_degrades_health_and_refuses_runs_with_503(
    settings: Settings,
) -> None:
    calls: list[ClaudeAgentOptions] = []
    unconfigured = degraded(settings, anthropic_api_key=None)
    async with client_for(unconfigured, calls) as client:
        health = await client.get("/health")
        run = await client.post("/runs", json=BODY, headers=HEADERS)

    assert health.json() == {"status": "ok", "model": "unconfigured", "assistant": "unconfigured"}
    assert (run.status_code, run.json()) == (503, {"code": "agent.not_configured"})
    assert calls == []


async def test_missing_service_key_never_opens_the_endpoint(settings: Settings) -> None:
    calls: list[ClaudeAgentOptions] = []
    unconfigured = degraded(settings, agent_service_api_key=None)
    async with client_for(unconfigured, calls) as client:
        without_header = await client.post("/runs", json=BODY)
        empty_header = await client.post("/runs", json=BODY, headers={"X-Service-Key": ""})

    assert (without_header.status_code, empty_header.status_code) == (503, 503)
    assert calls == []


async def test_an_empty_service_key_header_is_unauthorized(settings: Settings) -> None:
    async with client_for(settings, []) as client:
        response = await client.post("/runs", json=BODY, headers={"X-Service-Key": ""})

    assert response.status_code == 401
