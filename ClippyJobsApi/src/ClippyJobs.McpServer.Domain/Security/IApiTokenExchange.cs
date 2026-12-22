namespace ClippyJobs.McpServer.Domain.Security;

public interface IApiTokenExchange
{
    /// <summary>Trades the validated token of the current request for a very short-lived one that the API accepts for reading (ADR-019).</summary>
    /// <exception cref="ApiTokenExchangeException">The identity provider gave no token.</exception>
    Task<string> ForApiAsync(string subjectToken, CancellationToken cancellationToken);
}

/// <summary><paramref name="subjectRefused"/>: the identity provider does not accept the token of the request (any more); otherwise the exchange itself failed.</summary>
public sealed class ApiTokenExchangeException(bool subjectRefused, Exception? innerException = null)
    : Exception(subjectRefused ? "The token of the request was refused." : "The token exchange failed.", innerException)
{
    public bool SubjectRefused { get; } = subjectRefused;
}
