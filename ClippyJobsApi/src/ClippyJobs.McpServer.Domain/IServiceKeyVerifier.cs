namespace ClippyJobs.McpServer.Domain;

public interface IServiceKeyVerifier
{
    bool Matches(string? candidate);
}
