"""The client for the API and the IdP trusts the configured authority only (task 38)."""

import ssl
from pathlib import Path
from typing import Any

import httpx
import pytest

from clippyjobs_agent import api_client
from clippyjobs_agent.app import create_app
from clippyjobs_agent.settings import Settings


def contexts(monkeypatch: pytest.MonkeyPatch) -> list[Any]:
    seen: list[Any] = []
    plain = httpx.AsyncClient()

    def client(**arguments: Any) -> httpx.AsyncClient:
        seen.append(arguments["verify"])
        return plain

    monkeypatch.setattr(httpx, "AsyncClient", client)
    return seen


def test_without_a_ca_file_the_public_authorities_apply(monkeypatch: pytest.MonkeyPatch) -> None:
    seen = contexts(monkeypatch)

    api_client.create_http_client()

    assert seen == [True]


def test_with_a_ca_file_certificate_and_name_are_checked(monkeypatch: pytest.MonkeyPatch) -> None:
    seen = contexts(monkeypatch)
    loaded: list[str | None] = []
    context = ssl.create_default_context()

    def create(cafile: str | None = None) -> ssl.SSLContext:
        loaded.append(cafile)
        return context

    monkeypatch.setattr(ssl, "create_default_context", create)

    api_client.create_http_client("/certs/ca.crt")

    assert loaded == ["/certs/ca.crt"]
    assert seen == [context]
    assert context.verify_mode is ssl.CERT_REQUIRED
    assert context.check_hostname


def test_a_missing_ca_file_stops_the_service(tmp_path: Path) -> None:
    with pytest.raises(FileNotFoundError):
        api_client.create_http_client(str(tmp_path / "missing.crt"))


def test_the_service_uses_the_configured_authority(settings: Settings, tmp_path: Path) -> None:
    missing = str(tmp_path / "missing.crt")

    with pytest.raises(FileNotFoundError):
        create_app(settings.model_copy(update={"clippyjobs_ca_file": missing}))
