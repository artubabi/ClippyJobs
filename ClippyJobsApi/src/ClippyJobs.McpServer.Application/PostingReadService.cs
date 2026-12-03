using ClippyJobs.McpServer.Domain.Tools;

namespace ClippyJobs.McpServer.Application;

public sealed class PostingReadService(ApiReader api)
{
    public Task<ToolOutput> ListAsync(CancellationToken cancellationToken) =>
        api.GetAsync("list_postings", "job-postings", cancellationToken);

    public Task<ToolOutput> GetAsync(Guid id, CancellationToken cancellationToken) =>
        api.GetAsync("get_posting", $"job-postings/{id}", cancellationToken);
}
