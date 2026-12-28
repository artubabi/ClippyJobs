import hmac
import re
import uuid
from contextlib import asynccontextmanager
from typing import Annotated

from fastapi import BackgroundTasks, Depends, FastAPI, Header, HTTPException, Request, Response
from fastapi.responses import JSONResponse
from pydantic import ValidationError

from clippyjobs_agent.api_client import ClippyJobsApiClient, create_http_client
from clippyjobs_agent.assistant import AssistantService
from clippyjobs_agent.assistant_models import (
    AssistantErrorCode,
    AssistantFailure,
    AssistantRequest,
)
from clippyjobs_agent.executor import RunExecutor, SdkQuery, sdk_query
from clippyjobs_agent.logging_config import configure_logging
from clippyjobs_agent.models import RunRequest
from clippyjobs_agent.settings import Settings
from clippyjobs_agent.token_client import TokenClient

_CORRELATION_ID = re.compile(r"^[A-Za-z0-9_.-]{1,64}$")
# Only the characters of a JWT: the token goes into the CLI's environment and an HTTP header.
_RECRUITER_TOKEN = re.compile(r"^[A-Za-z0-9._~+/=-]{16,8192}$")


class AgentNotConfiguredError(Exception):
    """The model key or the service key is missing: the service runs degraded."""


def create_app(settings: Settings, run_query: SdkQuery = sdk_query) -> FastAPI:
    http = create_http_client(settings.clippyjobs_ca_file)
    tokens = TokenClient(
        http,
        settings.idp_url,
        settings.agent_client_id,
        settings.agent_client_secret.get_secret_value(),
    )
    api = ClippyJobsApiClient(http, settings.clippyjobs_api_url, tokens)
    executor = RunExecutor(settings, api, run_query)
    assistant = AssistantService(settings, run_query)
    # In memory only: the API is the source of truth for run state, so a restart may forget this.
    seen_runs: set[uuid.UUID] = set()
    service_key = (
        settings.agent_service_api_key.get_secret_value().encode()
        if settings.agent_service_api_key
        else None
    )

    @asynccontextmanager
    async def lifespan(_: FastAPI):  # type: ignore[no-untyped-def]
        configure_logging()
        yield
        await http.aclose()

    # /health is the only anonymous endpoint, so no OpenAPI or docs pages.
    app = FastAPI(
        title="clippyjobs-agent",
        lifespan=lifespan,
        docs_url=None,
        redoc_url=None,
        openapi_url=None,
    )

    @app.exception_handler(AgentNotConfiguredError)
    async def not_configured(_: Request, __: AgentNotConfiguredError) -> JSONResponse:
        return JSONResponse(status_code=503, content={"code": "agent.not_configured"})

    @app.exception_handler(AssistantFailure)
    async def assistant_failed(_: Request, failure: AssistantFailure) -> JSONResponse:
        return JSONResponse(status_code=failure.status, content={"code": failure.code.value})

    def require_service_key(x_service_key: Annotated[str | None, Header()] = None) -> None:
        # Without a configured key nobody can authenticate, so runs are refused, never open.
        if service_key is None or not settings.is_configured:
            raise AgentNotConfiguredError
        provided = (x_service_key or "").encode()
        if not provided or not hmac.compare_digest(provided, service_key):
            raise HTTPException(status_code=401, detail="unauthorized")

    @app.get("/health")
    async def health() -> dict[str, str]:
        return {
            "status": "ok",
            "model": "configured" if settings.is_configured else "unconfigured",
            "assistant": "configured" if settings.assistant_is_configured else "unconfigured",
        }

    @app.post("/runs", status_code=202, dependencies=[Depends(require_service_key)])
    async def start_run(
        request: RunRequest,
        background: BackgroundTasks,
        x_correlation_id: Annotated[str | None, Header()] = None,
    ) -> Response:
        if request.run_id in seen_runs:
            raise HTTPException(status_code=409, detail="run_already_started")
        seen_runs.add(request.run_id)
        background.add_task(executor.execute, request, _correlation_id(x_correlation_id))
        return Response(status_code=202)

    @app.post("/assistant", dependencies=[Depends(require_service_key)])
    async def ask_assistant(
        request: Request,
        x_recruiter_token: Annotated[str | None, Header()] = None,
        x_correlation_id: Annotated[str | None, Header()] = None,
    ) -> JSONResponse:
        if not settings.assistant_is_configured:
            raise AssistantFailure(AssistantErrorCode.NOT_CONFIGURED)
        if not x_recruiter_token or not _RECRUITER_TOKEN.match(x_recruiter_token):
            raise AssistantFailure(AssistantErrorCode.INVALID_REQUEST)
        try:
            question = AssistantRequest.model_validate(await request.json())
        except (ValidationError, ValueError):
            # The error would echo the question, so only the code is returned.
            raise AssistantFailure(AssistantErrorCode.INVALID_REQUEST) from None
        reply = await assistant.ask(question, x_recruiter_token, _correlation_id(x_correlation_id))
        return JSONResponse(reply.model_dump(mode="json", by_alias=True))

    return app


def _correlation_id(value: str | None) -> str:
    return value if value and _CORRELATION_ID.match(value) else uuid.uuid4().hex
