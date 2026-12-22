namespace ClippyJobs.Common.TokenExchange;

public sealed record ExchangedToken(string AccessToken, DateTimeOffset ExpiresAt)
{
    /// <summary>Replaces the generated text, which would print the token.</summary>
    public override string ToString() => $"{nameof(ExchangedToken)} {{ {nameof(ExpiresAt)} = {ExpiresAt:O} }}";
}
