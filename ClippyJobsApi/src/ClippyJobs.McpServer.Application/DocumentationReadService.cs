using System.Text.Json.Nodes;
using ClippyJobs.McpServer.Domain;
using ClippyJobs.McpServer.Domain.Documentation;
using Microsoft.Extensions.Options;

namespace ClippyJobs.McpServer.Application;

public sealed class DocumentationReadService(DocumentationLibrary library, ToolOutputFactory results, IOptions<ToolLimits> limits)
{
    public const int MaxPathLength = 300;

    private const int EnvelopeReserve = 2000;
    private const int MinExcerptCharacters = 1000;

    public ToolOutput Search(string query, int maxResults)
    {
        const string tool = "search_docs";
        if (query.Length > DocumentationLibrary.MaxQueryLength || DocumentationLibrary.Terms(query).Count == 0)
        {
            return ToolOutputFactory.Error(tool, "invalid_arguments", "The query needs at least one word of two or more letters and at most 200 characters.");
        }

        var hits = library.Search(query, maxResults);
        var items = new JsonArray([.. hits.Select(hit => (JsonNode)new JsonObject
        {
            ["path"] = hit.Path,
            ["heading"] = hit.Heading,
            ["anchor"] = hit.Anchor,
            ["snippet"] = hit.Snippet,
        })]);
        return results.Data(tool, new JsonObject { ["query"] = query, ["results"] = items }, ToolOutputFactory.DocumentationNotice);
    }

    public ToolOutput Read(string path, string? section)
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
            return ToolOutputFactory.Error(tool, "docs.unknown_path", $"No bundled document has this path. Available: {string.Join(", ", library.Paths)}.");
        }

        MarkdownSection? found = null;
        if (!string.IsNullOrWhiteSpace(section))
        {
            found = document.FindSection(section);
            if (found is null)
            {
                return ToolOutputFactory.Error(tool, "docs.unknown_section", $"{document.Path} has no such section. Its sections: {string.Join(" | ", document.Sections.Select(candidate => candidate.Heading))}.");
            }
        }

        // JSON escaping makes the result longer than the text, so a text that still does not fit is cut shorter.
        var budget = limits.Value.MaxResultCharacters - EnvelopeReserve;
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
                ToolOutputFactory.DocumentationNotice);
            if (!result.IsError || budget <= MinExcerptCharacters)
            {
                return result;
            }

            budget = Math.Max(MinExcerptCharacters, budget * 3 / 4);
        }
    }

    public ToolOutput ExplainErrorCode(string code)
    {
        const string tool = "explain_error_code";
        var trimmed = code.Trim();
        if (!ErrorCodeSyntax.IsValid(trimmed))
        {
            return ToolOutputFactory.Error(tool, "invalid_arguments", "An error code consists of lower-case letters, digits, underscores and dots, for example \"job_posting.not_found\".");
        }

        var entries = library.ErrorCodeEntries(trimmed);
        var mentions = entries.Count == 0 ? library.ErrorCodeMentions(trimmed) : [];
        if (entries.Count == 0 && mentions.Count == 0)
        {
            return ToolOutputFactory.Error(tool, "docs.unknown_error_code", "The documentation does not list this error code. search_docs may find related text.");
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
            ToolOutputFactory.DocumentationNotice);
    }
}
