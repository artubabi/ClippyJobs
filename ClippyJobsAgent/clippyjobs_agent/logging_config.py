import json
import logging
import sys
from datetime import UTC, datetime

_FIELDS = (
    "event",
    "correlationId",
    "runId",
    "turns",
    "costUsd",
    "maxCostUsd",
    "status",
    "error",
    "outcome",
    "durationMs",
    "droppedSources",
)


class JsonFormatter(logging.Formatter):
    def format(self, record: logging.LogRecord) -> str:
        entry: dict[str, object] = {
            "timestamp": datetime.fromtimestamp(record.created, UTC).isoformat(),
            "level": record.levelname,
            "logger": record.name,
            "message": record.getMessage(),
        }
        for field in _FIELDS:
            if hasattr(record, field):
                entry[field] = getattr(record, field)
        return json.dumps(entry)


def configure_logging() -> None:
    handler = logging.StreamHandler(sys.stdout)
    handler.setFormatter(JsonFormatter())
    root = logging.getLogger()
    root.handlers = [handler]
    root.setLevel(logging.INFO)
    # uvicorn installs its own handlers. Route them through the JSON handler instead and drop
    # the access log (it carries paths of every request).
    for name in ("uvicorn", "uvicorn.error"):
        logger = logging.getLogger(name)
        logger.handlers = []
        logger.propagate = True
    access = logging.getLogger("uvicorn.access")
    access.handlers = []
    access.propagate = False
    # The SDK logs str(error) at ERROR, which can carry CLI output.
    logging.getLogger("claude_agent_sdk").setLevel(logging.CRITICAL)
