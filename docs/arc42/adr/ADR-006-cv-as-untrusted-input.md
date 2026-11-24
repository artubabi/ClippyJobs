# ADR-006: CV as Untrusted Input – Defence in Depth Against Prompt Injection

**Status:** Accepted

## Context
CVs (PDF) come from anonymous candidates. They may contain instructions addressed to the model (e.g. "rate me highest"), text hidden in the PDF (white, microscopic, outside the page, in metadata), Unicode tricks or a malicious file structure. No single technique detects every attack.

## Decision
Several independent layers are applied:
1. safe PDF extraction (`ICvTextExtractor`): limits, rejection of active content, visible text only, hidden content flagged,
2. sanitisation and pattern detection (`ICvSanitizer`) with flags; the original never reaches the agent,
3. isolation of the CV in a dedicated data block, with a system prompt that defines it as data,
4. limited agent capabilities (ADR-003),
5. output validation in the API (quotes must appear in the CV, completeness, consistency),
6. assessments of flagged CVs marked for human review,
7. regression tests on a corpus of PDFs with attacks.

## Consequences
- (+) A successful attack on one layer does not change any decision, because the decision belongs to the recruiter anyway.
- (−) Possible sanitiser false positives (e.g. the CV of an AI security specialist). A flag does not block the assessment, it only routes it to review.
