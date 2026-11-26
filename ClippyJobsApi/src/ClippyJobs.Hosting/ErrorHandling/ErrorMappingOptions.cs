namespace ClippyJobs.Hosting.ErrorHandling;

/// <summary>
/// Maps expected exception types to responses. Hosting does not reference the core domain (the IdP must not),
/// so each host registers the exceptions it throws, e.g. the API maps <c>FriendlyException</c>.
/// </summary>
public sealed class ErrorMappingOptions
{
    private readonly List<Func<Exception, ErrorInfo?>> _mappings = [];

    public ErrorMappingOptions Map<TException>(Func<TException, ErrorInfo> map)
        where TException : Exception
    {
        ArgumentNullException.ThrowIfNull(map);
        _mappings.Add(exception => exception is TException typed ? map(typed) : null);
        return this;
    }

    internal ErrorInfo? Resolve(Exception exception) =>
        _mappings.Select(mapping => mapping(exception)).FirstOrDefault(info => info is not null);
}
