using System.ComponentModel;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace ClippyJobs.McpServer.Tools;

[McpServerToolType]
public static class PostingTools
{
    [McpServerTool(Name = "list_postings", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Lists the job postings of the recruiter panel, newest first: id, title, status (Draft, Published, Closed), dates and requirement count.")]
    public static Task<CallToolResult> ListPostingsAsync(ApiTool api, CancellationToken cancellationToken) =>
        api.GetAsync("list_postings", "job-postings", cancellationToken);

    [McpServerTool(Name = "get_posting", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Reads one job posting with its description and its ordered requirements (description, kind Mandatory or NiceToHave, weight 1 to 5).")]
    public static Task<CallToolResult> GetPostingAsync(
        ApiTool api,
        [Description("Id of the job posting (a GUID from list_postings).")] Guid id,
        CancellationToken cancellationToken) =>
        api.GetAsync("get_posting", $"job-postings/{id}", cancellationToken);
}
