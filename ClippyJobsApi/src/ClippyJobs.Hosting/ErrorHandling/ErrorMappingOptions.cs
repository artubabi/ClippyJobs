namespace ClippyJobs.Hosting.ErrorHandling;

public sealed class ErrorMappingOptions
{
    private readonly List<Func<Exception, ErrorInfo?>> _mappings = [];

    public ErrorMappingOptions Map<TException>(Func<TException, ErrorInfo> map)
        where TException : Exception
    {
        _mappings.Add(exception => exception is TException typed ? map(typed) : null);
        return this;
    }

    internal ErrorInfo? Resolve(Exception exception) =>
        _mappings.Select(mapping => mapping(exception)).FirstOrDefault(info => info is not null);
}
