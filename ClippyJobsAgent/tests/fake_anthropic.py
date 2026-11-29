"""A local stand-in for the Anthropic Messages API that replays recorded model turns.

The real Claude Code CLI (bundled with the SDK) is pointed at it with ANTHROPIC_BASE_URL, so the
tool allow-list, the permission mode and the turn limit are enforced by the real CLI while the
model is a script. No API key and no network are needed.
"""

import json
import threading
from collections.abc import Callable
from dataclasses import dataclass, field
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from types import TracebackType
from typing import Any, Self


@dataclass(frozen=True)
class ToolUse:
    name: str
    input: dict[str, Any] = field(default_factory=dict)


@dataclass(frozen=True)
class Say:
    text: str


Turn = list[ToolUse | Say]
# A turn may also be computed from the request, e.g. to repeat something from the system prompt.
ScriptedTurn = Turn | Callable[[dict[str, Any]], Turn]


def _event(name: str, data: dict[str, Any]) -> bytes:
    return f"event: {name}\ndata: {json.dumps(data)}\n\n".encode()


def _tool_results(message: dict[str, Any]) -> list[dict[str, Any]]:
    content = message.get("content")
    if not isinstance(content, list):
        return []
    return [block for block in content if block.get("type") == "tool_result"]


class FakeAnthropic:
    """Answers the n-th model call with the n-th scripted turn, then with `Done` forever."""

    def __init__(self, turns: list[ScriptedTurn], repeat_last: bool = False) -> None:
        self._turns = turns
        self._repeat_last = repeat_last
        self.requests: list[dict[str, Any]] = []
        """Streamed requests that carry tools, i.e. the turns of the agent loop."""
        self.auxiliary_requests: list[dict[str, Any]] = []
        """Any other streamed request the CLI sends (titles, summaries, warm-ups)."""
        self._server = ThreadingHTTPServer(("127.0.0.1", 0), self._handler())
        self._thread = threading.Thread(target=self._server.serve_forever, daemon=True)

    @property
    def url(self) -> str:
        return f"http://127.0.0.1:{self._server.server_address[1]}"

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

    @property
    def tool_names_offered(self) -> list[str]:
        """The tools the CLI told the model about in its first call."""
        return [tool["name"] for tool in self.requests[0].get("tools", [])]

    def tool_results(self) -> list[dict[str, Any]]:
        """Every tool result the CLI sent back to the model, in order."""
        last = self.requests[-1]
        return [result for message in last["messages"] for result in _tool_results(message)]

    def _turn_for(self, body: dict[str, Any]) -> Turn:
        answered = sum(1 for message in body["messages"] if message["role"] == "assistant")
        if answered < len(self._turns):
            turn = self._turns[answered]
        elif self._repeat_last and self._turns:
            turn = self._turns[-1]
        else:
            return [Say("Done")]
        return turn(body) if callable(turn) else turn

    def _handler(self) -> type[BaseHTTPRequestHandler]:
        outer = self

        class Handler(BaseHTTPRequestHandler):
            def log_message(self, format: str, *args: Any) -> None:
                pass

            def do_POST(self) -> None:
                body = json.loads(self.rfile.read(int(self.headers["content-length"])))
                if not body.get("stream"):
                    self._send_json(body)
                    return
                is_turn = bool(body.get("tools"))
                (outer.requests if is_turn else outer.auxiliary_requests).append(body)
                self.send_response(200)
                self.send_header("content-type", "text/event-stream")
                self.end_headers()
                self._stream(body, outer._turn_for(body) if is_turn else [Say("ok")])

            def _send_json(self, body: dict[str, Any]) -> None:
                payload = {
                    "id": "msg_aux",
                    "type": "message",
                    "role": "assistant",
                    "model": body.get("model", "model"),
                    "content": [{"type": "text", "text": "ok"}],
                    "stop_reason": "end_turn",
                    "usage": {"input_tokens": 1, "output_tokens": 1},
                }
                self.send_response(200)
                self.send_header("content-type", "application/json")
                self.end_headers()
                self.wfile.write(json.dumps(payload).encode())

            def _stream(self, body: dict[str, Any], turn: Turn) -> None:
                write = self.wfile.write
                message = {
                    "id": f"msg_{len(outer.requests)}",
                    "type": "message",
                    "role": "assistant",
                    "model": body["model"],
                    "content": [],
                    "stop_reason": None,
                    "usage": {"input_tokens": 1, "output_tokens": 1},
                }
                write(_event("message_start", {"type": "message_start", "message": message}))
                for index, block in enumerate(turn):
                    if isinstance(block, ToolUse):
                        start: dict[str, Any] = {
                            "type": "tool_use",
                            "id": f"toolu_{len(outer.requests)}_{index}",
                            "name": block.name,
                            "input": {},
                        }
                        delta: dict[str, Any] = {
                            "type": "input_json_delta",
                            "partial_json": json.dumps(block.input),
                        }
                    else:
                        start = {"type": "text", "text": ""}
                        delta = {"type": "text_delta", "text": block.text}
                    write(
                        _event(
                            "content_block_start",
                            {"type": "content_block_start", "index": index, "content_block": start},
                        )
                    )
                    write(
                        _event(
                            "content_block_delta",
                            {"type": "content_block_delta", "index": index, "delta": delta},
                        )
                    )
                    write(
                        _event("content_block_stop", {"type": "content_block_stop", "index": index})
                    )
                stop = (
                    "tool_use" if any(isinstance(block, ToolUse) for block in turn) else "end_turn"
                )
                write(
                    _event(
                        "message_delta",
                        {
                            "type": "message_delta",
                            "delta": {"stop_reason": stop},
                            "usage": {"output_tokens": 5},
                        },
                    )
                )
                write(_event("message_stop", {"type": "message_stop"}))

        return Handler
