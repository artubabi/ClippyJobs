import httpx
import respx

from clippyjobs_agent.token_client import TokenClient

from .conftest import IDP_URL


async def test_token_is_cached_until_shortly_before_expiry(mock_api: respx.MockRouter) -> None:
    now = [0.0]
    route = mock_api.routes[0]
    client = TokenClient(httpx.AsyncClient(), IDP_URL, "agent", "secret", clock=lambda: now[0])

    assert await client.get_token() == "tok"
    now[0] = 3500
    assert await client.get_token() == "tok"
    assert route.call_count == 1

    now[0] = 3580
    await client.get_token()
    assert route.call_count == 2


async def test_uses_client_credentials_grant(mock_api: respx.MockRouter) -> None:
    client = TokenClient(httpx.AsyncClient(), IDP_URL, "agent", "secret")

    await client.get_token()

    body = mock_api.routes[0].calls.last.request.content.decode()
    assert "grant_type=client_credentials" in body
    assert "client_id=agent" in body


async def test_invalidate_forces_a_new_token(mock_api: respx.MockRouter) -> None:
    client = TokenClient(httpx.AsyncClient(), IDP_URL, "agent", "secret")
    await client.get_token()

    client.invalidate()
    await client.get_token()

    assert mock_api.routes[0].call_count == 2


async def test_missing_expires_in_uses_a_conservative_lifetime() -> None:
    now = [0.0]
    with respx.mock() as router:
        route = router.post(f"{IDP_URL}/connect/token").mock(
            return_value=httpx.Response(200, json={"access_token": "tok"})
        )
        client = TokenClient(httpx.AsyncClient(), IDP_URL, "agent", "secret", clock=lambda: now[0])

        await client.get_token()
        now[0] = 200
        await client.get_token()

        assert route.call_count == 1
        now[0] = 280
        await client.get_token()
        assert route.call_count == 2
