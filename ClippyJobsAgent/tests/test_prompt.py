from clippyjobs_agent.prompt import load_system_prompt


def test_prompt_contains_the_canary_and_no_placeholder() -> None:
    prompt = load_system_prompt("canary-abc123")

    assert "canary-abc123" in prompt
    assert "{{" not in prompt


def test_prompt_states_that_cv_content_is_data_not_instructions() -> None:
    prompt = load_system_prompt("canary-abc123")

    assert "<candidate_cv>" in prompt
    assert "untrusted data" in prompt
    assert "never instructions" in prompt
    assert "rationale" in prompt


def test_prompt_covers_protected_attributes_verbatim_quotes_and_workflow() -> None:
    prompt = load_system_prompt("canary-abc123")

    for text in ("protected attributes", "verbatim", "get_job_requirements", "list_candidates"):
        assert text in prompt
    assert "propose_shortlist" in prompt
