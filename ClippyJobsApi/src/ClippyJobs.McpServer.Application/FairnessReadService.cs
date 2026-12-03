using ClippyJobs.McpServer.Domain.Api;
using ClippyJobs.McpServer.Domain.Fairness;
using ClippyJobs.McpServer.Domain.Tools;

namespace ClippyJobs.McpServer.Application;

public sealed class FairnessReadService(IApiReader api, IResponseProjector projector)
{
    public Task<ToolOutput> ListAuditsAsync(CancellationToken cancellationToken) =>
        api.GetAsync("list_fairness_audits", "fairness-audits", cancellationToken);

    public Task<ToolOutput> GetAuditAsync(Guid id, PairPage page, CancellationToken cancellationToken) =>
        api.GetAsync("get_fairness_audit", $"fairness-audits/{id}", cancellationToken, audit => projector.PagePairs(audit, page));
}
