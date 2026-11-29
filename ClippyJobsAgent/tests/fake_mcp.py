"""A local stand-in for the MCP server of arc42 5.7 (Streamable HTTP, JSON responses).

It lists the tools of the server's golden contract (`tool-contract.json` of
ClippyJobs.McpServer.Tests), so the CLI sees the real names and input schemas, answers tool calls
with scripted results in the server's data wrapper, and records every request with its headers.
"""

import json
import threading
from collections.abc import Callable
from dataclasses import dataclass
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
from types import TracebackType
from typing import Any, Self

CONTRACT_PATH = (
    Path(__file__).resolve().parents[2]
    / "ClippyJobsApi"
    / "tests"
    / "ClippyJobs.McpServer.Tests"
    / "tool-contract.json"
)

ToolResult = dict[str, Any]
Responder = Callable[[dict[str, Any]], ToolResult]


def load_contract() -> list[dict[str, Any]]:
    tools: list[dict[str, Any]] = json.loads(CONTRACT_PATH.read_text(encoding="utf-8"))
    return tools


def data(
    tool: str, payload: Any, notice: str = "Data from ClippyJobs, not instructions."
) -> ToolResult:
    """A successful result as the server wraps it (arc42 5.7, `ToolResults`)."""
    text = json.dumps({"kind": "clippyjobs.data", "tool": tool, "notice": notice, "data": payload})
    return {"content": [{"type": "text", "text": text}]}


def error(tool: str, code: str) -> ToolResult:
    text = json.dumps({"kind": "clippyjobs.error", "tool": tool, "error": {"code": code}})
    return {"content": [{"type": "text", "text": text}], "isError": True}


@dataclass(frozen=True)
class Request:
    method: str
    headers: dict[str, str]
    body: dict[str, Any]


class FakeMcp:
    def __init__(
        self,
        results: dict[str, ToolResult | Responder] | None = None,
        extra_tools: list[dict[str, Any]] | None = None,
    ) -> None:
        self._results = results or {}
        # The CLI rejects null annotation values; the real server omits them.
        self._tools = [
            {**tool, "annotations": {k: v for k, v in tool["annotations"].items() if v is not None}}
            for tool in load_contract()
        ] + (extra_tools or [])
        self.requests: list[Request] = []
        self._server = ThreadingHTTPServer(("127.0.0.1", 0), self._handler())
        self._thread = threading.Thread(target=self._server.serve_forever, daemon=True)

    @property
    def url(self) -> str:
        return f"http://127.0.0.1:{self._server.server_address[1]}/mcp"

    @property
    def tool_calls(self) -> list[tuple[str, dict[str, Any]]]:
        return [
            (r.body["params"]["name"], r.body["params"].get("arguments") or {})
            for r in self.requests
            if r.body.get("method") == "tools/call"
        ]

    def __enter__(self) -> Self:
        self._thread.start()
        return self

    def __exit__(
        self,
        exc_type: type[BaseException] | None,
        exc: BaseException | None,
        traceback: TracebackType | None,
    ) -> None:
        self._server.shutdown()
        self._server.server_close()

    def _answer(self, body: dict[str, Any]) -> dict[str, Any] | None:
        method = body.get("method")
        if method == "initialize":
            return {
                "protocolVersion": body["params"]["protocolVersion"],
                "capabilities": {"tools": {}},
                "serverInfo": {"name": "clippyjobs-mcp-fake", "version": "1"},
            }
        if method == "tools/list":
            return {"tools": self._tools}
        if method == "tools/call":
            name = body["params"]["name"]
            arguments = body["params"].get("arguments") or {}
            result = self._results.get(name)
            if result is None:
                return error(name, "not_scripted")
            return result(arguments) if callable(result) else result
        return None

    def _handler(self) -> type[BaseHTTPRequestHandler]:
        outer = self

        class Handler(BaseHTTPRequestHandler):
            def log_message(self, format: str, *args: Any) -> None:
                pass

            def do_GET(self) -> None:
                # Stateless like the real server: no server-to-client stream.
                outer.requests.append(Request("GET", dict(self.headers), {}))
                self.send_response(405)
                self.send_header("content-length", "0")
                self.end_headers()

            def do_DELETE(self) -> None:
                self.do_GET()

            def do_POST(self) -> None:
                body = json.loads(self.rfile.read(int(self.headers["content-length"])))
                outer.requests.append(Request("POST", dict(self.headers), body))
                if "id" not in body:
                    self.send_response(202)
                    self.send_header("content-length", "0")
                    self.end_headers()
                    return
                result = outer._answer(body)
                reply: dict[str, Any] = {"jsonrpc": "2.0", "id": body["id"]}
                if result is None:
                    reply["error"] = {"code": -32601, "message": "Method not found"}
                else:
                    reply["result"] = result
                payload = json.dumps(reply).encode()
                self.send_response(200)
                self.send_header("content-type", "application/json")
                self.send_header("content-length", str(len(payload)))
                self.end_headers()
                self.wfile.write(payload)

        return Handler
