from claude_agent_sdk import ClaudeAgentOptions
from claude_agent_sdk.types import McpHttpServerConfig

from clippyjobs_agent.assistant_checks import load_assistant_prompt
from clippyjobs_agent.options import BUILT_IN_TOOLS
from clippyjobs_agent.settings import Settings

MCP_SERVER_NAME = "clippyjobs_mcp"
# The read-only tools of the MCP server (arc42 5.7). The list is fixed here, not read from the
# server: a tool the server adds later (a write tool above all) is never allowed by accident.
ASSISTANT_TOOLS = (
    "list_postings",
    "get_posting",
    "pipeline_summary",
    "list_applications",
    "get_application",
    "list_screening_runs",
    "get_screening_run",
    "get_budget_status",
    "get_agent_status",
    "search_docs",
    "read_doc",
    "explain_error_code",
)
# The CLI expands these in the MCP headers from its own environment, so the token and the key are
# never part of its command line, the prompt or the MCP configuration.
TOKEN_VARIABLE = "CLIPPYJOBS_RECRUITER_TOKEN"
MCP_KEY_VARIABLE = "CLIPPYJOBS_MCP_SERVICE_KEY"


def assistant_tool_names() -> list[str]:
    return [f"mcp__{MCP_SERVER_NAME}__{name}" for name in ASSISTANT_TOOLS]


def build_assistant_options(
    settings: Settings,
    canary_token: str,
    language: str,
    recruiter_token: str,
    correlation_id: str,
) -> ClaudeAgentOptions:
    if settings.anthropic_api_key is None or settings.mcp_service_api_key is None:
        raise ValueError("the assistant is not configured")
    max_turns, max_budget_usd, _ = settings.assistant_limits
    server: McpHttpServerConfig = {
        "type": "http",
        "url": settings.clippyjobs_mcp_url,
        "headers": {
            "X-Service-Key": f"${{{MCP_KEY_VARIABLE}}}",
            "Authorization": f"Bearer ${{{TOKEN_VARIABLE}}}",
            "X-Correlation-Id": correlation_id,
        },
    }
    # An addition to the public authorities, which the CLI needs for the Anthropic API.
    trust = (
        {"NODE_EXTRA_CA_CERTS": settings.clippyjobs_ca_file} if settings.clippyjobs_ca_file else {}
    )
    return ClaudeAgentOptions(
        model=settings.agent_model,
        system_prompt=load_assistant_prompt(canary_token, language),
        mcp_servers={MCP_SERVER_NAME: server},
        strict_mcp_config=True,
        tools=[],
        allowed_tools=assistant_tool_names(),
        disallowed_tools=BUILT_IN_TOOLS,
        permission_mode="dontAsk",
        setting_sources=[],
        max_turns=max_turns,
        max_budget_usd=max_budget_usd,
        env={
            "ANTHROPIC_API_KEY": settings.anthropic_api_key.get_secret_value(),
            MCP_KEY_VARIABLE: settings.mcp_service_api_key.get_secret_value(),
            TOKEN_VARIABLE: recruiter_token,
            "CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC": "1",
            "CLAUDE_CODE_DISABLE_AUTO_MEMORY": "1",
            "CLAUDE_CODE_DISABLE_CLAUDE_MDS": "1",
            **trust,
        },
        # A transcript would keep the question, the tool results and the answer on disk.
        extra_args={"no-session-persistence": None},
    )
