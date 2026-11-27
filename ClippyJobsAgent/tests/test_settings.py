import pytest
from pydantic import ValidationError

from clippyjobs_agent.settings import Settings


def test_missing_required_values_fail_fast(monkeypatch: pytest.MonkeyPatch) -> None:
    for name in (
        "IDP_URL",
        "AGENT_CLIENT_ID",
        "AGENT_CLIENT_SECRET",
    ):
        monkeypatch.delenv(name, raising=False)

    with pytest.raises(ValidationError) as error:
        Settings()

    missing = {item["loc"][0] for item in error.value.errors()}
    assert missing == {"idp_url", "agent_client_id", "agent_client_secret"}


def test_defaults_follow_arc42(settings: Settings) -> None:
    assert settings.agent_model == "claude-sonnet-5-5"
    assert settings.agent_max_turns == 40
    assert settings.agent_max_budget_usd == 1.0


def test_unset_or_empty_keys_mean_unconfigured_not_an_error(
    monkeypatch: pytest.MonkeyPatch,
) -> None:
    monkeypatch.setenv("IDP_URL", "http://idp")
    monkeypatch.setenv("AGENT_CLIENT_ID", "agent")
    monkeypatch.setenv("AGENT_CLIENT_SECRET", "secret")
    monkeypatch.setenv("ANTHROPIC_API_KEY", "")
    monkeypatch.setenv("AGENT_SERVICE_API_KEY", "")

    settings = Settings()

    assert settings.anthropic_api_key is None
    assert settings.agent_service_api_key is None
    assert not settings.is_configured


def test_a_short_service_key_fails_fast(monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.setenv("IDP_URL", "http://idp")
    monkeypatch.setenv("AGENT_CLIENT_ID", "agent")
    monkeypatch.setenv("AGENT_CLIENT_SECRET", "secret")
    monkeypatch.setenv("AGENT_SERVICE_API_KEY", "short")

    with pytest.raises(ValidationError) as error:
        Settings()

    assert error.value.errors()[0]["loc"] == ("agent_service_api_key",)


def test_a_blank_client_secret_fails(settings: Settings) -> None:
    with pytest.raises(ValidationError):
        Settings.model_validate(
            {**settings.model_dump(), "agent_client_secret": "", "idp_url": "http://idp"}
        )
