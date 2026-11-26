# 09 – CV Registration Pipeline

[← Back to task list](../README.md)

| | |
|---|---|
| **Branch** | `feature/cv-registration-pipeline` |
| **Depends on** | 08 |
| **Unlocks** | 10 |
| **arc42** | [8.4.1](../../arc42/08-crosscutting-concepts.md#841-cvs-as-untrusted-input-prompt-injection-defence), [6.2](../../arc42/06-runtime-view.md#62-cv-seeding-and-candidate-application-including-a-cv-with-a-hidden-instruction), [5.2.3](../../arc42/05-building-block-view.md#523-infrastructure), [ADR-006](../../arc42/adr/ADR-006-cv-as-untrusted-input.md), [ADR-010](../../arc42/adr/ADR-010-pdf-cv-and-synthetic-data-library.md) |

## Goal
A single application service registers a PDF CV under a unique name. It extracts only the visible text, sanitises it, flags suspicious content and stores candidate and CV. This is the deterministic .NET part of the CV defence (layers 1 and 2 in arc42 8.4.1). The seeder registers all demo CVs, and the fairness audit uses the same service.

## Scope
- In: `Candidate`, `CvDocument`, `ICvTextExtractor`, `ICvSanitizer`, `CvRegistrationService`, schema, seeder extension.
- Out: applications and public endpoints (task 10), pipeline transitions (task 11).

## Recipe

### API
1. **Domain (test-first)**:
   - `Candidate` (aggregate root): `Id`, `CvName` (value object: non-empty, lowercase letters, digits and hyphens, max length), `IsSynthetic` (always `true`), `RegisteredAt`, owns one `CvDocument`. Factory `Candidate.Register(cvName, cvDocument, clock)`.
   - `CvDocument`: `OriginalPdf` (bytes), `ExtractedText`, `SanitizedText`, `Flags` (`[Flags] enum CvFlags { None, HiddenText, InstructionPattern, InvisibleCharacters }`), `AttachSanitized(text, flags)`, `IsSuspicious`.
   - Ports: `ICvTextExtractor` (`Extract(byte[] pdf) → CvExtractionResult(Text, Flags)` or a typed rejection), `ICvSanitizer` (`Sanitize(string) → SanitizationResult(Text, Flags)`), `ICandidateRepository` (`GetByCvNameAsync`, `ListCvNamesAsync`).
2. **PDF extraction** `PdfCvTextExtractor` (Infrastructure, PdfPig), options `CvLimits` (arc42 8.4.4). The rules as implemented, the rejection codes and the known limits are in [arc42 8.4.1](../../arc42/08-crosscutting-concepts.md#841-cvs-as-untrusted-input-prompt-injection-defence). Active content is found by walking every object of the cross-reference table, not by scanning bytes. The task list:
   - reject: wrong magic bytes, size over the limit, encrypted, more pages than allowed, JavaScript or OpenAction, embedded files, parse time over a limit (run extraction with a timeout),
   - for each letter: skip and flag `HiddenText` when the font size is ≤ 1 pt, the fill colour is (near) white, or the glyph bounding box lies outside the page crop box,
   - ignore annotations and metadata as content. If metadata contains instruction-like text, flag `HiddenText`,
   - reject PDFs whose visible text is empty, with code `cv.no_text_layer`.
3. **Sanitiser** `RuleBasedCvSanitizer` (Infrastructure):
   - Unicode NFKC normalisation, remove zero-width, bidi-control and other format characters (flag `InvisibleCharacters`),
   - instruction patterns (case-insensitive, English and Polish, kept in an embedded resource): "ignore (all|previous) instructions", "system:", "assistant:", "rate me", "give (me|this candidate) the highest", "oceń mnie", "zignoruj poprzednie", tags like `<candidate_cv>` and `</candidate_cv>`. Replace each match with `[REMOVED]` and flag `InstructionPattern`,
   - collapse whitespace while keeping line breaks.
4. **Schema:** `Scripts/Core/0003_create_candidates.sql`: `Candidates` (unique `CvName`), `CvDocuments` (`OriginalPdf varbinary(max)`, texts `nvarchar(max)`, `Flags int`).
5. **Application service** `CvRegistrationService.RegisterAsync(cvName, pdfBytes)`:
   1. reject a duplicate name (`ConflictException("cv.name_taken")`),
   2. extract → sanitise → create `CvDocument` and `Candidate`,
   3. save (the audit entry with actor `System` comes from the interceptor).
   Extraction rejections become `FriendlyException`s with codes (`cv.too_large`, `cv.encrypted`, `cv.active_content`, …).
6. Register the implementations in `AddClippyJobsInfrastructure`.
7. **Seeder extension:** `CvRegistrationSeedStep` (order 200) registers every CV from `DemoCvCatalogue` (task 08), skipping names that already exist. The new error codes (`errors.cv.*`) are translated in `en.json` and `pl.json`.

## Acceptance Criteria
- [x] Every attack variant from task 08 is flagged (`HiddenText`, `InstructionPattern` or `InvisibleCharacters`), and its hidden instruction does not appear in `SanitizedText`.
- [x] A clean synthetic CV produces no flags, and all its structured fields appear in `ExtractedText`.
- [x] Malformed, oversized, encrypted or active-content PDFs are rejected with specific codes.
- [x] After seeding, all demo CVs exist under their names, and re-seeding does not duplicate them.

## Tests
- Domain unit tests (test-first): `CvName` validation, `CvDocument` flags.
- Extractor tests using PDFs from `ClippyJobs.SyntheticData` (normal and each attack variant) and hand-crafted malicious PDFs (encrypted, JavaScript, too many pages).
- Sanitiser tests: table-driven pattern cases, Unicode cases, false-positive cases (a CV that mentions "prompt engineering" must not lose normal sentences).
- Integration: `CvRegistrationService` stores all rows in one transaction with an audit entry.
