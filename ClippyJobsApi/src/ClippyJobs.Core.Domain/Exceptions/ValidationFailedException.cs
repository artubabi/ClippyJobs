namespace ClippyJobs.Core.Domain.Exceptions;

/// <summary>Input validation failed (HTTP 400, code <c>validation_failed</c>) with per-field error codes.</summary>
public class ValidationFailedException(IReadOnlyDictionary<string, string[]> errors)
    : FriendlyException(ErrorCode, 400, errors)
{
    public const string ErrorCode = "validation_failed";
}
