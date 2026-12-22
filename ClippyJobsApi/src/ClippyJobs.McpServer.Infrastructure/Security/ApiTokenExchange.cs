using ClippyJobs.Common.TokenExchange;
using ClippyJobs.McpServer.Domain.Security;

namespace ClippyJobs.McpServer.Infrastructure.Security;

public sealed class ApiTokenExchange(TokenExchangeClient client, ExchangedTokenCache cache) : IApiTokenExchange
{
    public async Task<string> ForApiAsync(string subjectToken, CancellationToken cancellationToken)
    {
        try
        {
            // The exchange may serve several requests, so the caller that started it cannot cancel it. The client's total time-out ends it.
            var token = await cache.GetAsync(subjectToken, () => client.ExchangeAsync(subjectToken, CancellationToken.None)).WaitAsync(cancellationToken);
            return token.AccessToken;
        }
        catch (TokenExchangeException exception)
        {
            throw new ApiTokenExchangeException(exception.SubjectRefused, exception);
        }
    }
}
