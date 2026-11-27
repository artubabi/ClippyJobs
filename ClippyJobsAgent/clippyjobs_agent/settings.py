from pydantic import SecretStr
from pydantic_settings import BaseSettings, SettingsConfigDict


class Settings(BaseSettings):
    model_config = SettingsConfigDict(case_sensitive=False, extra="ignore")

    anthropic_api_key: SecretStr
    agent_model: str = "claude-sonnet-5-5"
    agent_max_turns: int = 40
    agent_max_budget_usd: float = 1.0
    clippyjobs_api_url: str = "http://api:8080"
    idp_url: str
    agent_client_id: str
    agent_client_secret: SecretStr
    agent_service_api_key: SecretStr
