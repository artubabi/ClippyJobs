namespace ClippyJobs.McpServer.Domain.Documentation;

/// <summary>The bundled documentation. Paths are only ever looked up in this set, never resolved on the file system (arc42 5.7).</summary>
public interface IDocumentationIndex
{
    public const int MaxQueryLength = 200;
    public const int MaxSearchResults = 10;
    public const int MaxPathLength = 300;

    bool CanSearch(string query);

    IReadOnlyList<SearchHit> Search(string query, int maxResults);

    DocumentRead Read(string path, string? section, ExcerptBudget budget);

    ErrorCodeExplanation Explain(string errorCode);
}
