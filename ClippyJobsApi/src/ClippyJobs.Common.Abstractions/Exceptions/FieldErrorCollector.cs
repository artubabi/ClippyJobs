namespace ClippyJobs.Common.Abstractions.Exceptions;

public sealed class FieldErrorCollector
{
    private readonly Dictionary<string, List<string>> _errors = [];

    public bool Any => _errors.Count > 0;

    public void Add(string field, string code)
    {
        if (!_errors.TryGetValue(field, out var codes))
        {
            codes = [];
            _errors[field] = codes;
        }

        if (!codes.Contains(code))
        {
            codes.Add(code);
        }
    }

    public void ThrowIfAny(string code, int statusCode = 422)
    {
        if (Any)
        {
            throw new FriendlyException(code, statusCode, _errors.ToDictionary(pair => pair.Key, pair => pair.Value.ToArray()));
        }
    }
}
