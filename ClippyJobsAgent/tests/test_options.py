from clippyjobs_agent.api_client import ClippyJobsApiClient
from clippyjobs_agent.models import ScreeningMode
from clippyjobs_agent.options import BUILT_IN_TOOLS, build_options
from clippyjobs_agent.settings import Settings

from .conftest import make_request, make_run


def test_shortlist_run_allows_exactly_the_five_clippyjobs_tools(
    settings: Settings, api: ClippyJobsApiClient
) -> None:
    options = build_options(settings, api, make_run(), make_request())

    assert options.allowed_tools == [
        "mcp__clippyjobs__get_job_requirements",
        "mcp__clippyjobs__list_candidates",
        "mcp__clippyjobs__get_candidate_cv",
        "mcp__clippyjobs__submit_assessment",
        "mcp__clippyjobs__propose_shortlist",
    ]


def test_single_assessment_run_has_no_shortlist_tool(
    settings: Settings, api: ClippyJobsApiClient
) -> None:
    mode = ScreeningMode.SINGLE_ASSESSMENT
    options = build_options(settings, api, make_run(mode), make_request(mode))

    assert "mcp__clippyjobs__propose_shortlist" not in (options.allowed_tools or [])
    assert len(options.allowed_tools or []) == 4


def test_built_in_tools_are_disabled_and_nothing_is_loaded_from_disk(
    settings: Settings, api: ClippyJobsApiClient
) -> None:
    options = build_options(settings, api, make_run(), make_request())

    assert options.disallowed_tools == [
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
    assert options.disallowed_tools == BUILT_IN_TOOLS
    assert options.tools == []
    assert options.setting_sources == []
    assert options.cwd is None
    assert options.permission_mode == "dontAsk"
    assert isinstance(options.mcp_servers, dict)
    assert list(options.mcp_servers) == ["clippyjobs"]


def test_limits_default_to_the_settings(settings: Settings, api: ClippyJobsApiClient) -> None:
    options = build_options(settings, api, make_run(), make_request())

    assert options.max_turns == 40
    assert options.max_budget_usd == 1.0
    assert options.model == "claude-sonnet-5-5"


def test_a_request_can_lower_but_never_raise_the_limits(
    settings: Settings, api: ClippyJobsApiClient
) -> None:
    lowered = build_options(settings, api, make_run(), make_request(maxTurns=10, maxBudgetUsd=0.25))
    raised = build_options(settings, api, make_run(), make_request(maxTurns=500, maxBudgetUsd=99))

    assert (lowered.max_turns, lowered.max_budget_usd) == (10, 0.25)
    assert (raised.max_turns, raised.max_budget_usd) == (40, 1.0)


def test_system_prompt_contains_the_run_canary(
    settings: Settings, api: ClippyJobsApiClient
) -> None:
    options = build_options(settings, api, make_run(), make_request())

    assert "canary-9f3a7c21" in str(options.system_prompt)


def test_cli_gets_no_telemetry_and_writes_no_session_transcript(
    settings: Settings, api: ClippyJobsApiClient
) -> None:
    options = build_options(settings, api, make_run(), make_request())

    assert options.env["CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC"] == "1"
    assert options.env["ANTHROPIC_API_KEY"] == "sk-test"
    assert options.extra_args == {"no-session-persistence": None}
