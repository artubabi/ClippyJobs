# Contract: Agent Tool Endpoints

[← Back to task list](../README.md) · [Task 12](../tasks/12-agent-tool-endpoints.md)

HTTP shapes of the endpoints that the agent's tools call (task 13 builds its API client against this document, task 12 implements it). Which tool uses which endpoint and with what permission is defined in [arc42 5.3](../../arc42/05-building-block-view.md#agent-tools-and-permissions). Behaviour, validation rules and error codes are defined in [arc42 5.2.7](../../arc42/05-building-block-view.md#527-agent-api) and are not repeated here.

Conventions: paths are as the API sees them (the agent calls `https://api:8443/agent/...` directly, without the `/api` prefix of nginx). Every call carries `Authorization: Bearer <agent token>` and may carry `X-Correlation-Id`. JSON properties are camelCase and enums are strings. Errors are ProblemDetails with `code`, `correlationId` and, for `422`, `errors` (field → error codes).

| Method and path | Request | Success response |
|-----------------|---------|------------------|
| `GET /agent/runs/{runId}/job` | – | `200` `{ title, description, requirements: [{ id, description, kind, weight }] }` (`kind`: `Mandatory`\|`NiceToHave`) |
| `GET /agent/runs/{runId}/applications` | – | `200` `{ applications: [{ applicationId }] }` |
| `GET /agent/runs/{runId}/applications/{applicationId}/cv` | – | `200` `{ applicationId, cvText, flags: [..] }`. `cvText` is the `SanitizedText`, `flags` are names of `HiddenText`, `InstructionPattern`, `InvisibleCharacters`. The response is `Cache-Control: no-store`. |
| `POST /agent/runs/{runId}/assessments` | `{ applicationId, score, recommendation, rationale, evidence: [{ requirementId, level, cvQuote }] }` (`recommendation`: `Shortlist`\|`Hold`\|`NotRecommended`, `level`: `Met`\|`Partial`\|`NotMet`) | `201` `{ applicationId }`, or `422` |
| `POST /agent/runs/{runId}/shortlist-proposal` | `{ items: [{ applicationId, rank, justification }], summary }` | `201` `{ proposalId }`, or `422` |
| `POST /agent/runs/{runId}/completion` | `{ status, turns, costUsd, error? }` (`status`: `Completed`\|`LimitExceeded`\|`Failed`; `status`, `turns` and `costUsd` are required) | `204`, or `422` |

Example of a rejected assessment (`422`):

```json
{
  "code": "assessment.invalid",
  "correlationId": "…",
  "errors": {
    "evidence[0].cvQuote": ["not_in_cv"],
    "recommendation": ["shortlist_with_unmet_mandatory"]
  }
}
```
