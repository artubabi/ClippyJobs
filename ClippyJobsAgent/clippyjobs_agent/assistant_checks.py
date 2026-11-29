"""Deterministic checks around the assistant's model output (arc42 5.3, 8.4.8)."""

import json
import re
from collections.abc import Iterable
from dataclasses import dataclass, field
from importlib.resources import files
from typing import Any

from clippyjobs_agent.assistant_models import AssistantMessage, Source, SourceKind

MAX_SOURCES = 5
MAX_LABEL_LENGTH = 120
MAX_TARGET_LENGTH = 300
MAX_ANSWER_LENGTH = 6000
DOCUMENTATION_TOOLS = frozenset({"search_docs", "read_doc", "explain_error_code"})

_LANGUAGE_NAMES = {"en": "English", "pl": "Polish"}
_GUID = r"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}"
# The recruiter routes a page source may point to. The app checks the same list (arc42 5.5).
PAGE_ROUTES = tuple(
    re.compile(pattern)
    for pattern in (
        r"/recruiter",
        r"/recruiter/job-postings",
        rf"/recruiter/job-postings/{_GUID}",
        rf"/recruiter/pipeline(\?posting={_GUID}(&application={_GUID})?)?",
        rf"/recruiter/screening(\?posting={_GUID})?",
        rf"/recruiter/screening/runs/{_GUID}",
        r"/recruiter/fairness-audits",
        rf"/recruiter/fairness-audits/{_GUID}",
    )
)
_DOC_TARGET = re.compile(r"(?P<path>[A-Za-z0-9_./-]{1,200}\.md)(#(?P<anchor>[a-z0-9-]{1,100}))?")
_JWT = re.compile(r"eyJ[A-Za-z0-9_-]{8,}\.[A-Za-z0-9_-]{8,}")
_CONVERSATION_TAG = re.compile(r"<\s*/?\s*(conversation|user|assistant)\b", re.IGNORECASE)


def load_assistant_prompt(canary_token: str, language: str) -> str:
    template = (
        files("clippyjobs_agent").joinpath("prompts/assistant.md").read_text(encoding="utf-8")
    )
    return template.replace("{{canary_token}}", canary_token).replace(
        "{{language_name}}", _LANGUAGE_NAMES[language]
    )


def render_conversation(messages: Iterable[AssistantMessage]) -> str:
    """The conversation of the browser tab as one prompt. No message can close its own block."""
    lines = ["<conversation>"]
    for message in messages:
        content = _CONVERSATION_TAG.sub(
            lambda match: match.group(0).replace("<", "‹"), message.content
        )
        lines.append(f"<{message.role}>\n{content}\n</{message.role}>")
    lines.append("</conversation>")
    lines.append(
        "Answer the last user message. Reply with the JSON object described in your instructions."
    )
    return "\n".join(lines)


@dataclass
class DocReferences:
    """The documentation paths and anchors that documentation tools returned in one question."""

    anchors: dict[str, set[str]] = field(default_factory=dict)

    def add_tool_result(self, tool: str, content: Any) -> None:
        if tool not in DOCUMENTATION_TOOLS:
            return
        for text in _texts(content):
            try:
                result = json.loads(text)
            except ValueError:
                continue
            if isinstance(result, dict) and result.get("kind") == "clippyjobs.data":
                self._collect(result.get("data"))

    def _collect(self, node: Any) -> None:
        if isinstance(node, dict):
            path = node.get("path")
            if isinstance(path, str):
                anchors = self.anchors.setdefault(path, set())
                anchor = node.get("anchor")
                if isinstance(anchor, str) and anchor:
                    anchors.add(anchor)
            for value in node.values():
                self._collect(value)
        elif isinstance(node, list):
            for value in node:
                self._collect(value)

    def check(self, target: str) -> str | None:
        """The target if a tool returned it, the bare path if only the anchor is unknown."""
        match = _DOC_TARGET.fullmatch(target)
        if match is None or match["path"] not in self.anchors:
            return None
        anchor = match["anchor"]
        if anchor is None or anchor not in self.anchors[match["path"]]:
            return match["path"]
        return target


def _texts(content: Any) -> list[str]:
    if isinstance(content, str):
        return [content]
    if isinstance(content, list):
        return [
            block["text"]
            for block in content
            if isinstance(block, dict) and isinstance(block.get("text"), str)
        ]
    return []


@dataclass(frozen=True)
class ParsedReply:
    answer: str
    sources: list[Source]
    dropped_sources: int


def parse_reply(text: str, docs: DocReferences) -> ParsedReply:
    """Reads the model's JSON reply. Text that is not that JSON is taken as the answer."""
    body = _json_object(text)
    if body is None:
        return ParsedReply(_plain(text), [], 0)
    answer = body.get("answer")
    raw_sources = body.get("sources")
    sources, dropped = validate_sources(raw_sources if isinstance(raw_sources, list) else [], docs)
    return ParsedReply(_plain(answer if isinstance(answer, str) else ""), sources, dropped)


def _json_object(text: str) -> dict[str, Any] | None:
    start, end = text.find("{"), text.rfind("}")
    if start < 0 or end <= start:
        return None
    try:
        body = json.loads(text[start : end + 1])
    except ValueError:
        return None
    return body if isinstance(body, dict) and "answer" in body else None


def _plain(text: str) -> str:
    return text.strip()[:MAX_ANSWER_LENGTH]


def validate_sources(raw: list[Any], docs: DocReferences) -> tuple[list[Source], int]:
    """Keeps doc sources a documentation tool returned and page sources on the allow-list."""
    kept: list[Source] = []
    seen: set[tuple[str, str]] = set()
    for item in raw:
        source = _valid_source(item, docs)
        if source is None or (source.kind, source.target) in seen or len(kept) >= MAX_SOURCES:
            continue
        seen.add((source.kind, source.target))
        kept.append(source)
    return kept, len(raw) - len(kept)


def _valid_source(item: Any, docs: DocReferences) -> Source | None:
    if not isinstance(item, dict):
        return None
    kind, label, target = item.get("kind"), item.get("label"), item.get("target")
    if not isinstance(label, str) or not isinstance(target, str):
        return None
    label = " ".join(label.split())
    if not label or len(label) > MAX_LABEL_LENGTH or len(target) > MAX_TARGET_LENGTH:
        return None
    if kind == SourceKind.PAGE and any(route.fullmatch(target) for route in PAGE_ROUTES):
        return Source(kind=SourceKind.PAGE, label=label, target=target)
    if kind == SourceKind.DOC and (checked := docs.check(target)) is not None:
        return Source(kind=SourceKind.DOC, label=label, target=checked)
    return None


def leaks(texts: Iterable[str], secrets: Iterable[str]) -> bool:
    """True when any text holds a secret of the question or anything shaped like a JWT."""
    values = [secret for secret in secrets if secret]
    return any(
        _JWT.search(text) is not None or any(secret in text for secret in values) for text in texts
    )
