using ClippyJobs.Common.Abstractions;
using ClippyJobs.Core.Domain.Candidates;
using ClippyJobs.Common.Abstractions.Exceptions;

namespace ClippyJobs.Core.Application.Candidates;

public sealed record CvRegistrationResult(Guid CandidateId, string CvName, CvFlags Flags);

public class CvRegistrationService(
    ICandidateRepository repository,
    ICvTextExtractor extractor,
    ICvSanitizer sanitizer,
    IUnitOfWork unitOfWork,
    IClock clock)
{
    public async Task<CvRegistrationResult> RegisterAsync(string cvName, byte[] pdf, CancellationToken cancellationToken, bool auditOnly = false)
    {
        var name = CvName.Create(cvName);
        if (await repository.CvNameExistsAsync(name, cancellationToken))
        {
            throw new ConflictException(CvErrorCodes.NameTaken);
        }

        var extraction = extractor.Extract(pdf);
        var sanitization = sanitizer.Sanitize(extraction.Text);

        var document = CvDocument.Create(pdf, extraction.Text, extraction.Flags);
        document.AttachSanitized(sanitization.Text, sanitization.Flags);
        var candidate = Candidate.Register(name, document, clock, auditOnly);

        await repository.AddAsync(candidate, cancellationToken);
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (UniqueConstraintViolationException exception) when (exception.ConstraintName.Contains("CvName", StringComparison.Ordinal))
        {
            throw new ConflictException(CvErrorCodes.NameTaken);
        }

        return new CvRegistrationResult(candidate.Id, name.Value, document.Flags);
    }
}
