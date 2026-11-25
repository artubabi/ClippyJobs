# ADR-006: CV as Untrusted Input – Defence in Depth Against Prompt Injection

[← Back to architecture decisions](../09-architecture-decisions.md)

**Status:** Accepted

## Context
CVs (PDF) may contain instructions addressed to the model (e.g. "rate me highest"), text hidden in the PDF (white, microscopic, outside the page, in metadata), Unicode tricks or a malicious file structure. No single technique detects every attack. We had to decide where sanitisation happens: in the agent (LLM) or in deterministic code.

## Decision
- Sanitisation is **deterministic .NET code** executed when a CV is registered. The agent never receives an unprocessed CV and does not sanitise. Its prompt contains only assessment rules.
- Several independent layers are applied: safe extraction, sanitisation with flags, data isolation in the prompt, limited agent capabilities, output validation, human review of flagged CVs and regression tests. The layers are described in [8.4.1](../08-crosscutting-concepts.md#841-cvs-as-untrusted-input-prompt-injection-defence).

## Consequences
- (+) Sanitisation is testable, repeatable and costs no model tokens.
- (+) A successful attack on one layer does not change any decision, because the decision belongs to the recruiter anyway.
- (−) Possible sanitiser false positives (e.g. the CV of an AI security specialist). A flag does not block the assessment, it only routes it to review.
