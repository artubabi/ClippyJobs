using ClippyJobs.Common.Abstractions.Exceptions;

namespace ClippyJobs.Core.Domain.Jobs;

internal sealed class FieldErrors
{
    private const string RequiredCode = "required";
    private const string TooLongCode = "too_long";
    private const string OutOfRangeCode = "out_of_range";

    private readonly Dictionary<string, string[]> _errors = [];

    public string Text(string field, string value, int maxLength)
    {
        var trimmed = value.Trim();
        if (trimmed.Length == 0)
        {
            _errors[field] = [RequiredCode];
        }
        else if (trimmed.Length > maxLength)
        {
            _errors[field] = [TooLongCode];
        }

        return trimmed;
    }

    public void OutOfRange(string field) => _errors[field] = [OutOfRangeCode];

    public void ThrowIfAny()
    {
        if (_errors.Count > 0)
        {
            throw new ValidationFailedException(_errors);
        }
    }
}
