namespace ClippyJobs.Common.Abstractions.Exceptions;

public class FriendlyException : Exception
{
    private static readonly IReadOnlyDictionary<string, string[]> NoErrors = new Dictionary<string, string[]>();

    public FriendlyException(string code, int statusCode = 422, IReadOnlyDictionary<string, string[]>? errors = null)
        : base(code)
    {
        Code = code;
        StatusCode = statusCode;
        Errors = errors ?? NoErrors;
    }

    public string Code { get; }

    public int StatusCode { get; }

    public IReadOnlyDictionary<string, string[]> Errors { get; }
}
