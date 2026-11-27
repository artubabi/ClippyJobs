from pydantic import Field, SecretStr, field_validator
from pydantic_settings import BaseSettings, SettingsConfigDict

MIN_SERVICE_KEY_LENGTH = 32


class Settings(BaseSettings):
    # Empty variables count as unset, so compose can pass `${VAR:-}` and the defaults below apply.
    model_config = SettingsConfigDict(case_sensitive=False, extra="ignore", env_ignore_empty=True)

    # None means "not configured": the service starts degraded and refuses runs.
    anthropic_api_key: SecretStr | None = None
    agent_service_api_key: SecretStr | None = None
    agent_model: str = "claude-sonnet-5-5"
    agent_max_turns: int = 40
    agent_max_budget_usd: float = 1.0
    agent_run_timeout_seconds: int = Field(default=600, gt=0)
    clippyjobs_api_url: str = Field(default="http://api:8080", min_length=1)
    idp_url: str = Field(min_length=1)
    agent_client_id: str = Field(min_length=1)
    agent_client_secret: SecretStr = Field(min_length=1)

    @field_validator("agent_service_api_key")
    @classmethod
    def _service_key_is_long_enough(cls, value: SecretStr | None) -> SecretStr | None:
        if value is not None and len(value.get_secret_value()) < MIN_SERVICE_KEY_LENGTH:
            raise ValueError(f"must be at least {MIN_SERVICE_KEY_LENGTH} characters")
        return value

    @property
    def is_configured(self) -> bool:
        """Runs are accepted only with a model key and a service key."""
        return self.anthropic_api_key is not None and self.agent_service_api_key is not None
