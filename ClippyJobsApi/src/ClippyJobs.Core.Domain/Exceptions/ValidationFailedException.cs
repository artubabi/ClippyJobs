namespace ClippyJobs.Core.Domain.Exceptions;

public class ValidationFailedException(IReadOnlyDictionary<string, string[]> errors)
    : FriendlyException(ErrorCode, 400, errors)
{
    public const string ErrorCode = "validation_failed";
}
