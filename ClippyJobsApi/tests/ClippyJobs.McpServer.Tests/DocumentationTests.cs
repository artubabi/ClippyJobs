using System.Text.Json;
using ClippyJobs.McpServer.Documentation;
using ClippyJobs.McpServer.Tools;
using Microsoft.Extensions.Configuration;

namespace ClippyJobs.McpServer.Tests;

/// <summary>The documentation tools over the bundle that the build copies next to the server (the same files as in the image).</summary>
public class DocumentationTests
{
    private static readonly DocumentationLibrary Library = DocumentationLibrary.Load(McpEndpoint.DocumentationRoot(new ConfigurationBuilder().Build()));

    private readonly ToolHarness _harness = new();

    private static IReadOnlyList<JsonElement> Results(JsonElement data) => [.. data.GetProperty("results").EnumerateArray()];

    [Fact]
    public void The_bundle_holds_the_readme_the_demo_and_arc42_only()
    {
        Assert.Contains("README.md", Library.Paths);
        Assert.Contains("docs/demo.md", Library.Paths);
        Assert.Contains("docs/arc42/08-crosscutting-concepts.md", Library.Paths);
        Assert.Contains(Library.Paths, path => path.StartsWith("docs/arc42/adr/ADR-", StringComparison.Ordinal));
        Assert.All(Library.Paths, path => Assert.True(path is "README.md" or "docs/demo.md" || path.StartsWith("docs/arc42/", StringComparison.Ordinal), path));
    }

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

    [Fact]
    public void Search_docs_finds_the_error_handling_section_of_arc42()
    {
        var result = DocumentationTools.SearchDocs(Library, _harness.Results, "error handling", 3);

        var first = Results(ToolHarness.Data(result))[0];
        Assert.Equal("docs/arc42/08-crosscutting-concepts.md", first.GetProperty("path").GetString());
        Assert.Equal("8.7 Error Handling", first.GetProperty("heading").GetString());
        Assert.Equal("87-error-handling", first.GetProperty("anchor").GetString());
        Assert.Contains(ToolResults.DocumentationNotice, ToolHarness.Text(result), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ! ? ")]
    [InlineData("a")]
    public void A_query_without_a_word_is_invalid(string query)
    {
        var error = ToolHarness.Error(DocumentationTools.SearchDocs(Library, _harness.Results, query));

        Assert.Equal("invalid_arguments", error.GetProperty("code").GetString());
    }

    [Fact]
    public void A_search_returns_at_most_ten_results()
    {
        var data = ToolHarness.Data(DocumentationTools.SearchDocs(Library, _harness.Results, "the", 50));

        Assert.Equal(10, Results(data).Count);
    }

    [Theory]
    [InlineData("docs/arc42/08-crosscutting-concepts.md", "8.7", "8.7 Error Handling")]
    [InlineData("docs/arc42/08-crosscutting-concepts.md", "8.7 error handling", "8.7 Error Handling")]
    [InlineData("docs/arc42/08-crosscutting-concepts.md", "87-error-handling", "8.7 Error Handling")]
    [InlineData("08-crosscutting-concepts.md#844-budget-loop-and-rate-limits", null, "8.4.4 Budget, Loop and Rate Limits")]
    [InlineData("./README.md", "Running the tests", "Running the tests")]
    public void Read_doc_returns_one_section_by_heading_number_or_anchor(string path, string? section, string heading)
    {
        var data = ToolHarness.Data(DocumentationTools.ReadDoc(Library, _harness.Results, _harness.Settings, path, section));

        Assert.Equal(heading, data.GetProperty("section").GetString());
        Assert.StartsWith("#", data.GetProperty("text").GetString(), StringComparison.Ordinal);
        Assert.Contains(heading, data.GetProperty("text").GetString(), StringComparison.Ordinal);
        Assert.False(data.GetProperty("truncated").GetBoolean());
    }

    [Fact]
    public void A_section_includes_its_subsections_and_lists_them()
    {
        var data = ToolHarness.Data(DocumentationTools.ReadDoc(Library, _harness.Results, _harness.Settings, "docs/arc42/07-deployment-view.md", "7.2"));

        Assert.Contains("MSSQL_SA_PASSWORD", data.GetProperty("text").GetString(), StringComparison.Ordinal);
        Assert.DoesNotContain("## 7.3", data.GetProperty("text").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_long_document_is_cut_at_a_line_and_lists_its_sections()
    {
        var harness = new ToolHarness(maxResultCharacters: 6000);

        var result = DocumentationTools.ReadDoc(Library, harness.Results, harness.Settings, "docs/arc42/05-building-block-view.md");

        var data = ToolHarness.Data(result);
        Assert.True(data.GetProperty("truncated").GetBoolean());
        Assert.True(ToolHarness.Text(result).Length <= 6000);
        Assert.Contains("5.3 Level 2 – clippyjobs-agent", data.GetProperty("subsections").EnumerateArray().Select(item => item.GetString()));
    }

    [Fact]
    public void Every_bundled_document_and_section_can_be_read_within_the_result_limit()
    {
        var harness = new ToolHarness(maxResultCharacters: 4000);
        foreach (var path in Library.Paths)
        {
            Assert.NotEqual(true, DocumentationTools.ReadDoc(Library, harness.Results, harness.Settings, path).IsError);
            foreach (var section in Library.Find(path)!.Sections)
            {
                var result = DocumentationTools.ReadDoc(Library, harness.Results, harness.Settings, path, section.Anchor);
                Assert.True(result.IsError != true, $"{path} {section.Heading}: {ToolHarness.Text(result)}");
            }
        }
    }

    [Theory]
    [InlineData("../../etc/passwd")]
    [InlineData("/etc/passwd")]
    [InlineData("..\\..\\appsettings.json")]
    [InlineData("docs/../appsettings.json")]
    [InlineData("docs/arc42/../../README.md")]
    [InlineData("appsettings.json")]
    [InlineData("ClippyJobs.McpServer.Api.dll")]
    [InlineData("%2e%2e/%2e%2e/etc/passwd")]
    [InlineData("docs/arc42/adr/../../../../../../etc/passwd")]
    [InlineData("")]
    public void Read_doc_never_leaves_the_bundled_set(string path)
    {
        var result = DocumentationTools.ReadDoc(Library, _harness.Results, _harness.Settings, path);

        var error = ToolHarness.Error(result);
        Assert.Equal("docs.unknown_path", error.GetProperty("code").GetString());
        Assert.DoesNotContain("root:", ToolHarness.Text(result), StringComparison.Ordinal);
    }

    [Fact]
    public void An_unknown_section_lists_the_sections_of_the_document()
    {
        var error = ToolHarness.Error(DocumentationTools.ReadDoc(Library, _harness.Results, _harness.Settings, "docs/arc42/07-deployment-view.md", "9.9"));

        Assert.Equal("docs.unknown_section", error.GetProperty("code").GetString());
        Assert.Contains("7.2 Configuration and Secrets", error.GetProperty("message").GetString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("screening.daily_budget_exceeded", "409", "docs/arc42/05-building-block-view.md")]
    [InlineData("pipeline.transition_not_allowed", "409", "docs/arc42/05-building-block-view.md")]
    [InlineData("rate_limit.exceeded", "429", "docs/arc42/08-crosscutting-concepts.md")]
    [InlineData("fairness_audit.not_found", "404", "docs/arc42/05-building-block-view.md")]
    public void A_known_error_code_is_explained_from_the_error_tables(string code, string status, string path)
    {
        var data = ToolHarness.Data(DocumentationTools.ExplainErrorCode(Library, _harness.Results, code));

        var entries = data.GetProperty("entries").EnumerateArray().ToList();
        Assert.NotEmpty(entries);
        Assert.Contains(entries, entry => entry.GetProperty("status").GetString()!.Contains(status, StringComparison.Ordinal) && entry.GetProperty("path").GetString() == path);
        Assert.All(entries, entry => Assert.False(string.IsNullOrWhiteSpace(entry.GetProperty("description").GetString())));
    }

    [Fact]
    public void A_code_only_mentioned_in_running_text_is_explained_by_its_mentions()
    {
        var data = ToolHarness.Data(DocumentationTools.ExplainErrorCode(Library, _harness.Results, "cv.encrypted"));

        Assert.Empty(data.GetProperty("entries").EnumerateArray());
        var mention = data.GetProperty("mentions").EnumerateArray().First();
        Assert.Equal("docs/arc42/08-crosscutting-concepts.md", mention.GetProperty("path").GetString());
        Assert.Contains("cv.encrypted", mention.GetProperty("snippet").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public void An_unknown_error_code_is_reported_as_unknown()
    {
        var error = ToolHarness.Error(DocumentationTools.ExplainErrorCode(Library, _harness.Results, "screening.does_not_exist"));

        Assert.Equal("docs.unknown_error_code", error.GetProperty("code").GetString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("Screening.Daily")]
    [InlineData("../secrets")]
    [InlineData("code with spaces")]
    [InlineData(".leading")]
    public void A_malformed_error_code_is_invalid(string code)
    {
        var error = ToolHarness.Error(DocumentationTools.ExplainErrorCode(Library, _harness.Results, code));

        Assert.Equal("invalid_arguments", error.GetProperty("code").GetString());
    }

    [Fact]
    public void Anchors_follow_the_github_rules_used_by_the_links()
    {
        Assert.Equal("52-level-2--clippyjobscore", MarkdownDocument.Anchor("5.2 Level 2 – ClippyJobs.Core"));
        Assert.Equal("844-budget-loop-and-rate-limits", MarkdownDocument.Anchor("8.4.4 Budget, Loop and Rate Limits"));
    }
}
