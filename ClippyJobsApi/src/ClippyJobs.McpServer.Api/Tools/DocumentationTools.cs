using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using ClippyJobs.McpServer.Application;
using ClippyJobs.McpServer.Domain;
using ClippyJobs.McpServer.Domain.Documentation;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace ClippyJobs.McpServer.Api.Tools;

[McpServerToolType]
public static class DocumentationTools
{
    [McpServerTool(Name = "search_docs", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Searches the ClippyJobs documentation (README, demo walkthrough and the arc42 architecture documentation) for sections that contain the words of the query, case-insensitively. Returns the best sections with path, heading, anchor and a short snippet; read one with read_doc.")]
    public static CallToolResult SearchDocs(
        DocumentationReadService documentation,
        [Description("Words to look for, for example \"daily budget\" or \"rate limit token bucket\". At most 200 characters.")][MaxLength(DocumentationLibrary.MaxQueryLength)] string query,
        [Description("How many sections to return, 1 to 10. Default 5.")][Range(1, DocumentationLibrary.MaxSearchResults)] int maxResults = 5) =>
        documentation.Search(query, maxResults).ToResult();

    [McpServerTool(Name = "read_doc", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Reads one bundled document or one of its sections (with its subsections). A text that is too long is cut at a line and lists its subsections, so a narrower section can be read next.")]
    public static CallToolResult ReadDoc(
        DocumentationReadService documentation,
        [Description("Path of the document as returned by search_docs, for example \"docs/arc42/08-crosscutting-concepts.md\" or \"README.md\". A link target with an anchor (\"08-crosscutting-concepts.md#87-error-handling\") works too.")][MaxLength(DocumentationReadService.MaxPathLength)] string path,
        [Description("Optional section: its heading (\"8.7 Error Handling\"), its number (\"8.7\") or its anchor (\"87-error-handling\"). Leave empty for the whole document.")][MaxLength(DocumentationReadService.MaxPathLength)] string? section = null) =>
        documentation.Read(path, section).ToResult();

    [McpServerTool(Name = "explain_error_code", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Explains an error code of ClippyJobs (for example \"screening.daily_budget_exceeded\") from the error tables of the arc42 documentation: HTTP status, when it happens and where it is documented.")]
    public static CallToolResult ExplainErrorCode(
        DocumentationReadService documentation,
        [Description("The error code, as in the code field of an error response, for example \"pipeline.transition_not_allowed\".")][MaxLength(ErrorCodeSyntax.MaxLength)] string code) =>
        documentation.ExplainErrorCode(code).ToResult();
}
