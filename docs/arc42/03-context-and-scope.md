# 3. Context and Scope

[← Back to contents](README.md)

## 3.1 Business Context

```mermaid
flowchart LR
    candidate["👤 Candidate<br/>[Person, anonymous]<br/>Browses postings, applies with a predefined CV"]
    recruiter["👤 Recruiter<br/>[Person, Recruiter role]<br/>Runs recruitment, makes decisions"]
    auditor["👤 Auditor<br/>[Person, Auditor role]<br/>Checks the agent for bias"]
    system["ClippyJobs<br/>[System]<br/>Careers portal, job postings, pipeline,<br/>agent screening, fairness audit"]
    llm["Anthropic API<br/>[External system]<br/>Claude Sonnet language model"]

    candidate -- "posting + chosen CV name" --> system
    system -- "published postings, CV names, application number" --> candidate
    recruiter -- "manages postings, commissions screening,<br/>accepts shortlist, moves and rejects" --> system
    system -- "recommendations, justifications, flags,<br/>assistant answers" --> recruiter
    auditor -- "starts and cancels fairness audits" --> system
    system -- "audit progress, fairness reports" --> auditor
    system -- "prompts with sanitised CVs" --> llm
    llm -- "model responses, tool calls" --> system
```

| Partner | Input to the system | Output from the system |
|---------|---------------------|------------------------|
| Candidate (anonymous, no account) | Choice of a published posting and of a predefined CV by name | Published postings, names of the available CVs, application number |
| Recruiter (`Recruiter` role) | Job postings, screening requests (posting + number of CVs), decisions (shortlist acceptance, pipeline moves, rejection), questions to the AI assistant | Pipeline, original CV, agent assessments and justifications, CV flags, assistant answers with links and sources |
| Auditor (`Auditor` role) | Fairness audit requests (posting, size, attributes, budget), cancelling an audit | Titles and statuses of the postings, audit progress, fairness audit reports |
| Anthropic API | Model responses (text, tool calls), token usage | System prompt, posting requirements, **sanitised** CVs inside a data block; for the assistant the conversation and the results of the read-only MCP tools (no CV text) |

Out of scope:
- Uploading CVs. Only the CVs seeded by `ClippyJobs.SyntheticData` exist in the system ([ADR-011](adr/ADR-011-anonymous-applications-with-predefined-cvs.md)).
- Candidate accounts, candidate contact data, application status tracking, contacting candidates from the system.
- Interview scheduling. Interviews happen outside the system, and the recruiter only moves the application to `Interviewed`.
- Integrations with external calendars and ATS/HR systems.
- Real personal data.
- User management. The migrator creates the fixed demo users ([ADR-020](adr/ADR-020-demo-users-in-microsoft-identity.md)).

## 3.2 Technical Context

```mermaid
flowchart LR
    cbrowser["Browser<br/>[Candidate]"]
    rbrowser["Browser<br/>[Recruiter, auditor]"]
    subgraph cj["ClippyJobs"]
        app["ClippyJobsApp<br/>[Angular SPA + nginx]<br/>public routes, recruiter panel, auditor area"]
        idp["ClippyJobs.IdentityProvider<br/>[ASP.NET Core, OpenIddict]"]
        api["ClippyJobs.Api"]
        agent["clippyjobs-agent<br/>[Python, Claude Agent SDK]<br/>isolated environment"]
        mcp["clippyjobs-mcp<br/>[ASP.NET Core, MCP C# SDK]<br/>read-only tools"]
        db[("MS SQL<br/>schemas: dbo, idp")]
    end
    anthropic["Anthropic API<br/>[external]"]

    cbrowser -- "HTTPS" --> app
    rbrowser -- "HTTPS" --> app
    app -- "HTTPS /api/public/* (anonymous, rate limited)" --> api
    app -- "HTTPS /api/* (Bearer JWT)" --> api
    app -- "HTTPS /idp/*: token" --> idp
    api -- "HTTPS: discovery + JWKS, token exchange" --> idp
    api -- "HTTPS: POST /runs, POST /assistant, GET /health" --> agent
    agent -- "HTTPS: MCP, service key + MCP token" --> mcp
    agent -- "HTTPS /api/agent/*, Bearer JWT (Agent role)" --> api
    agent -- "HTTPS: client credentials" --> idp
    agent -- "HTTPS: Messages API" --> anthropic
    mcp -- "HTTPS: discovery + JWKS, token exchange" --> idp
    mcp -- "HTTPS /api/* GET, Bearer JWT (exchanged API token)" --> api
    api -- "TDS (EF Core), schema dbo" --> db
    idp -- "TDS (EF Core), schema idp" --> db
```

| Channel | Protocol | Description |
|---------|----------|-------------|
| Browser → ClippyJobsApp | HTTPS | Static SPA. nginx proxies `/api/` to the API and `/idp/` to the IdP, so the browser talks to a single origin. |
| SPA (candidate) → API | HTTPS, JSON | `/api/public/*` endpoints without authentication: published postings, CV names, application submission (`{ cvName }`). Rate limited per IP. |
| SPA (recruiter, auditor) → IdP | HTTPS, JSON, form and browser redirects | Authorization code flow with PKCE ([6.1](06-runtime-view.md#61-user-sign-in)). It ends with a JWT with the user's roles. |
| SPA (recruiter) → API | HTTPS, JSON, `Authorization: Bearer` | Recruiter endpoints protected by the `Recruiter` policy. |
| SPA (auditor) → API | HTTPS, JSON, `Authorization: Bearer` | Fairness audit endpoints protected by the `Auditor` policy. |
| API → IdP, clippyjobs-mcp → IdP | HTTPS, form | OpenID discovery and public keys (JWKS) to verify token signatures, and token exchange with the own client credentials ([5.4](05-building-block-view.md#token-exchange)). |
| API → clippyjobs-agent | HTTPS, JSON | Starts a run (`POST /runs`), authenticated with a shared service key, and reads the agent status from the anonymous `GET /health` for the dashboard and the screening panel ([5.2.3](05-building-block-view.md#523-infrastructure)). Internal network only. |
| API → clippyjobs-agent (assistant) | HTTPS, JSON | One recruiter question (`POST /assistant`) with the service key and the exchanged MCP token in `X-Recruiter-Token`; the answer comes back in the same response ([5.2.12](05-building-block-view.md#5212-assistant-api), [5.3](05-building-block-view.md#assistant-mode)). |
| clippyjobs-agent → clippyjobs-mcp | HTTPS, MCP Streamable HTTP | The assistant's only tool source: the CLI connects with the MCP service key and the MCP token it got from the API ([5.7](05-building-block-view.md#57-level-2--clippyjobs-mcp)). |
| clippyjobs-agent → API | HTTPS, JSON, `Authorization: Bearer` | Agent tools call narrow `/api/agent/*` endpoints protected by the `Agent` policy. |
| clippyjobs-agent → IdP | HTTPS, form | `client_credentials` grant, returns a JWT with the client's roles. |
| MCP client → clippyjobs-mcp → API | HTTPS, MCP Streamable HTTP; JSON, `Authorization: Bearer` | Read-only tools for AI clients inside the compose network (the assistant is the first): the client sends the service key and a token for the MCP server, the MCP server validates it, exchanges it for an API token and calls the recruiter endpoints with `GET` only ([5.7](05-building-block-view.md#57-level-2--clippyjobs-mcp)). |
| clippyjobs-agent → Anthropic API | HTTPS | The only outbound Internet traffic. The API key exists only in the agent container. |
| .NET hosts → MS SQL | TDS | EF Core through repositories. Core uses the default schema and the IdP uses the `idp` schema. The DbUp migrator creates both. |
