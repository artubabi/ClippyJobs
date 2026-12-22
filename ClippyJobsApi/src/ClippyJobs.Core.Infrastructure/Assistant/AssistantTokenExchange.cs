using ClippyJobs.Common.TokenExchange;
using ClippyJobs.Core.Domain.Assistant;

namespace ClippyJobs.Core.Infrastructure.Assistant;

public class AssistantTokenExchange(TokenExchangeClient client) : IAssistantTokenExchange
{
    public async Task<string> ForMcpServerAsync(string recruiterToken, CancellationToken cancellationToken)
    {
        try
        {
            return (await client.ExchangeAsync(recruiterToken, cancellationToken)).AccessToken;
        }
        catch (TokenExchangeException exception)
        {
            throw new AssistantFailedException(AssistantFailure.TokenExchangeFailed, exception);
        }
    }
}
