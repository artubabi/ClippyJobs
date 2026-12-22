namespace ClippyJobs.Core.Domain.Assistant;

public interface IAssistantTokenExchange
{
    /// <summary>Trades the recruiter's token for a short-lived one that only the MCP server accepts and that can only read (ADR-019).</summary>
    /// <exception cref="AssistantFailedException">The identity provider gave no token.</exception>
    Task<string> ForMcpServerAsync(string recruiterToken, CancellationToken cancellationToken);
}
