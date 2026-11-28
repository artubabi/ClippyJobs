using ClippyJobs.Common.Abstractions;
using ClippyJobs.Common.Abstractions.Exceptions;

namespace ClippyJobs.Core.Domain.Candidates;

public class CvDocument : Entity<Guid>
{
    private CvDocument()
        : base(Guid.Empty)
    {
        OriginalPdf = [];
        ExtractedText = string.Empty;
    }

    private CvDocument(byte[] originalPdf, string extractedText, CvFlags flags)
        : base(Guid.NewGuid())
    {
        OriginalPdf = [.. originalPdf];
        ExtractedText = extractedText;
        Flags = flags;
    }

    public Guid CandidateId { get; private set; }

    public byte[] OriginalPdf { get; private set; }

    public string ExtractedText { get; private set; }

    public string? SanitizedText { get; private set; }

    public CvFlags Flags { get; private set; }

    public bool IsSuspicious => Flags != CvFlags.None;

    public static CvDocument Create(byte[] originalPdf, string extractedText, CvFlags extractionFlags) =>
        new(originalPdf, extractedText, extractionFlags);

    public void AttachSanitized(string sanitizedText, CvFlags sanitizationFlags)
    {
        if (SanitizedText is not null)
        {
            throw new ConflictException(CvErrorCodes.AlreadySanitised);
        }

        SanitizedText = sanitizedText;
        Flags |= sanitizationFlags;
    }

    internal void AssignTo(Guid candidateId) => CandidateId = candidateId;
}
