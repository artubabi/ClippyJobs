using ClippyJobs.Core.Domain.Abstractions;
using ClippyJobs.Core.Domain.Exceptions;

namespace ClippyJobs.Core.Domain.Candidates;

public class Candidate : Entity<Guid>, IAggregateRoot
{
    private Candidate()
        : base(Guid.Empty)
    {
        CvName = CvName.Create("unset");
        CvDocument = null!;
    }

    private Candidate(CvName cvName, CvDocument cvDocument, DateTimeOffset registeredAt)
        : base(Guid.NewGuid())
    {
        CvName = cvName;
        CvDocument = cvDocument;
        RegisteredAt = registeredAt;
        cvDocument.AssignTo(Id);
    }

    public CvName CvName { get; private set; }

    public bool IsSynthetic { get; private set; } = true;

    public DateTimeOffset RegisteredAt { get; private set; }

    public CvDocument CvDocument { get; private set; }

    public static Candidate Register(CvName cvName, CvDocument cvDocument, IClock clock) =>
        cvDocument.SanitizedText is null
            ? throw new FriendlyException(CvErrorCodes.NotSanitised)
            : new Candidate(cvName, cvDocument, clock.UtcNow);
}
