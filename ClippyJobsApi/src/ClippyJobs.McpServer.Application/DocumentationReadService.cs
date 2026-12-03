using ClippyJobs.McpServer.Domain.Documentation;
using ClippyJobs.McpServer.Domain.Tools;
using Microsoft.Extensions.Options;

namespace ClippyJobs.McpServer.Application;

public sealed class DocumentationReadService(IDocumentationIndex index, IToolResultWriter writer, IOptions<ToolLimits> limits)
{
    public ToolOutput Search(string query, int maxResults = 5)
    {
        const string tool = "search_docs";
        return query.Length > IDocumentationIndex.MaxQueryLength || !index.CanSearch(query)
            ? writer.Failure(tool, ToolError.InvalidSearchQuery)
            : writer.Data(tool, new DocumentSearchResult(query, index.Search(query, maxResults)), ToolNotices.Documentation);
    }

    public ToolOutput Read(string path, string? section = null)
    {
        const string tool = "read_doc";
        var budget = ExcerptBudget.For(limits.Value.MaxResultCharacters);
        while (true)
        {
            var read = index.Read(path, section, budget);
            if (read.Outcome == DocumentReadOutcome.UnknownDocument)
            {
                return writer.Failure(tool, ToolError.UnknownDocument(read.Choices));
            }

            if (read.Outcome == DocumentReadOutcome.UnknownSection)
            {
                return writer.Failure(tool, ToolError.UnknownSection(read.Document!, read.Choices));
            }

            var output = writer.Data(tool, read.Excerpt!, ToolNotices.Documentation);
            if (!output.IsError || !budget.CanShrink)
            {
                return output;
            }

            budget = budget.Shrink();
        }
    }

    public ToolOutput ExplainErrorCode(string code)
    {
        const string tool = "explain_error_code";
        var trimmed = code.Trim();
        if (!ErrorCodeSyntax.IsValid(trimmed))
        {
            return writer.Failure(tool, ToolError.InvalidErrorCode);
        }

        var explanation = index.Explain(trimmed);
        return explanation.Entries.Count == 0 && explanation.Mentions.Count == 0
            ? writer.Failure(tool, ToolError.UnknownErrorCode)
            : writer.Data(tool, explanation, ToolNotices.Documentation);
    }
}
