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
    clippyjobs_api_url: str = Field(default="https://api:8443", min_length=1)
    idp_url: str = Field(min_length=1)
    # Certificate authority of the other ClippyJobs services. None: the public authorities apply.
    clippyjobs_ca_file: str | None = None
    agent_client_id: str = Field(min_length=1)
    agent_client_secret: SecretStr = Field(min_length=1)
    # The assistant (arc42 5.3): its only tool source is the MCP server of arc42 5.7.
    mcp_service_api_key: SecretStr | None = None
    clippyjobs_mcp_url: str = Field(default="https://mcp:8443/mcp", min_length=1)
    assistant_max_turns: int = Field(default=8, gt=0)
    assistant_max_budget_usd: float = Field(default=0.25, gt=0)
    assistant_timeout_seconds: int = Field(default=60, gt=0)

    @field_validator("agent_service_api_key", "mcp_service_api_key")
    @classmethod
    def _service_key_is_long_enough(cls, value: SecretStr | None) -> SecretStr | None:
        if value is not None and len(value.get_secret_value()) < MIN_SERVICE_KEY_LENGTH:
            raise ValueError(f"must be at least {MIN_SERVICE_KEY_LENGTH} characters")
        return value

    @property
    def is_configured(self) -> bool:
        """Runs are accepted only with a model key and a service key."""
        return self.anthropic_api_key is not None and self.agent_service_api_key is not None

    @property
    def assistant_is_configured(self) -> bool:
        """Questions are accepted only when runs are, and with the key of the MCP server."""
        return self.is_configured and self.mcp_service_api_key is not None

    @property
    def assistant_limits(self) -> tuple[int, float, int]:
        """Turns, budget and seconds of one question, never above the limits of a run."""
        return (
            min(self.assistant_max_turns, self.agent_max_turns),
            min(self.assistant_max_budget_usd, self.agent_max_budget_usd),
            min(self.assistant_timeout_seconds, self.agent_run_timeout_seconds),
        )
