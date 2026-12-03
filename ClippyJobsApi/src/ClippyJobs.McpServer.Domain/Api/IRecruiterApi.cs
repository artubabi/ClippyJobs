namespace ClippyJobs.McpServer.Domain.Api;

public interface IRecruiterApi
{
    Task<ApiResponse> GetAsync(string relativePath, CancellationToken cancellationToken);
}
