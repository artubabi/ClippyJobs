using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using ClippyJobs.Common.Correlation;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ClippyJobs.Common.TokenExchange;

/// <summary>Trades a subject token for a token with the configured audience and scope (OAuth 2.0 Token Exchange, RFC 8693). No token and no secret is ever logged.</summary>
public sealed class TokenExchangeClient(
    HttpClient http,
    IOptions<TokenExchangeSettings> settings,
    ICorrelationIdAccessor correlation,
    TimeProvider clock,
    ILogger<TokenExchangeClient> logger)
{
    public const int MaxResponseBytes = 64 * 1024;

    private const string CorrelationHeader = "X-Correlation-Id";
    private const string AccessTokenType = "urn:ietf:params:oauth:token-type:access_token";

    /// <exception cref="TokenExchangeException">The identity provider gave no token.</exception>
    public async Task<ExchangedToken> ExchangeAsync(string subjectToken, CancellationToken cancellationToken)
    {
        var options = settings.Value;
        using var request = new HttpRequestMessage(HttpMethod.Post, options.TokenEndpoint)
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "urn:ietf:params:oauth:grant-type:token-exchange",
                ["client_id"] = options.ClientId,
                ["client_secret"] = options.ClientSecret,
                ["subject_token"] = subjectToken,
                ["subject_token_type"] = AccessTokenType,
                ["audience"] = options.Audience,
                ["scope"] = options.Scope,
            }),
        };
        if (correlation.CorrelationId is { Length: > 0 } correlationId)
        {
            request.Headers.Add(CorrelationHeader, correlationId);
        }

        // Taken before the call, so the token is never believed to live longer than it does
        var requestedAt = clock.GetUtcNow();
        try
        {
            using var response = await http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var refused = response.StatusCode == HttpStatusCode.BadRequest && await IsInvalidGrantAsync(response, cancellationToken);
                logger.LogWarning("The identity provider answered a token exchange with {StatusCode} (subject token refused: {SubjectRefused})", (int)response.StatusCode, refused);
                throw new TokenExchangeException(refused);
            }

            var body = await response.Content.ReadFromJsonAsync<TokenResponse>(cancellationToken);
            return body is { AccessToken.Length: > 0, ExpiresIn: > 0 }
                ? new ExchangedToken(body.AccessToken, requestedAt.AddSeconds(body.ExpiresIn))
                : throw new JsonException("The token response is incomplete.");
        }
        // Whatever the handlers of the host throw (time-out, open circuit), it means the same here. Only the caller's own cancellation passes.
        catch (Exception exception) when (exception is not TokenExchangeException && !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("The token exchange failed ({ExceptionType})", exception.GetType().Name);
            throw new TokenExchangeException(subjectRefused: false, exception);
        }
    }

    private static async Task<bool> IsInvalidGrantAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            return (await response.Content.ReadFromJsonAsync<ErrorResponse>(cancellationToken))?.Error == "invalid_grant";
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private sealed record TokenResponse(
        [property: JsonPropertyName("access_token")] string? AccessToken,
        [property: JsonPropertyName("expires_in")] int ExpiresIn);

    private sealed record ErrorResponse([property: JsonPropertyName("error")] string? Error);
}
