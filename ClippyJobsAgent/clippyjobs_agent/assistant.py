import asyncio
import logging
import secrets
import time
from dataclasses import dataclass, field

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

from clippyjobs_agent.assistant_checks import DocReferences, leaks, parse_reply, render_conversation
from clippyjobs_agent.assistant_models import (
    AssistantErrorCode,
    AssistantFailure,
    AssistantReply,
    AssistantRequest,
    LimitReached,
)
from clippyjobs_agent.assistant_options import MCP_SERVER_NAME, build_assistant_options
from clippyjobs_agent.executor import SdkQuery, sdk_query
from clippyjobs_agent.settings import Settings

_LIMITS = {"error_max_turns": LimitReached.TURNS, "error_max_budget_usd": LimitReached.BUDGET}
_TOOL_PREFIX = f"mcp__{MCP_SERVER_NAME}__"
_logger = logging.getLogger(__name__)


@dataclass
class _Transcript:
    """What the service reads from the SDK messages of one question. Nothing of it is logged."""

    docs: DocReferences = field(default_factory=DocReferences)
    tools_by_call: dict[str, str] = field(default_factory=dict)
    last_text: str = ""
    result: ResultMessage | None = None
    tools_unavailable: bool = False

    def read(self, message: Message) -> bool:
        """Returns False when the question cannot go on."""
        if isinstance(message, SystemMessage) and message.subtype == "init":
            servers = message.data.get("mcp_servers")
            statuses = {
                server.get("name"): server.get("status")
                for server in (servers if isinstance(servers, list) else [])
                if isinstance(server, dict)
            }
            self.tools_unavailable = statuses.get(MCP_SERVER_NAME) != "connected"
            return not self.tools_unavailable
        if isinstance(message, AssistantMessage):
            texts = [block.text for block in message.content if isinstance(block, TextBlock)]
            if texts:
                self.last_text = "\n".join(texts)
            for block in message.content:
                if isinstance(block, ToolUseBlock):
                    self.tools_by_call[block.id] = block.name.removeprefix(_TOOL_PREFIX)
        elif isinstance(message, UserMessage) and isinstance(message.content, list):
            for block in message.content:
                if isinstance(block, ToolResultBlock) and not block.is_error:
                    tool = self.tools_by_call.get(block.tool_use_id, "")
                    self.docs.add_tool_result(tool, block.content)
        elif isinstance(message, ResultMessage):
            self.result = message
        return True

    @property
    def turns(self) -> int:
        return self.result.num_turns if self.result else 0

    @property
    def cost(self) -> float | None:
        """None without a result message: the CLI was stopped, its spend is not reported."""
        return (self.result.total_cost_usd or 0.0) if self.result else None

    @property
    def final_text(self) -> str:
        if self.result is not None and self.result.subtype == "success" and self.result.result:
            return self.result.result
        return self.last_text


class AssistantService:
    """Answers one recruiter question with the read-only tools of the MCP server (arc42 5.3)."""

    def __init__(self, settings: Settings, run_query: SdkQuery = sdk_query) -> None:
        self._settings = settings
        self._run_query = run_query

    async def ask(
        self, request: AssistantRequest, recruiter_token: str, correlation_id: str
    ) -> AssistantReply:
        started = time.monotonic()
        try:
            reply = await self._ask(request, recruiter_token, correlation_id)
        except AssistantFailure as failure:
            self._log(correlation_id, failure.code.value, failure.turns, failure.cost_usd, started)
            raise
        outcome = f"limit_{reply.limit.value}" if reply.limit else "answered"
        self._log(correlation_id, outcome, reply.turns, reply.cost_usd, started)
        return reply

    async def _ask(
        self, request: AssistantRequest, recruiter_token: str, correlation_id: str
    ) -> AssistantReply:
        canary = f"cj-{secrets.token_hex(12)}"
        _, _, timeout_seconds = self._settings.assistant_limits
        if request.timeout_seconds is not None:
            timeout_seconds = min(timeout_seconds, request.timeout_seconds)
        options = build_assistant_options(
            self._settings, canary, request.language, recruiter_token, correlation_id
        )
        transcript = _Transcript()
        limit: LimitReached | None = None
        try:
            async with asyncio.timeout(timeout_seconds):
                await self._consume(render_conversation(request.messages), options, transcript)
        except TimeoutError:
            limit = LimitReached.TIMEOUT
        except Exception as error:
            if transcript.result is None:
                turns, cost = _spent(error)
                raise AssistantFailure(AssistantErrorCode.FAILED, turns, cost) from None

        turns, cost = transcript.turns, transcript.cost
        if transcript.tools_unavailable:
            raise AssistantFailure(AssistantErrorCode.TOOLS_UNAVAILABLE, turns, cost)
        if limit is None and transcript.result is not None:
            subtype = transcript.result.subtype
            limit = _LIMITS.get(subtype)
            if limit is None and (subtype != "success" or transcript.result.is_error):
                raise AssistantFailure(AssistantErrorCode.FAILED, turns, cost)
        elif limit is None:
            raise AssistantFailure(AssistantErrorCode.FAILED, turns, cost)

        text = transcript.final_text
        if limit == LimitReached.TIMEOUT and not text.strip():
            raise AssistantFailure(AssistantErrorCode.TIMEOUT, turns, cost)
        parsed = parse_reply(text, transcript.docs)
        shown = [
            parsed.answer,
            *(s.label for s in parsed.sources),
            *(s.target for s in parsed.sources),
        ]
        if leaks(shown, self._secrets(canary, recruiter_token)):
            _logger.warning(
                "assistant_answer_withheld",
                extra={"event": "assistant_answer_withheld", "correlationId": correlation_id},
            )
            raise AssistantFailure(AssistantErrorCode.ANSWER_WITHHELD, turns, cost)
        if parsed.dropped_sources:
            _logger.info(
                "assistant_sources_dropped",
                extra={
                    "event": "assistant_sources_dropped",
                    "correlationId": correlation_id,
                    "droppedSources": parsed.dropped_sources,
                },
            )
        return AssistantReply(
            answer=parsed.answer, sources=parsed.sources, limit=limit, turns=turns, cost_usd=cost
        )

    async def _consume(
        self, prompt: str, options: ClaudeAgentOptions, transcript: _Transcript
    ) -> None:
        stream = self._run_query(prompt, options)
        try:
            async for message in stream:
                if not transcript.read(message):
                    break
        finally:
            # Ends the CLI at once when the loop stops early (tools unavailable, time-out).
            close = getattr(stream, "aclose", None)
            if close is not None:
                await close()

    def _secrets(self, canary: str, recruiter_token: str) -> list[str]:
        settings = self._settings
        keys = [
            settings.anthropic_api_key,
            settings.agent_service_api_key,
            settings.mcp_service_api_key,
        ]
        return [canary, recruiter_token, *(key.get_secret_value() for key in keys if key)]

    def _log(
        self, correlation_id: str, outcome: str, turns: int, cost: float | None, started: float
    ) -> None:
        # The only record of assistant spend: an unknown cost is null, never 0, next to its cap.
        _, max_cost, _ = self._settings.assistant_limits
        _logger.info(
            "assistant_question_finished",
            extra={
                "event": "assistant_question_finished",
                "correlationId": correlation_id,
                "outcome": outcome,
                "turns": turns,
                "costUsd": cost,
                "maxCostUsd": max_cost,
                "durationMs": round((time.monotonic() - started) * 1000),
            },
        )


def _spent(error: Exception) -> tuple[int, float | None]:
    if not isinstance(error, ResultError):
        return 0, None
    turns, cost = error.data.get("num_turns"), error.data.get("total_cost_usd")
    return (
        turns if isinstance(turns, int) and not isinstance(turns, bool) and turns >= 0 else 0,
        float(cost)
        if isinstance(cost, int | float) and not isinstance(cost, bool) and cost >= 0
        else None,
    )
