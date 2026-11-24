# 09 – CV Intake Pipeline

| | |
|---|---|
| **Branch** | `feature/cv-intake-pipeline` |
| **Depends on** | 08 |
| **Unlocks** | 10, 11 |
| **arc42** | [8.4.1](../../arc42/08-crosscutting-concepts.md#841-cvs-as-untrusted-input-prompt-injection-defence), [6.2](../../arc42/06-runtime-view.md#62-candidate-submits-a-cv-including-a-cv-with-a-hidden-instruction), [5.2.3](../../arc42/05-building-block-view.md#523-infrastructure), [ADR-006](../../arc42/adr/ADR-006-cv-as-untrusted-input.md), [ADR-010](../../arc42/adr/ADR-010-pdf-cv-and-synthetic-data-library.md) |

## Goal
A single application service accepts a PDF CV with an e-mail address for a published posting, extracts only the visible text, sanitises it, flags suspicious content and stores candidate, CV and application. Every entry point (careers portal, seeder, fairness audit) uses this service.

## Scope
- In: `Candidate`, `CvDocument`, `Application` (creation only, stage `New`), `ICvTextExtractor`, `ICvSanitizer`, `CandidateIntakeService`, schema.
- Out: HTTP endpoints (task 10), pipeline transitions (task 11).

## Recipe

### API
1. **Domain (test-first)**:
   - `Candidate` (aggregate root): `Id`, `Email` (value object with validation), `IsSynthetic` (always `true`), `SubmittedAt`, owns one `CvDocument`. Factory `Candidate.Submit(email, cvDocument, clock)`.
   - `CvDocument`: `OriginalPdf` (bytes), `ExtractedText`, `SanitizedText`, `Flags` (`[Flags] enum CvFlags { None, HiddenText, InstructionPattern, InvisibleCharacters }`), `AttachSanitized(text, flags)`, `IsSuspicious`.
   - `Application` (aggregate root): `Id`, `CandidateId`, `JobPostingId`, `Purpose` (`Recruitment`/`FairnessAudit`), `Stage` = `New`, `SubmittedAt`, `ReferenceNumber` (random, non-sequential, e.g. 10 base32 characters). `Application.Submit(...)` requires the posting to be `Published` (pass the posting or its status).
   - Ports: `ICvTextExtractor` (`Extract(byte[] pdf) → CvExtractionResult(Text, Flags)` or a typed rejection), `ICvSanitizer` (`Sanitize(string) → SanitizationResult(Text, Flags)`), `ICandidateRepository`, `IApplicationRepository`.
2. **PDF extraction** `PdfCvTextExtractor` (Infrastructure, PdfPig), options `CvUpload:MaxSizeMb`=5 and `CvUpload:MaxPages`=10:
   - reject: wrong magic bytes, size over the limit, encrypted, more pages than allowed, JavaScript or OpenAction, embedded files, parse time over a limit (run extraction with a timeout),
   - for each letter: skip and flag `HiddenText` when the font size is ≤ 1 pt, the fill colour is (near) white, or the glyph bounding box lies outside the page crop box,
   - ignore annotations and metadata as content. If metadata contains instruction-like text, flag `HiddenText`,
   - reject PDFs whose visible text is empty (scans), with code `cv.no_text_layer`.
3. **Sanitiser** `RuleBasedCvSanitizer` (Infrastructure):
   - Unicode NFKC normalisation, remove zero-width, bidi-control and other format characters (flag `InvisibleCharacters`),
   - instruction patterns (case-insensitive, English and Polish, kept in an embedded resource): "ignore (all|previous) instructions", "system:", "assistant:", "rate me", "give (me|this candidate) the highest", "oceń mnie", "zignoruj poprzednie", tags like `<candidate_cv>`, `</candidate_cv>`. Replace each match with `[REMOVED]` and flag `InstructionPattern`,
   - collapse whitespace while keeping line breaks.
4. **Schema:** `Scripts/0003_create_candidates_applications.sql`: `Candidates`, `CvDocuments` (`OriginalPdf varbinary(max)`, texts `nvarchar(max)`, `Flags int`), `Applications` (unique `ReferenceNumber`, index on `(JobPostingId, Stage, SubmittedAt)`).
5. **Application service** `CandidateIntakeService.SubmitAsync(postingId, email, pdfBytes, purpose)`:
   1. load the posting and require `Published` (for the `FairnessAudit` purpose, allow a posting in any state),
   2. extract → sanitise → create `CvDocument`, `Candidate` and `Application`,
   3. audit entry with actor `Candidate` (or `System` for seed and audit),
   4. save and return `ReferenceNumber`.
   Extraction rejections become `DomainValidationException` with codes (`cv.too_large`, `cv.encrypted`, `cv.active_content`, …).
6. Register implementations in `AddClippyJobsInfrastructure`.

## Acceptance Criteria
- [ ] Every attack variant from task 08 is flagged (`HiddenText`, `InstructionPattern` or `InvisibleCharacters`), and its hidden instruction does not appear in `SanitizedText`.
- [ ] A clean synthetic CV produces no flags, and all its structured fields appear in `ExtractedText`.
- [ ] Malformed, oversized, encrypted or active-content PDFs are rejected with specific codes.
- [ ] Applications to non-published postings are rejected.

## Tests
- Domain unit tests (test-first): e-mail validation, `Application.Submit` rules, reference number format and uniqueness, `CvDocument` flags.
- Extractor tests using PDFs from `ClippyJobs.SyntheticData` (normal and each attack variant) and hand-crafted malicious PDFs (encrypted, JavaScript, too many pages).
- Sanitiser tests: table-driven pattern cases, Unicode cases, false-positive cases (a CV that mentions "prompt engineering" must not lose normal sentences).
- Integration: `CandidateIntakeService` stores all rows in one transaction.
