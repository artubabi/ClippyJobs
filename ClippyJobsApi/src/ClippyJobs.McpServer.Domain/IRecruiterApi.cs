namespace ClippyJobs.McpServer.Domain;

public interface IRecruiterApi
{
    Task<ApiResponse> GetAsync(string relativePath, CancellationToken cancellationToken);
}
