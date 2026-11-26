namespace ClippyJobs.Core.Domain.Candidates;

public interface ICvSanitizer
{
    SanitizationResult Sanitize(string text);
}
