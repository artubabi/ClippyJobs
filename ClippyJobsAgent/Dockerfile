FROM python:3.12-slim AS build
RUN pip install --no-cache-dir uv==0.13.10
WORKDIR /app
ENV UV_PROJECT_ENVIRONMENT=/app/.venv UV_COMPILE_BYTECODE=1
COPY pyproject.toml uv.lock ./
RUN uv sync --frozen --no-dev --no-install-project
COPY clippyjobs_agent ./clippyjobs_agent
RUN uv sync --frozen --no-dev

FROM python:3.12-slim
RUN useradd --create-home --uid 10001 agent
WORKDIR /app
COPY --from=build /app /app
ENV PATH="/app/.venv/bin:$PATH" PYTHONUNBUFFERED=1
USER agent
EXPOSE 8443
CMD ["uvicorn", "clippyjobs_agent.main:create", "--factory", "--host", "0.0.0.0", "--port", "8443", \
     "--ssl-certfile", "/certs/tls.crt", "--ssl-keyfile", "/certs/tls.key"]
