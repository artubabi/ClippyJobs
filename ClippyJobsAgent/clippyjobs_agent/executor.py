import asyncio
import contextlib
import logging
from collections.abc import AsyncIterator, Callable

from claude_agent_sdk import ClaudeAgentOptions, Message, ResultError, ResultMessage, query

from clippyjobs_agent.api_client import ApiError, ClippyJobsApiClient
from clippyjobs_agent.models import (
    CompletionReport,
    CompletionStatus,
    RunContext,
    RunRequest,
)
from clippyjobs_agent.options import build_options
from clippyjobs_agent.settings import Settings

SdkQuery = Callable[[str, ClaudeAgentOptions], AsyncIterator[Message]]

_LIMIT_SUBTYPES = {"error_max_turns", "error_max_budget_usd"}
_CANCEL_REPORT_TIMEOUT_SECONDS = 5
_logger = logging.getLogger(__name__)


def sdk_query(prompt: str, options: ClaudeAgentOptions) -> AsyncIterator[Message]:
    return query(prompt=prompt, options=options)


def map_result(result: ResultMessage | None) -> CompletionReport:
    if result is None:
        return CompletionReport(
            status=CompletionStatus.FAILED, turns=0, cost_usd=0, error="no_result"
        )
    turns = result.num_turns
    cost = result.total_cost_usd or 0.0
    if result.subtype in _LIMIT_SUBTYPES:
        return CompletionReport(status=CompletionStatus.LIMIT_EXCEEDED, turns=turns, cost_usd=cost)
    if result.subtype == "success" and not result.is_error:
        return CompletionReport(status=CompletionStatus.COMPLETED, turns=turns, cost_usd=cost)
    error = "model_error" if result.subtype == "success" else result.subtype
    return CompletionReport(status=CompletionStatus.FAILED, turns=turns, cost_usd=cost, error=error)


def _number[T: (int, float)](value: object, kind: type[T]) -> T:
    if isinstance(value, bool) or not isinstance(value, int | float) or value < 0:
        return kind(0)
    return kind(value)


class RunExecutor:
    def __init__(
        self, settings: Settings, api: ClippyJobsApiClient, run_query: SdkQuery = sdk_query
    ) -> None:
        self._settings = settings
        self._api = api
        self._run_query = run_query

    async def execute(self, request: RunRequest, correlation_id: str) -> None:
        run = RunContext(
            run_id=request.run_id,
            correlation_id=correlation_id,
            mode=request.mode,
            canary_token=request.canary_token,
        )
        log = {"correlationId": correlation_id, "runId": str(run.run_id)}
        _logger.info("run_started", extra={"event": "run_started", **log})
        try:
            report = await self._run_loop(request, run)
        except asyncio.CancelledError:
            # Shutdown or restart: the API should not have to wait for its own run timeout.
            await self._report_cancelled(run)
            raise
        _logger.info(
            "run_finished",
            extra={
                "event": "run_finished",
                "status": report.status.value,
                "turns": report.turns,
                "costUsd": report.cost_usd,
                "error": report.error,
                **log,
            },
        )
        await self._report(run, report)

    async def _run_loop(self, request: RunRequest, run: RunContext) -> CompletionReport:
        result: ResultMessage | None = None
        try:
            async with asyncio.timeout(self._settings.agent_run_timeout_seconds) as deadline:
                try:
                    options = build_options(self._settings, self._api, run, request)
                    prompt = f"Start the screening run. Mode: {run.mode.value}."
                    async for message in self._run_query(prompt, options):
                        if isinstance(message, ResultMessage):
                            result = message
                except Exception as error:
                    if deadline.expired():
                        raise
                    return self._report_for_exception(error, result)
        except TimeoutError:
            turns, cost = (result.num_turns, result.total_cost_usd or 0.0) if result else (0, 0.0)
            return CompletionReport(
                status=CompletionStatus.FAILED, turns=turns, cost_usd=cost, error="timeout"
            )
        return map_result(result)

    @staticmethod
    def _report_for_exception(error: Exception, result: ResultMessage | None) -> CompletionReport:
        if result is not None:
            # The SDK raises after an error result. The result carries the real outcome.
            return map_result(result)
        turns, cost = 0, 0.0
        if isinstance(error, ResultError):
            # Tokens may have been spent before the SDK failed: count them against the budget.
            turns = _number(error.data.get("num_turns"), int)
            cost = _number(error.data.get("total_cost_usd"), float)
        return CompletionReport(
            status=CompletionStatus.FAILED, turns=turns, cost_usd=cost, error=type(error).__name__
        )

    async def _report_cancelled(self, run: RunContext) -> None:
        report = CompletionReport(
            status=CompletionStatus.FAILED, turns=0, cost_usd=0, error="cancelled"
        )
        with contextlib.suppress(TimeoutError, asyncio.CancelledError):
            await asyncio.wait_for(
                asyncio.shield(self._report(run, report)), _CANCEL_REPORT_TIMEOUT_SECONDS
            )

    async def _report(self, run: RunContext, report: CompletionReport) -> None:
        try:
            await self._send_completion(run, report)
        except Exception as error:
            _logger.error(
                "completion_report_failed",
                extra={
                    "event": "completion_report_failed",
                    "error": type(error).__name__,
                    "correlationId": run.correlation_id,
                    "runId": str(run.run_id),
                },
            )

    async def _send_completion(self, run: RunContext, report: CompletionReport) -> None:
        try:
            await self._api.report_completion(run.run_id, report, run.correlation_id)
        except ApiError as error:
            if error.status != 422 or report.status == CompletionStatus.FAILED:
                raise
            failed = CompletionReport(
                status=CompletionStatus.FAILED,
                turns=report.turns,
                cost_usd=report.cost_usd,
                error="completion_rejected",
            )
            await self._api.report_completion(run.run_id, failed, run.correlation_id)
