namespace ClippyJobs.McpServer.Domain.Documentation;

// The properties are the fields of the tool results, in their order.

public sealed record SearchHit(string Path, string Heading, string Anchor, string Snippet);

public sealed record DocumentSearchResult(string Query, IReadOnlyList<SearchHit> Results);

public sealed record DocumentExcerpt(string Path, string? Section, bool Truncated, IReadOnlyList<string> Subsections, string Text);

public sealed record ErrorCodeEntry(string? Status, string Description, string Path, string Section, string Anchor);

public sealed record ErrorCodeMention(string Snippet, string Path, string Section, string Anchor);

public sealed record ErrorCodeExplanation(string Code, IReadOnlyList<ErrorCodeEntry> Entries, IReadOnlyList<ErrorCodeMention> Mentions);

public enum DocumentReadOutcome
{
    Found,
    UnknownDocument,
    UnknownSection,
}

/// <summary>The answer to a read: the excerpt, or what a client can choose from instead (the documents, or the sections of the document).</summary>
public sealed record DocumentRead(DocumentReadOutcome Outcome, DocumentExcerpt? Excerpt, string? Document, IReadOnlyList<string> Choices);
