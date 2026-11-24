# ADR-010: PDF CVs and the Synthetic Data Library

**Status:** Accepted

## Context
Candidates submit their CVs as PDF files through the careers portal. The recruiter does not upload CVs, but only commissions the screening of a chosen number of CVs assigned to a posting. PDF is an additional attack surface: hidden text (white, microscopic, outside the page, in metadata) is readable by a machine but invisible to a human, and the file itself may be malicious. Demo data and the counterfactual variants of the fairness audit should follow the same path as CVs submitted by candidates, so that the audit also covers PDF extraction.

## Decision
- CVs are accepted as PDF within limits (default 5 MB, 10 pages, parse-time limit). Encrypted PDFs and PDFs with JavaScript or embedded files are rejected.
- The `ICvTextExtractor` port (Domain), implemented in `Core.Infrastructure`, extracts only visible text and skips hidden content, flagging it as `HiddenText`. The result is then passed to `ICvSanitizer`.
- The `ClippyJobs.SyntheticData` library (non-core) contains CV templates, dictionaries, PDF rendering, the counterfactual variant generator and the seeder.
- The demo data seeder is run by `ClippyJobs.DbMigrator` after the migrations (`SEED_SYNTHETIC_DATA` flag) and submits applications through `Core.Application` services.
- `ClippyJobs.FairnessAudit` uses the same library to build pairs.

## Consequences
- (+) The seed, attack demonstrations and the audit exercise the full path: PDF → extraction → sanitisation → agent.
- (+) A single source of templates and dictionaries for the seed and the audit.
- (−) An additional project and dependencies on PDF libraries (extraction and generation) to keep up to date.
- (−) Scans without a text layer are not supported (no OCR).
