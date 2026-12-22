using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Nodes;
using ClippyJobs.Common.Correlation;
using ClippyJobs.McpServer.Domain.Api;
using ClippyJobs.McpServer.Domain.Documentation;
using ClippyJobs.McpServer.Domain.Security;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Polly.CircuitBreaker;
using Polly.Timeout;

namespace ClippyJobs.McpServer.Infrastructure.Api;

/// <summary>
/// Typed client of the ClippyJobs API. It has <see cref="GetAsync"/> only, sends the exchanged token of the recruiter (never the one of the request) and the correlation id
/// and reads at most <see cref="ApiClientSettings.MaxApiResponseBytes"/> of an answer (arc42 5.7).
/// </summary>
public sealed class ClippyJobsApiClient(
    HttpClient httpClient,
    IRecruiterTokenSource token,
    IApiTokenExchange exchange,
    ICorrelationIdAccessor correlation,
    IOptions<ApiClientSettings> settings,
    ILogger<ClippyJobsApiClient> logger) : IRecruiterApi
{
    private const string CorrelationHeader = "X-Correlation-Id";
    private const int MaxErrorBodyBytes = 16 * 1024;

    public async Task<ApiResponse> GetAsync(string relativePath, CancellationToken cancellationToken)
    {
        string apiToken;
        try
        {
            apiToken = await exchange.ForApiAsync(token.Token, cancellationToken);
        }
        catch (ApiTokenExchangeException exception)
        {
            return exception.SubjectRefused ? ApiResponse.Unauthenticated : ApiResponse.Unavailable;
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, relativePath);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiToken);
        if (correlation.CorrelationId is { } correlationId)
        {
            request.Headers.Add(CorrelationHeader, correlationId);
        }

        try
        {
            using var response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            logger.LogDebug("API GET {Path} answered {StatusCode}", relativePath, (int)response.StatusCode);
            if (!response.IsSuccessStatusCode)
            {
                var errorBody = await ReadLimitedAsync(response.Content, MaxErrorBodyBytes, cancellationToken);
                return new ApiResponse(ApiOutcome.Failed, response.StatusCode, null, ErrorCodeOf(errorBody));
            }

            var body = await ReadLimitedAsync(response.Content, settings.Value.MaxApiResponseBytes, cancellationToken);
            return body is null
                ? new ApiResponse(ApiOutcome.TooLarge, response.StatusCode, null, null)
                : new ApiResponse(ApiOutcome.Success, response.StatusCode, ParseJson(body), null);
        }
        catch (Exception exception) when (IsUnavailable(exception, cancellationToken))
        {
            logger.LogWarning("The API could not be reached ({ExceptionType})", exception.GetType().Name);
            return ApiResponse.Unavailable;
        }
    }

    private static bool IsUnavailable(Exception exception, CancellationToken cancellationToken) =>
        exception is HttpRequestException or TimeoutRejectedException or BrokenCircuitException or JsonException
        || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested);

    // The text is checked here, so an answer that is not JSON is "unavailable" and the readers behind the port can rely on valid JSON.
    private static RawJson ParseJson(byte[] body)
    {
        using var _ = JsonDocument.Parse(body);
        return new RawJson(Encoding.UTF8.GetString(body));
    }

    private static async Task<byte[]?> ReadLimitedAsync(HttpContent content, int maxBytes, CancellationToken cancellationToken)
    {
        if (content.Headers.ContentLength > maxBytes)
        {
            return null;
        }

        await using var stream = await content.ReadAsStreamAsync(cancellationToken);
        using var buffer = new MemoryStream();
        var chunk = new byte[16 * 1024];
        int read;
        while ((read = await stream.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + read > maxBytes)
            {
                return null;
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }

    private static string? ErrorCodeOf(byte[]? body)
    {
        if (body is not { Length: > 0 })
        {
            return null;
        }

        try
        {
            var code = JsonNode.Parse(body)?["code"]?.GetValue<string>();
            return code is not null && ErrorCodeSyntax.IsValid(code) ? code : null;
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }
}
