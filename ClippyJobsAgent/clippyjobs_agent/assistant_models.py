from enum import StrEnum
from typing import Literal

from pydantic import Field, model_validator

from clippyjobs_agent.models import CamelModel

# The API validates the same limits first (arc42 5.2.12); these are the second line.
MAX_MESSAGES = 20
MAX_MESSAGE_LENGTH = 2000


class AssistantMessage(CamelModel):
    role: Literal["user", "assistant"]
    content: str = Field(min_length=1, max_length=MAX_MESSAGE_LENGTH)


class AssistantRequest(CamelModel):
    messages: list[AssistantMessage] = Field(min_length=1, max_length=MAX_MESSAGES)
    language: Literal["en", "pl"]

    @model_validator(mode="after")
    def _ends_with_a_question(self) -> "AssistantRequest":
        if self.messages[-1].role != "user":
            raise ValueError("the last message must be the recruiter's question")
        return self


class SourceKind(StrEnum):
    DOC = "doc"
    PAGE = "page"


class Source(CamelModel):
    kind: SourceKind
    label: str
    target: str


class LimitReached(StrEnum):
    TURNS = "turns"
    BUDGET = "budget"
    TIMEOUT = "timeout"


class AssistantReply(CamelModel):
    answer: str
    sources: list[Source]
    limit: LimitReached | None = None
    turns: int
    cost_usd: float


class AssistantErrorCode(StrEnum):
    NOT_CONFIGURED = "assistant.not_configured"
    INVALID_REQUEST = "assistant.invalid_request"
    TOOLS_UNAVAILABLE = "assistant.tools_unavailable"
    ANSWER_WITHHELD = "assistant.answer_withheld"
    TIMEOUT = "assistant.timeout"
    FAILED = "assistant.failed"


class AssistantFailure(Exception):
    """A question that ends without an answer. Carries a code, never model output."""

    STATUS = {
        AssistantErrorCode.NOT_CONFIGURED: 503,
        AssistantErrorCode.INVALID_REQUEST: 422,
        AssistantErrorCode.TOOLS_UNAVAILABLE: 502,
        AssistantErrorCode.ANSWER_WITHHELD: 502,
        AssistantErrorCode.TIMEOUT: 504,
        AssistantErrorCode.FAILED: 502,
    }

    def __init__(self, code: AssistantErrorCode, turns: int = 0, cost_usd: float = 0.0) -> None:
        super().__init__(code.value)
        self.code = code
        self.turns = turns
        self.cost_usd = cost_usd

    @property
    def status(self) -> int:
        return self.STATUS[self.code]
