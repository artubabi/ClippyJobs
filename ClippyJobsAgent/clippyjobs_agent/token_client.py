import asyncio
import time
from collections.abc import Callable

import httpx

_REFRESH_MARGIN_SECONDS = 30
# Used when the IdP omits expires_in, so a missing value never means a token request per call.
_DEFAULT_LIFETIME_SECONDS = 300


class TokenClient:
    def __init__(
        self,
        http: httpx.AsyncClient,
        idp_url: str,
        client_id: str,
        client_secret: str,
        clock: Callable[[], float] = time.monotonic,
    ) -> None:
        self._http = http
        self._token_url = f"{idp_url.rstrip('/')}/connect/token"
        self._client_id = client_id
        self._client_secret = client_secret
        self._clock = clock
        self._token: str | None = None
        self._expires_at = 0.0
        self._lock = asyncio.Lock()

    async def get_token(self) -> str:
        async with self._lock:
            if self._token is None or self._clock() >= self._expires_at - _REFRESH_MARGIN_SECONDS:
                await self._fetch()
            assert self._token is not None
            return self._token

    def invalidate(self) -> None:
        self._token = None

    async def _fetch(self) -> None:
        response = await self._http.post(
            self._token_url,
            data={
                "grant_type": "client_credentials",
                "client_id": self._client_id,
                "client_secret": self._client_secret,
            },
        )
        response.raise_for_status()
        body = response.json()
        self._token = str(body["access_token"])
        self._expires_at = self._clock() + float(body.get("expires_in", _DEFAULT_LIFETIME_SECONDS))
