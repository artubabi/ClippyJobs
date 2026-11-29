import json
import secrets
from collections.abc import Iterator
from uuid import UUID

import httpx
import pytest
import respx

from clippyjobs_agent.api_client import ClippyJobsApiClient
from clippyjobs_agent.models import RunContext, RunRequest, ScreeningMode
from clippyjobs_agent.settings import Settings
from clippyjobs_agent.token_client import TokenClient

API_URL = "http://api.test"
IDP_URL = "http://idp.test"
RUN_ID = UUID("11111111-1111-1111-1111-111111111111")
APPLICATION_ID = UUID("22222222-2222-2222-2222-222222222222")
CANARY = "canary-9f3a7c21"
SERVICE_KEY = "service-key-for-tests-0123456789abcdef"
MCP_KEY = "mcp-service-key-for-tests-0123456789ab"


@pytest.fixture
def settings() -> Settings:
    return Settings.model_validate(
        {
            "anthropic_api_key": "sk-test",
            "clippyjobs_api_url": API_URL,
            "idp_url": IDP_URL,
            "agent_client_id": "agent",
            "agent_client_secret": "secret",
            "agent_service_api_key": SERVICE_KEY,
            "mcp_service_api_key": MCP_KEY,
            "clippyjobs_mcp_url": "http://mcp.test/mcp",
        }
    )


@pytest.fixture
def mock_api() -> Iterator[respx.MockRouter]:
    with respx.mock(assert_all_called=False) as router:
        router.post(f"{IDP_URL}/connect/token").mock(
            return_value=httpx.Response(200, json={"access_token": "tok", "expires_in": 3600})
        )
        yield router


@pytest.fixture
def api(settings: Settings, mock_api: respx.MockRouter) -> ClippyJobsApiClient:
    http = httpx.AsyncClient()
    tokens = TokenClient(http, IDP_URL, "agent", "secret")
    return ClippyJobsApiClient(http, API_URL, tokens)


def make_run(mode: ScreeningMode = ScreeningMode.SHORTLIST) -> RunContext:
    return RunContext(run_id=RUN_ID, correlation_id="corr-1", mode=mode, canary_token=CANARY)


def make_request(mode: ScreeningMode = ScreeningMode.SHORTLIST, **limits: float) -> RunRequest:
    body = {"runId": str(RUN_ID), "mode": mode.value, "canaryToken": CANARY, **limits}
    return RunRequest.model_validate(json.loads(json.dumps(body)))


def sentinel_token() -> str:
    """A stand-in for the recruiter's token, made at run time (no token literal in the repo)."""
    return f"sentinel.{secrets.token_urlsafe(24)}"
