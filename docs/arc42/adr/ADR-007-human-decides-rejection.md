# ADR-007: Rejection Is Always the Recruiter's Decision

[← Back to architecture decisions](../09-architecture-decisions.md)

**Status:** Accepted

## Context
Rejecting a candidate is a high-risk action with legal and ethical consequences. The agent can be wrong or manipulated.

## Decision
- The agent only recommends (`Shortlist`/`Hold`/`NotRecommended`) and proposes a shortlist.
- `Application.Reject(actor, reason)` in Domain requires a `Recruiter` actor and a non-empty reason.
- The rejection endpoint is available only to the `Recruiter` policy, and the agent has no tool that changes the pipeline.
- Screening runs are commissioned only by the recruiter.
- The layers are described in [8.4.3](../08-crosscutting-concepts.md#843-human-approval).

## Consequences
- (+) The guarantee holds at three levels: tools, authorisation and domain.
- (−) More manual work for the recruiter. This is a deliberate trade-off in favour of control.
