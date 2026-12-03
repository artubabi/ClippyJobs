namespace ClippyJobs.McpServer.Infrastructure.Json;

/// <summary>
/// The allow-lists of the tools that read applications and screening runs, the DTOs that come closest to CV content.
/// A test compares them with the API's DTO types, so a new or renamed field fails the build until it is added here or excluded on purpose.
/// </summary>
public static class Projections
{
    public static JsonShape Evidence { get; } = Shape(["requirementId", "requirementDescription", "requirementKind", "level", "cvQuote"]);

    /// <summary>One assessment with its rationale and evidence (about 2 to 3 KB each).</summary>
    public static JsonShape AssessmentDetail { get; } = Shape(
        ["screeningRunId", "applicationId", "referenceNumber", "cvName", "score", "recommendation", "rationale", "requiresHumanReview", "flags"],
        new Dictionary<string, JsonShape?> { ["evidence"] = Evidence });

    /// <summary>One line per assessment, so a run of 50 CVs stays well below the result limit.</summary>
    public static JsonShape AssessmentLine { get; } = Shape(
        ["screeningRunId", "applicationId", "referenceNumber", "cvName", "score", "recommendation", "requiresHumanReview", "flags"],
        excluded: ["rationale", "evidence"]);

    public static JsonShape ShortlistItemDetail { get; } = Shape(["applicationId", "referenceNumber", "cvName", "rank", "justification"]);

    public static JsonShape ShortlistItemLine { get; } = Shape(["applicationId", "referenceNumber", "cvName", "rank"], excluded: ["justification"]);

    public static JsonShape ProposalLine { get; } = Shape(
        ["id", "runId", "status", "summary", "wasModified", "decisionReason", "decidedAt"],
        new Dictionary<string, JsonShape?> { ["items"] = ShortlistItemLine });

    public static JsonShape RunOverview { get; } = Shape(
        ["id", "jobPostingId", "status", "requestedCount", "totalCount", "assessedCount", "maxTurns", "maxBudgetUsd", "turns", "costUsd", "createdAt", "startedAt", "finishedAt", "error"],
        new Dictionary<string, JsonShape?> { ["assessments"] = AssessmentLine, ["proposal"] = ProposalLine });

    public static JsonShape AssessmentSummary { get; } = Shape(["screeningRunId", "score", "recommendation", "requiresHumanReview"]);

    public static JsonShape ApplicationLine { get; } = Shape(
        ["id", "referenceNumber", "cvName", "stage", "submittedAt", "flags", "hasAssessment"],
        new Dictionary<string, JsonShape?> { ["latestAssessment"] = AssessmentSummary });

    public static JsonShape AuditEntry { get; } = Shape(["actor", "action", "reason", "occurredAt"]);

    /// <summary>The application detail without its CV text.</summary>
    public static JsonShape ApplicationDetail { get; } = Shape(
        ["id", "jobPostingId", "referenceNumber", "cvName", "stage", "submittedAt", "flags", "rejectionReason", "hasAssessment"],
        new Dictionary<string, JsonShape?> { ["history"] = AuditEntry, ["assessment"] = AssessmentDetail },
        excluded: ["sanitizedText"]);

    private static JsonShape Shape(IReadOnlyList<string> leaves, IReadOnlyDictionary<string, JsonShape?>? nested = null, IReadOnlyList<string>? excluded = null)
    {
        var fields = leaves.ToDictionary(name => name, _ => (JsonShape?)null, StringComparer.Ordinal);
        foreach (var (name, shape) in nested ?? new Dictionary<string, JsonShape?>())
        {
            fields[name] = shape;
        }

        return new JsonShape(fields, new HashSet<string>(excluded ?? [], StringComparer.Ordinal));
    }
}
