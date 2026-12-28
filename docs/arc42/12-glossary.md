# 12. Glossary

[← Back to contents](README.md)

| Term | Code name | Definition |
|------|-----------|------------|
| Job posting | `JobPosting` | Job offer with a list of requirements, in state `Draft`, `Published` or `Closed` |
| Requirement | `JobRequirement` | Competence expected in a posting: mandatory (`Mandatory`) or nice-to-have (`NiceToHave`), with a weight |
| Careers portal | `/careers` | Public part of the application with published postings and the application form |
| Candidate | `Candidate` | Fictional person represented by a predefined, seeded CV with a unique name |
| Predefined CV | `CvName` | One of the seeded CVs that candidates can choose when applying. Uploading CVs is not possible. |
| Anonymous application | – | Application without signing in: posting + CV name, answered with an application number |
| Recruiter | `Recruiter` role | The user role for the recruiter panel. Manages recruitment and makes decisions. |
| Auditor | `Auditor` role | The user role for the auditor area. Starts and reads fairness audits and has no access to recruitment ([ADR-021](adr/ADR-021-separate-auditor-role.md)). |
| CV | `CvDocument` | The candidate's CV as a PDF, with extracted and sanitised text and flags |
| Text extraction | `ICvTextExtractor` | Extracting only the visible text from a PDF while skipping and flagging hidden content |
| Hidden content | `HiddenText` | Text in a PDF that is invisible to a human (background colour, microscopic, outside the page, metadata) but readable by a machine |
| Application | `Application` | A candidate's application for a specific posting. Has a pipeline stage. |
| Candidate pipeline | `PipelineStage` | Process stages: `New`, `Assessed`, `Shortlisted`, `Interviewed`, `Offer`, `Rejected` |
| Step back from the shortlist | `Unshortlist` | The recruiter takes an application back out of `Shortlisted`, to `Assessed` or `New` depending on whether the agent assessed it ([8.1](08-crosscutting-concepts.md#candidate-pipeline)) |
| Screening run | `ScreeningRun` | One agent run for a posting and a number of CVs chosen by the recruiter, with step and budget limits |
| Assessment | `Assessment` | Score 0–100, recommendation and rationale from the agent for one application |
| Requirement evidence | `RequirementEvidence` | Level of fulfilment of a requirement (`Met`/`Partial`/`NotMet`) with a quote from the CV |
| Recommendation | `Recommendation` | The agent's suggestion: `Shortlist`, `Hold`, `NotRecommended`. Does not change the pipeline stage. |
| Shortlist | `ShortlistProposal` | Short list of candidates proposed by the agent. The recruiter accepts it as proposed, accepts a modified selection or dismisses it |
| Audit trail | `AuditLogEntry` | Record of a change: who (candidate/recruiter/auditor/agent/system), what, when, why. Written by an EF Core interceptor. |
| Friendly exception | `FriendlyException` | Expected error with a stable code that the SPA translates into a user message |
| Error code | – | Stable identifier of an error (e.g. `screening.daily_budget_exceeded`), used as a translation key |
| Agent | `clippyjobs-agent` | Service running a language model loop (Claude Agent SDK) with custom tools |
| Agent tool | tool | Function exposed to the model and called within the agent loop (e.g. `submit_assessment`) |
| MCP server | `clippyjobs-mcp` | Separate, read-only service that offers the recruiter panel's data and the documentation as Model Context Protocol tools to AI clients, acting for the recruiter with exchanged tokens ([5.7](05-building-block-view.md#57-level-2--clippyjobs-mcp)) |
| AI assistant | `POST /assistant/chat`, `app-assistant-panel` | Read-only advisor in the recruiter panel that answers questions about the system and its live data with the MCP server's tools on the recruiter's behalf, and never acts ([5.3](05-building-block-view.md#assistant-mode)) |
| Agent loop | – | Cycle of model → tool call → result → model, until completion or a limit is reached |
| Prompt injection | – | Attack that places instructions in data (e.g. a CV) to change the model's behaviour |
| Sanitisation | `ICvSanitizer` | Deterministic .NET cleaning of a CV (invisible characters, instruction patterns) before the agent can read it |
| Human in the loop | – | Principle that high-risk actions are approved or performed by a human |
| Protected attribute | – | Attribute that must not influence the decision (e.g. gender, age, origin) |
| Counterfactual pair | `CounterfactualPair` | Two CVs identical except for the value of one protected attribute |
| A/A control | – | Pair of identical CVs used to estimate the noise (non-determinism) of assessments |
| Fairness audit | `FairnessAuditRun` | Procedure that checks whether the agent's decisions depend on protected attributes |
| McNemar test | – | Statistical test for paired binary observations (here: shortlist decision in a pair) |
| Wilcoxon signed-rank test | – | Non-parametric test of paired differences (here: score differences) |
| Holm correction | – | Method of adjusting p-values for multiple comparisons (several attributes) |
| IdP | `ClippyJobs.IdentityProvider` | Domain-agnostic identity provider (OpenIddict): authenticates users and clients and issues tokens with their roles |
| Role | `role` claim | Name assigned to a user or client in the IdP. The API's policies give it meaning. |
| Token exchange | `POST /connect/token`, RFC 8693 | A client of the IdP trades a user's token for a narrower one with another audience ([5.4](05-building-block-view.md#token-exchange)) |
| Delegated token | `act` claim | Token made by token exchange: a client acts for the recruiter. The API accepts it for reading only ([8.3](08-crosscutting-concepts.md#83-authentication-and-authorisation)) |
| JWT / JWKS | – | Digitally signed token / published set of public keys used to verify signatures |
| Policy | `Recruiter`, `Auditor`, `Agent` | Authorisation rule in the API assigned to an endpoint |
| Token bucket | – | Rate limiting algorithm: a bucket of tokens refilled at a fixed rate, and each request consumes one token |
| Canary token | – | Unique string in the system prompt. Its appearance in the output indicates a prompt leak. |
| DbUp | `ClippyJobs.DbMigrator` | Library that executes versioned SQL migration scripts |
| Synthetic data | `ClippyJobs.SyntheticData` | Fictional, deterministically generated data with no connection to real people |
