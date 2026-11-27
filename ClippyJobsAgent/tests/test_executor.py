import asyncio
import json
from collections.abc import AsyncIterator
from typing import Any, cast

import httpx
import pytest
import respx
from claude_agent_sdk import ClaudeAgentOptions, Message, ResultError, ResultMessage
from mcp import Client

from clippyjobs_agent.api_client import ClippyJobsApiClient
from clippyjobs_agent.executor import RunExecutor, map_result
from clippyjobs_agent.models import CompletionStatus, ScreeningMode
from clippyjobs_agent.settings import Settings

from .conftest import API_URL, APPLICATION_ID, RUN_ID, make_request

BASE = f"{API_URL}/agent/runs/{RUN_ID}"


def result(subtype: str = "success", is_error: bool = False, turns: int = 7) -> ResultMessage:
    return ResultMessage(
        subtype=subtype,
        duration_ms=1,
        duration_api_ms=1,
        is_error=is_error,
        num_turns=turns,
        session_id="s",
        total_cost_usd=0.42,
    )


@pytest.mark.parametrize(
    ("subtype", "is_error", "status", "error"),
    [
        ("success", False, CompletionStatus.COMPLETED, None),
        ("error_max_turns", True, CompletionStatus.LIMIT_EXCEEDED, None),
        ("error_max_budget_usd", True, CompletionStatus.LIMIT_EXCEEDED, None),
        ("error_during_execution", True, CompletionStatus.FAILED, "error_during_execution"),
        ("success", True, CompletionStatus.FAILED, "model_error"),
    ],
)
def test_result_messages_map_to_completion_status(
    subtype: str, is_error: bool, status: CompletionStatus, error: str | None
) -> None:
    report = map_result(result(subtype, is_error))

    assert report.status == status
    assert report.error == error
    assert (report.turns, report.cost_usd) == (7, 0.42)


def test_missing_result_is_a_failure() -> None:
    assert map_result(None).status == CompletionStatus.FAILED


def completion_body(route: respx.Route) -> dict[str, object]:
    return json.loads(route.calls.last.request.content)  # type: ignore[no-any-return]


def configured_server(options: ClaudeAgentOptions) -> Any:
    assert isinstance(options.mcp_servers, dict)
    return cast(Any, options.mcp_servers["clippyjobs"])["instance"]


async def call_tool(options: ClaudeAgentOptions, name: str, arguments: dict[str, object]) -> bool:
    """Calls a tool on the MCP server that RunExecutor configured. Returns is_error."""
    async with Client(configured_server(options)) as client:
        result = await client.call_tool(name, arguments)
    return bool(result.is_error)


async def listed_tools(options: ClaudeAgentOptions) -> set[str]:
    async with Client(configured_server(options)) as client:
        return {t.name for t in (await client.list_tools()).tools}


def stub_screening_api(mock_api: respx.MockRouter) -> dict[str, respx.Route]:
    mock_api.get(f"{BASE}/job").mock(
        return_value=httpx.Response(
            200,
            json={
                "title": "Dev",
                "description": "d",
                "requirements": [
                    {"id": "r1", "description": "C#", "kind": "Mandatory", "weight": 1}
                ],
            },
        )
    )
    mock_api.get(f"{BASE}/applications").mock(
        return_value=httpx.Response(
            200, json={"applications": [{"applicationId": str(APPLICATION_ID)}]}
        )
    )
    mock_api.get(f"{BASE}/applications/{APPLICATION_ID}/cv").mock(
        return_value=httpx.Response(
            200,
            json={"applicationId": str(APPLICATION_ID), "cvText": "Ten years of C#", "flags": []},
        )
    )
    return {
        "assessment": mock_api.post(f"{BASE}/assessments").mock(
            return_value=httpx.Response(201, json={})
        ),
        "proposal": mock_api.post(f"{BASE}/shortlist-proposal").mock(
            return_value=httpx.Response(201, json={"proposalId": "p"})
        ),
        "completion": mock_api.post(f"{BASE}/completion").mock(return_value=httpx.Response(204)),
    }


ASSESSMENT = {
    "applicationId": str(APPLICATION_ID),
    "score": 90,
    "recommendation": "Shortlist",
    "rationale": "ok",
    "evidence": [{"requirementId": "r1", "level": "Met", "cvQuote": "Ten years of C#"}],
}


async def test_full_shortlist_run_uses_the_server_the_executor_configured(
    settings: Settings, api: ClippyJobsApiClient, mock_api: respx.MockRouter
) -> None:
    routes = stub_screening_api(mock_api)
    seen_options: list[ClaudeAgentOptions] = []

    async def fake_sdk(prompt: str, options: ClaudeAgentOptions) -> AsyncIterator[Message]:
        seen_options.append(options)
        assert await listed_tools(options) == {
            n.removeprefix("mcp__clippyjobs__") for n in options.allowed_tools
        }
        import traceback

        try:
            await listed_tools(options)
        except BaseException:
            traceback.print_exc()
            raise
        errors = [
            await call_tool(options, "get_job_requirements", {}),
            await call_tool(options, "list_candidates", {}),
            await call_tool(options, "get_candidate_cv", {"applicationId": str(APPLICATION_ID)}),
            await call_tool(options, "submit_assessment", ASSESSMENT),
            await call_tool(
                options,
                "propose_shortlist",
                {
                    "items": [
                        {"applicationId": str(APPLICATION_ID), "rank": 1, "justification": "j"}
                    ],
                    "summary": "s",
                },
            ),
        ]
        assert errors == [False] * 5
        yield result()

    await RunExecutor(settings, api, fake_sdk).execute(make_request(), "corr-1")

    assert routes["assessment"].call_count == 1
    assert routes["proposal"].call_count == 1
    assert completion_body(routes["completion"]) == {
        "status": "Completed",
        "turns": 7,
        "costUsd": 0.42,
    }
    assert seen_options[0].max_turns == 40


async def test_single_assessment_run_has_no_shortlist_tool_on_the_server(
    settings: Settings, api: ClippyJobsApiClient, mock_api: respx.MockRouter
) -> None:
    routes = stub_screening_api(mock_api)
    mode = ScreeningMode.SINGLE_ASSESSMENT

    async def fake_sdk(prompt: str, options: ClaudeAgentOptions) -> AsyncIterator[Message]:
        tools = await listed_tools(options)
        assert "propose_shortlist" not in tools
        assert len(tools) == 4
        assert await call_tool(options, "submit_assessment", ASSESSMENT) is False
        assert await call_tool(options, "propose_shortlist", {"items": [], "summary": "s"})
        yield result()

    await RunExecutor(settings, api, fake_sdk).execute(make_request(mode), "corr-1")

    assert routes["assessment"].call_count == 1
    assert routes["proposal"].call_count == 0
    assert completion_body(routes["completion"])["status"] == "Completed"


async def test_exception_in_the_loop_reports_failed(
    settings: Settings, api: ClippyJobsApiClient, mock_api: respx.MockRouter
) -> None:
    completion = mock_api.post(f"{BASE}/completion").mock(return_value=httpx.Response(204))

    async def failing_sdk(prompt: str, options: ClaudeAgentOptions) -> AsyncIterator[Message]:
        raise RuntimeError("secret model output")
        yield  # pragma: no cover

    await RunExecutor(settings, api, failing_sdk).execute(make_request(), "corr-1")

    body = completion_body(completion)
    assert body["status"] == "Failed"
    assert body["error"] == "RuntimeError"
    assert body["turns"] == 0


async def test_limit_result_reports_limit_exceeded(
    settings: Settings, api: ClippyJobsApiClient, mock_api: respx.MockRouter
) -> None:
    completion = mock_api.post(f"{BASE}/completion").mock(return_value=httpx.Response(204))

    async def sdk(prompt: str, options: ClaudeAgentOptions) -> AsyncIterator[Message]:
        yield result("error_max_turns", True, turns=40)

    await RunExecutor(settings, api, sdk).execute(make_request(), "corr-1")

    assert completion_body(completion) == {"status": "LimitExceeded", "turns": 40, "costUsd": 0.42}


async def test_rejected_completed_report_is_replaced_by_failed(
    settings: Settings, api: ClippyJobsApiClient, mock_api: respx.MockRouter
) -> None:
    completion = mock_api.post(f"{BASE}/completion").mock(
        side_effect=[
            httpx.Response(422, json={"code": "screening.completion_invalid"}),
            httpx.Response(204),
        ]
    )

    async def sdk(prompt: str, options: ClaudeAgentOptions) -> AsyncIterator[Message]:
        yield result()

    await RunExecutor(settings, api, sdk).execute(make_request(), "corr-1")

    assert completion.call_count == 2
    body = completion_body(completion)
    assert body["status"] == "Failed"
    assert body["error"] == "completion_rejected"


async def test_unreachable_api_during_completion_does_not_raise(
    settings: Settings, api: ClippyJobsApiClient, mock_api: respx.MockRouter
) -> None:
    mock_api.post(f"{BASE}/completion").mock(side_effect=httpx.ConnectError("down"))

    async def sdk(prompt: str, options: ClaudeAgentOptions) -> AsyncIterator[Message]:
        yield result()

    await RunExecutor(settings, api, sdk).execute(make_request(ScreeningMode.SHORTLIST), "c")


async def test_sdk_exception_after_an_error_result_keeps_the_real_outcome(
    settings: Settings, api: ClippyJobsApiClient, mock_api: respx.MockRouter
) -> None:
    completion = mock_api.post(f"{BASE}/completion").mock(return_value=httpx.Response(204))

    async def sdk(prompt: str, options: ClaudeAgentOptions) -> AsyncIterator[Message]:
        yield result("error_max_budget_usd", True, turns=12)
        raise RuntimeError("SDK raises after an error result")

    await RunExecutor(settings, api, sdk).execute(make_request(), "corr-1")

    assert completion_body(completion) == {"status": "LimitExceeded", "turns": 12, "costUsd": 0.42}


async def test_sdk_result_error_without_a_result_message_keeps_turns_and_cost(
    settings: Settings, api: ClippyJobsApiClient, mock_api: respx.MockRouter
) -> None:
    completion = mock_api.post(f"{BASE}/completion").mock(return_value=httpx.Response(204))

    async def sdk(prompt: str, options: ClaudeAgentOptions) -> AsyncIterator[Message]:
        raise ResultError("failed", data={"num_turns": 5, "total_cost_usd": 0.31})
        yield  # pragma: no cover

    await RunExecutor(settings, api, sdk).execute(make_request(), "corr-1")

    assert completion_body(completion) == {
        "status": "Failed",
        "turns": 5,
        "costUsd": 0.31,
        "error": "ResultError",
    }


async def test_wall_clock_timeout_reports_failed_timeout(
    settings: Settings, api: ClippyJobsApiClient, mock_api: respx.MockRouter
) -> None:
    completion = mock_api.post(f"{BASE}/completion").mock(return_value=httpx.Response(204))
    short = settings.model_copy(update={"agent_run_timeout_seconds": 0.05})

    async def hanging_sdk(prompt: str, options: ClaudeAgentOptions) -> AsyncIterator[Message]:
        await asyncio.sleep(30)
        yield result()

    await RunExecutor(short, api, hanging_sdk).execute(make_request(), "corr-1")

    body = completion_body(completion)
    assert (body["status"], body["error"]) == ("Failed", "timeout")


async def test_cancellation_still_reports_failed_cancelled_and_propagates(
    settings: Settings, api: ClippyJobsApiClient, mock_api: respx.MockRouter
) -> None:
    completion = mock_api.post(f"{BASE}/completion").mock(return_value=httpx.Response(204))
    started = asyncio.Event()

    async def hanging_sdk(prompt: str, options: ClaudeAgentOptions) -> AsyncIterator[Message]:
        started.set()
        await asyncio.sleep(30)
        yield result()

    task = asyncio.create_task(RunExecutor(settings, api, hanging_sdk).execute(make_request(), "c"))
    await started.wait()
    task.cancel()

    with pytest.raises(asyncio.CancelledError):
        await task

    body = completion_body(completion)
    assert (body["status"], body["error"]) == ("Failed", "cancelled")
