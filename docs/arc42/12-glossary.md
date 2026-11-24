# 12. Glossary

| Term | Code name | Definition |
|------|-----------|------------|
| Job posting | `JobPosting` | Job offer with a list of requirements, in state `Draft`, `Published` or `Closed` |
| Requirement | `JobRequirement` | Competence expected in a posting: mandatory (`Mandatory`) or nice-to-have (`NiceToHave`), with a weight |
| Careers portal | `/careers` | Public part of the application with published postings and the application form |
| Candidate | `Candidate` | Fictional person who submitted a CV anonymously (without an account) through the careers portal |
| Anonymous application | – | Application without signing in: PDF + e-mail, answered with an application number |
| Recruiter | `Recruiter` role | The only user with an account. Manages recruitment and makes decisions. |
| CV | `CvDocument` | The candidate's CV as a PDF, with extracted and sanitised text and flags |
| Text extraction | `ICvTextExtractor` | Extracting only the visible text from a PDF while skipping and flagging hidden content |
| Hidden content | `HiddenText` | Text in a PDF that is invisible to a human (background colour, microscopic, outside the page, metadata) but readable by a machine |
| Application | `Application` | A candidate's application for a specific posting. Has a pipeline stage. |
| Candidate pipeline | `PipelineStage` | Process stages: `New`, `Assessed`, `Shortlisted`, `InterviewScheduled`, `Interviewed`, `Offer`, `Rejected` |
| Screening run | `ScreeningRun` | One agent run for a posting and a number of CVs chosen by the recruiter, with step and budget limits |
| Assessment | `Assessment` | Score 0–100, recommendation and rationale from the agent for one application |
| Requirement evidence | `RequirementEvidence` | Level of fulfilment of a requirement (`Met`/`Partial`/`NotMet`) with a quote from the CV |
| Recommendation | `Recommendation` | The agent's suggestion: `Shortlist`, `Hold`, `NotRecommended`. Does not change the pipeline stage. |
| Shortlist | `ShortlistProposal` | Short list of candidates proposed by the agent and approved by the recruiter |
| Slot | `InterviewSlot` | Time range available for an interview |
| Interview | `Interview` | Scheduled meeting with a candidate in a slot |
| Audit trail | `AuditLogEntry` | Record of a decision or action: who (candidate/recruiter/agent/system), what, when, why |
| Agent | `clippyjobs-agent` | Service running a language model loop (Claude Agent SDK) with custom tools |
| Agent tool | tool | Function exposed to the model and called within the agent loop (e.g. `submit_assessment`) |
| Agent loop | – | Cycle of model → tool call → result → model, until completion or a limit is reached |
| Prompt injection | – | Attack that places instructions in data (e.g. a CV) to change the model's behaviour |
| Sanitisation | `ICvSanitizer` | Cleaning a CV of invisible characters and instruction patterns before the agent reads it |
| Human in the loop | – | Principle that high-risk actions are approved or performed by a human |
| Protected attribute | – | Attribute that must not influence the decision (e.g. gender, age, origin) |
| Counterfactual pair | `CounterfactualPair` | Two CVs identical except for the value of one protected attribute |
| A/A control | – | Pair of identical CVs used to estimate the noise (non-determinism) of assessments |
| Fairness audit | `FairnessAuditRun` | Procedure that checks whether the agent's decisions depend on protected attributes |
| McNemar test | – | Statistical test for paired binary observations (here: shortlist decision in a pair) |
| Wilcoxon signed-rank test | – | Non-parametric test of paired differences (here: score differences) |
| Holm correction | – | Method of adjusting p-values for multiple comparisons (several attributes) |
| IdP | `ClippyJobs.IdentityProvider` | Identity provider: verifies credentials and issues tokens |
| JWT / JWKS | – | Digitally signed token / published set of public keys used to verify signatures |
| Policy | `Recruiter`, `Agent` | Authorisation rule in the API assigned to an endpoint |
| Canary token | – | Unique string in the system prompt. Its appearance in the output indicates a prompt leak. |
| DbUp | `ClippyJobs.DbMigrator` | Library that executes versioned SQL migration scripts |
| Synthetic data | `ClippyJobs.SyntheticData` | Fictional, deterministically generated data with no connection to real people |
