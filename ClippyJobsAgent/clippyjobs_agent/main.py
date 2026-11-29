import os

from fastapi import FastAPI

from clippyjobs_agent.app import create_app
from clippyjobs_agent.settings import Settings

# The Claude Code CLI subprocess inherits os.environ. These secrets are read once and removed,
# so the CLI never holds them. The model key is passed to the CLI explicitly (options.py).
_SECRET_VARIABLES = (
    "ANTHROPIC_API_KEY",
    "AGENT_CLIENT_ID",
    "AGENT_CLIENT_SECRET",
    "AGENT_SERVICE_API_KEY",
    "MCP_SERVICE_API_KEY",
)


def create() -> FastAPI:
    settings = Settings()
    for name in _SECRET_VARIABLES:
        os.environ.pop(name, None)
    return create_app(settings)
