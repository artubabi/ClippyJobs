using ClippyJobs.Common.Abstractions;
using ClippyJobs.Common.Abstractions.Exceptions;

namespace ClippyJobs.Core.Domain.Candidates;

public class Candidate : Entity<Guid>, IAggregateRoot
{
    private Candidate()
        : base(Guid.Empty)
    {
        CvName = CvName.Create("unset");
        CvDocument = null!;
    }

    private Candidate(CvName cvName, CvDocument cvDocument, DateTimeOffset registeredAt, bool isAuditOnly)
        : base(Guid.NewGuid())
    {
        CvName = cvName;
        IsAuditOnly = isAuditOnly;
        CvDocument = cvDocument;
        RegisteredAt = registeredAt;
        cvDocument.AssignTo(Id);
    }

    public CvName CvName { get; private set; }

    public bool IsSynthetic { get; private set; } = true;

    /// <summary>A CV that exists only for a fairness audit. It is neither listed publicly nor accepted for a recruitment application (arc42 8.10).</summary>
    public bool IsAuditOnly { get; private set; }

    public DateTimeOffset RegisteredAt { get; private set; }

    public CvDocument CvDocument { get; private set; }

    public static Candidate Register(CvName cvName, CvDocument cvDocument, IClock clock, bool isAuditOnly = false) =>
        cvDocument.SanitizedText is null
            ? throw new FriendlyException(CvErrorCodes.NotSanitised)
            : new Candidate(cvName, cvDocument, clock.UtcNow, isAuditOnly);
}
