from claude_agent_sdk import ClaudeAgentOptions

from clippyjobs_agent.api_client import ClippyJobsApiClient
from clippyjobs_agent.models import RunContext, RunRequest
from clippyjobs_agent.prompt import load_system_prompt
from clippyjobs_agent.settings import Settings
from clippyjobs_agent.tools import SERVER_NAME, allowed_tool_names, build_server

BUILT_IN_TOOLS = [
    "Bash",
    "Read",
    "Write",
    "Edit",
    "Glob",
    "Grep",
    "WebFetch",
    "WebSearch",
    "Task",
    "NotebookEdit",
]


def effective_limits(settings: Settings, request: RunRequest) -> tuple[int, float]:
    """A request can only lower the configured limits, never raise them."""
    max_turns = min(request.max_turns or settings.agent_max_turns, settings.agent_max_turns)
    max_budget = min(
        request.max_budget_usd or settings.agent_max_budget_usd, settings.agent_max_budget_usd
    )
    return max_turns, max_budget


def build_options(
    settings: Settings, api: ClippyJobsApiClient, run: RunContext, request: RunRequest
) -> ClaudeAgentOptions:
    if settings.anthropic_api_key is None:
        raise ValueError("ANTHROPIC_API_KEY is not configured")
    max_turns, max_budget_usd = effective_limits(settings, request)
    return ClaudeAgentOptions(
        model=settings.agent_model,
        system_prompt=load_system_prompt(run.canary_token),
        mcp_servers={SERVER_NAME: build_server(api, run)},
        strict_mcp_config=True,
        tools=[],
        allowed_tools=allowed_tool_names(run.mode),
        disallowed_tools=BUILT_IN_TOOLS,
        permission_mode="dontAsk",
        setting_sources=[],
        max_turns=max_turns,
        max_budget_usd=max_budget_usd,
        # The process environment of the service holds no secrets (see main.create), so the
        # key reaches the CLI only through here.
        env={
            "ANTHROPIC_API_KEY": settings.anthropic_api_key.get_secret_value(),
            "CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC": "1",
            # No memory or CLAUDE.md files of whoever runs the service reach the model's context.
            "CLAUDE_CODE_DISABLE_AUTO_MEMORY": "1",
            "CLAUDE_CODE_DISABLE_CLAUDE_MDS": "1",
        },
        # Transcripts would hold CV text and model output on disk.
        extra_args={"no-session-persistence": None},
    )
