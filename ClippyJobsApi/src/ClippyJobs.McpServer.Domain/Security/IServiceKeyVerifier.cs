namespace ClippyJobs.McpServer.Domain.Security;

public interface IServiceKeyVerifier
{
    bool Matches(string? candidate);
}
