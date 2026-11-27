from importlib.resources import files

_PLACEHOLDER = "{{canary_token}}"


def load_system_prompt(canary_token: str) -> str:
    template = files("clippyjobs_agent").joinpath("prompts/system.md").read_text(encoding="utf-8")
    return template.replace(_PLACEHOLDER, canary_token)
