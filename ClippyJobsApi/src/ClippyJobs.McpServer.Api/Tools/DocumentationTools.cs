using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Nodes;
using ClippyJobs.McpServer.Documentation;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace ClippyJobs.McpServer.Tools;

[McpServerToolType]
public static class DocumentationTools
{
    private const int EnvelopeReserve = 2000;
    private const int MaxPathLength = 300;
    private const int MinExcerptCharacters = 1000;

    [McpServerTool(Name = "search_docs", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Searches the ClippyJobs documentation (README, demo walkthrough and the arc42 architecture documentation) for sections that contain the words of the query, case-insensitively. Returns the best sections with path, heading, anchor and a short snippet; read one with read_doc.")]
    public static CallToolResult SearchDocs(
        DocumentationLibrary library,
        ToolResults results,
        [Description("Words to look for, for example \"daily budget\" or \"rate limit token bucket\". At most 200 characters.")][MaxLength(DocumentationLibrary.MaxQueryLength)] string query,
        [Description("How many sections to return, 1 to 10. Default 5.")][Range(1, DocumentationLibrary.MaxSearchResults)] int maxResults = 5)
    {
        const string tool = "search_docs";
        if (query.Length > DocumentationLibrary.MaxQueryLength || DocumentationLibrary.Terms(query).Count == 0)
        {
            return results.Error(tool, "invalid_arguments", "The query needs at least one word of two or more letters and at most 200 characters.");
        }

        var hits = library.Search(query, maxResults);
        var items = new JsonArray([.. hits.Select(hit => (JsonNode)new JsonObject
        {
            ["path"] = hit.Path,
            ["heading"] = hit.Heading,
            ["anchor"] = hit.Anchor,
            ["snippet"] = hit.Snippet,
        })]);
        return results.Data(tool, new JsonObject { ["query"] = query, ["results"] = items }, ToolResults.DocumentationNotice);
    }

    [McpServerTool(Name = "read_doc", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Reads one bundled document or one of its sections (with its subsections). A text that is too long is cut at a line and lists its subsections, so a narrower section can be read next.")]
    public static CallToolResult ReadDoc(
        DocumentationLibrary library,
        ToolResults results,
        IOptions<McpServerSettings> settings,
        [Description("Path of the document as returned by search_docs, for example \"docs/arc42/08-crosscutting-concepts.md\" or \"README.md\". A link target with an anchor (\"08-crosscutting-concepts.md#87-error-handling\") works too.")][MaxLength(MaxPathLength)] string path,
        [Description("Optional section: its heading (\"8.7 Error Handling\"), its number (\"8.7\") or its anchor (\"87-error-handling\"). Leave empty for the whole document.")][MaxLength(MaxPathLength)] string? section = null)
    {
        const string tool = "read_doc";
        var anchorIndex = path.IndexOf('#', StringComparison.Ordinal);
        if (anchorIndex >= 0)
        {
            section ??= path[(anchorIndex + 1)..];
            path = path[..anchorIndex];
        }

        var document = library.Find(path);
        if (document is null)
        {
            return results.Error(tool, "docs.unknown_path", $"No bundled document has this path. Available: {string.Join(", ", library.Paths)}.");
        }

        MarkdownSection? found = null;
        if (!string.IsNullOrWhiteSpace(section))
        {
            found = document.FindSection(section);
            if (found is null)
            {
                return results.Error(tool, "docs.unknown_section", $"{document.Path} has no such section. Its sections: {string.Join(" | ", document.Sections.Select(candidate => candidate.Heading))}.");
            }
        }

        // JSON escaping makes the result longer than the text, so a text that still does not fit is cut shorter.
        var budget = settings.Value.MaxResultCharacters - EnvelopeReserve;
        while (true)
        {
            var excerpt = DocumentationLibrary.Excerpt(document, found, budget);
            var result = results.Data(
                tool,
                new JsonObject
                {
                    ["path"] = excerpt.Path,
                    ["section"] = excerpt.Heading,
                    ["truncated"] = excerpt.Truncated,
                    ["subsections"] = new JsonArray([.. excerpt.Subsections.Select(heading => (JsonNode)heading)]),
                    ["text"] = excerpt.Text,
                },
                ToolResults.DocumentationNotice);
            if (result.IsError != true || budget <= MinExcerptCharacters)
            {
                return result;
            }

            budget = Math.Max(MinExcerptCharacters, budget * 3 / 4);
        }
    }

    [McpServerTool(Name = "explain_error_code", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Explains an error code of ClippyJobs (for example \"screening.daily_budget_exceeded\") from the error tables of the arc42 documentation: HTTP status, when it happens and where it is documented.")]
    public static CallToolResult ExplainErrorCode(
        DocumentationLibrary library,
        ToolResults results,
        [Description("The error code, as in the code field of an error response, for example \"pipeline.transition_not_allowed\".")][MaxLength(ErrorCodeSyntax.MaxLength)] string code)
    {
        const string tool = "explain_error_code";
        var trimmed = code.Trim();
        if (!ErrorCodeSyntax.IsValid(trimmed))
        {
            return results.Error(tool, "invalid_arguments", "An error code consists of lower-case letters, digits, underscores and dots, for example \"job_posting.not_found\".");
        }

        var entries = library.ErrorCodeEntries(trimmed);
        var mentions = entries.Count == 0 ? library.ErrorCodeMentions(trimmed) : [];
        if (entries.Count == 0 && mentions.Count == 0)
        {
            return results.Error(tool, "docs.unknown_error_code", "The documentation does not list this error code. search_docs may find related text.");
        }

        return results.Data(
            tool,
            new JsonObject
            {
                ["code"] = trimmed,
                ["entries"] = new JsonArray([.. entries.Select(entry => (JsonNode)new JsonObject
                {
                    ["status"] = entry.Status,
                    ["description"] = entry.Description,
                    ["path"] = entry.Path,
                    ["section"] = entry.Section,
                    ["anchor"] = entry.Anchor,
                })]),
                ["mentions"] = new JsonArray([.. mentions.Select(mention => (JsonNode)new JsonObject
                {
                    ["snippet"] = mention.Snippet,
                    ["path"] = mention.Path,
                    ["section"] = mention.Section,
                    ["anchor"] = mention.Anchor,
                })]),
            },
            ToolResults.DocumentationNotice);
    }
}
