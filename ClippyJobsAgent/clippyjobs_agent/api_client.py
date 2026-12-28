import ssl
from typing import Any
from uuid import UUID

import httpx

from clippyjobs_agent.models import (
    ApplicationList,
    AssessmentSubmission,
    CandidateCv,
    CompletionReport,
    JobPosting,
    ShortlistSubmission,
)
from clippyjobs_agent.token_client import TokenClient

_TIMEOUT = httpx.Timeout(30.0)


class ApiError(Exception):
    def __init__(self, status: int, code: str, errors: dict[str, list[str]] | None = None) -> None:
        super().__init__(f"{status} {code}")
        self.status = status
        self.code = code
        self.errors = errors or {}


def create_http_client(ca_file: str | None = None) -> httpx.AsyncClient:
    """The client for the API and the IdP. With a CA file it trusts only that authority."""
    verify = ssl.create_default_context(cafile=ca_file) if ca_file else True
    return httpx.AsyncClient(timeout=_TIMEOUT, follow_redirects=False, verify=verify)


class ClippyJobsApiClient:
    def __init__(self, http: httpx.AsyncClient, base_url: str, tokens: TokenClient) -> None:
        self._http = http
        self._base_url = base_url.rstrip("/")
        self._tokens = tokens

    async def get_job(self, run_id: UUID, correlation_id: str) -> JobPosting:
        body = await self._send("GET", run_id, "job", correlation_id)
        return JobPosting.model_validate(body)

    async def list_applications(self, run_id: UUID, correlation_id: str) -> ApplicationList:
        body = await self._send("GET", run_id, "applications", correlation_id)
        return ApplicationList.model_validate(body)

    async def get_cv(self, run_id: UUID, application_id: UUID, correlation_id: str) -> CandidateCv:
        body = await self._send("GET", run_id, f"applications/{application_id}/cv", correlation_id)
        return CandidateCv.model_validate(body)

    async def submit_assessment(
        self, run_id: UUID, assessment: AssessmentSubmission, correlation_id: str
    ) -> None:
        await self._send(
            "POST",
            run_id,
            "assessments",
            correlation_id,
            assessment.model_dump(by_alias=True, mode="json"),
        )

    async def submit_shortlist(
        self, run_id: UUID, proposal: ShortlistSubmission, correlation_id: str
    ) -> None:
        await self._send(
            "POST",
            run_id,
            "shortlist-proposal",
            correlation_id,
            proposal.model_dump(by_alias=True, mode="json"),
        )

    async def report_completion(
        self, run_id: UUID, report: CompletionReport, correlation_id: str
    ) -> None:
        await self._send(
            "POST",
            run_id,
            "completion",
            correlation_id,
            report.model_dump(by_alias=True, mode="json", exclude_none=True),
        )

    async def _send(
        self,
        method: str,
        run_id: UUID,
        path: str,
        correlation_id: str,
        json: dict[str, Any] | None = None,
    ) -> Any:
        url = f"{self._base_url}/agent/runs/{run_id}/{path}"
        response = await self._request(method, url, correlation_id, json)
        if response.status_code == 401:
            self._tokens.invalidate()
            response = await self._request(method, url, correlation_id, json)
        if response.is_success:
            return response.json() if response.content else None
        raise _to_api_error(response)

    async def _request(
        self, method: str, url: str, correlation_id: str, json: dict[str, Any] | None
    ) -> httpx.Response:
        token = await self._tokens.get_token()
        return await self._http.request(
            method,
            url,
            json=json,
            headers={"Authorization": f"Bearer {token}", "X-Correlation-Id": correlation_id},
        )


def _to_api_error(response: httpx.Response) -> ApiError:
    try:
        body = response.json()
    except ValueError:
        body = {}
    if not isinstance(body, dict):
        body = {}
    errors = body.get("errors")
    return ApiError(
        response.status_code,
        str(body.get("code", "unknown")),
        errors if isinstance(errors, dict) else None,
    )
