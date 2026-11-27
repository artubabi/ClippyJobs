import pytest
from pydantic import ValidationError

from clippyjobs_agent.settings import Settings


def test_missing_required_values_fail_fast(monkeypatch: pytest.MonkeyPatch) -> None:
    for name in (
        "ANTHROPIC_API_KEY",
        "IDP_URL",
        "AGENT_CLIENT_ID",
        "AGENT_CLIENT_SECRET",
        "AGENT_SERVICE_API_KEY",
    ):
        monkeypatch.delenv(name, raising=False)

    with pytest.raises(ValidationError) as error:
        Settings()

    missing = {item["loc"][0] for item in error.value.errors()}
    assert missing == {
        "anthropic_api_key",
        "idp_url",
        "agent_client_id",
        "agent_client_secret",
        "agent_service_api_key",
    }


def test_defaults_follow_arc42(settings: Settings) -> None:
    assert settings.agent_model == "claude-sonnet-5-5"
    assert settings.agent_max_turns == 40
    assert settings.agent_max_budget_usd == 1.0
