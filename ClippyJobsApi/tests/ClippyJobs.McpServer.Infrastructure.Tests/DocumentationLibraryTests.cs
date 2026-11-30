using ClippyJobs.McpServer.Infrastructure.Documentation;

namespace ClippyJobs.McpServer.Infrastructure.Tests;

public class DocumentationLibraryTests
{
    [Fact]
    public void A_term_in_a_heading_ranks_above_the_same_term_in_running_text()
    {
        var library = new DocumentationLibrary(
        [
            MarkdownDocument.Parse("a.md", "# A\n\n## Other\n\nThe budget is mentioned here once.\n"),
            MarkdownDocument.Parse("b.md", "# B\n\n## Budget rules\n\nWhat counts.\n"),
        ]);

        var hits = library.Search("BUDGET", 5);

        Assert.Equal(["Budget rules", "Other"], hits.Select(hit => hit.Heading));
        Assert.Equal("b.md", hits[0].Path);
    }

    [Fact]
    public void Sections_with_all_terms_rank_first_and_code_blocks_are_not_headings()
    {
        var library = new DocumentationLibrary(
        [
            MarkdownDocument.Parse("a.md", "# A\n\n## One\n\nrate rate rate\n\n```\n# not a heading\n```\n\n## Two\n\nrate limit\n"),
        ]);

        var hits = library.Search("rate limit", 5);

        Assert.Equal(["Two", "One"], hits.Select(hit => hit.Heading));
        Assert.DoesNotContain(library.Find("a.md")!.Sections, section => section.Heading == "not a heading");
    }

    [Fact]
    public void A_snippet_shows_the_text_around_the_match()
    {
        var text = string.Join(' ', Enumerable.Repeat("filler", 100)) + " the needle is here " + string.Join(' ', Enumerable.Repeat("tail", 100));
        var library = new DocumentationLibrary([MarkdownDocument.Parse("a.md", $"# A\n\n## Section\n\n{text}\n")]);

        var hit = Assert.Single(library.Search("needle", 5));

        Assert.Contains("the needle is here", hit.Snippet, StringComparison.Ordinal);
        Assert.StartsWith("…", hit.Snippet, StringComparison.Ordinal);
        Assert.EndsWith("…", hit.Snippet, StringComparison.Ordinal);
        Assert.True(hit.Snippet.Length <= 242);
    }
}
