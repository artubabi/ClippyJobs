from enum import StrEnum
from typing import Literal
from uuid import UUID

from pydantic import BaseModel, ConfigDict, Field
from pydantic.alias_generators import to_camel


class CamelModel(BaseModel):
    model_config = ConfigDict(alias_generator=to_camel, populate_by_name=True, extra="ignore")


class ScreeningMode(StrEnum):
    SHORTLIST = "Shortlist"
    SINGLE_ASSESSMENT = "SingleAssessment"


class CompletionStatus(StrEnum):
    COMPLETED = "Completed"
    LIMIT_EXCEEDED = "LimitExceeded"
    FAILED = "Failed"


class RunRequest(CamelModel):
    run_id: UUID
    mode: ScreeningMode
    canary_token: str = Field(min_length=8)
    max_turns: int | None = Field(default=None, gt=0)
    max_budget_usd: float | None = Field(default=None, gt=0)


class RunContext(BaseModel):
    run_id: UUID
    correlation_id: str
    mode: ScreeningMode
    canary_token: str


class Requirement(CamelModel):
    id: str
    description: str
    kind: str
    weight: int | float | None = None


class JobPosting(CamelModel):
    title: str
    description: str
    requirements: list[Requirement]


class ApplicationRef(CamelModel):
    application_id: str


class ApplicationList(CamelModel):
    applications: list[ApplicationRef]


class CandidateCv(CamelModel):
    application_id: str
    cv_text: str
    flags: list[str]


class EvidenceSubmission(CamelModel):
    requirement_id: str
    level: Literal["Met", "Partial", "NotMet"]
    cv_quote: str | None = None


class AssessmentSubmission(CamelModel):
    application_id: UUID
    score: int
    recommendation: Literal["Shortlist", "Hold", "NotRecommended"]
    rationale: str
    evidence: list[EvidenceSubmission]


class ShortlistItemSubmission(CamelModel):
    application_id: UUID
    rank: int
    justification: str


class ShortlistSubmission(CamelModel):
    items: list[ShortlistItemSubmission]
    summary: str


class CompletionReport(CamelModel):
    status: CompletionStatus
    turns: int
    cost_usd: float
    error: str | None = None
