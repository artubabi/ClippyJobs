import os

import pytest

from clippyjobs_agent.main import create


def test_secrets_are_removed_from_the_environment_the_cli_inherits(
    monkeypatch: pytest.MonkeyPatch,
) -> None:
    values = {
        "ANTHROPIC_API_KEY": "sk-test",
        "AGENT_CLIENT_ID": "agent",
        "AGENT_CLIENT_SECRET": "secret",
        "AGENT_SERVICE_API_KEY": "k" * 32,
        "MCP_SERVICE_API_KEY": "m" * 32,
        "IDP_URL": "http://idp",
    }
    for name, value in values.items():
        monkeypatch.setenv(name, value)

    app = create()

    assert app.title == "clippyjobs-agent"
    for name in (
        "ANTHROPIC_API_KEY",
        "AGENT_CLIENT_ID",
        "AGENT_CLIENT_SECRET",
        "AGENT_SERVICE_API_KEY",
        "MCP_SERVICE_API_KEY",
    ):
        assert name not in os.environ
