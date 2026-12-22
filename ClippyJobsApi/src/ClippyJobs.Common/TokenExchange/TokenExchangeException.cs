namespace ClippyJobs.Common.TokenExchange;

/// <summary>The identity provider gave no token. <paramref name="subjectRefused"/>: it does not accept the subject token (expired, or no rule for it); otherwise the exchange itself failed.</summary>
public sealed class TokenExchangeException(bool subjectRefused, Exception? innerException = null)
    : Exception(subjectRefused ? "The identity provider refused the subject token." : "The token exchange failed.", innerException)
{
    public bool SubjectRefused { get; } = subjectRefused;
}
