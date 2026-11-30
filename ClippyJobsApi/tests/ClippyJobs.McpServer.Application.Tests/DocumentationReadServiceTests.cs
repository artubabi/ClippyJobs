using System.Text.Json;
using ClippyJobs.McpServer.Domain.Documentation;
using Microsoft.Extensions.Options;

namespace ClippyJobs.McpServer.Application.Tests;

public class DocumentationReadServiceTests
{
    private const string Arc42 = """
        # Error handling

        ## 8.7 Error Handling

        | Code | Status | Description |
        |------|--------|-------------|
        | `cv.encrypted` | 422 | The PDF is encrypted. |

        ## Budget rules

        What counts towards the daily budget.
        """;

    [Fact]
    public void A_query_without_a_word_of_two_letters_is_an_invalid_argument()
    {
        var output = Service().Search("a", 5);

        Assert.True(output.IsError);
        Assert.Equal("invalid_arguments", Code(output));
    }

    [Fact]
    public void A_search_returns_path_heading_anchor_and_snippet()
    {
        var output = Service().Search("daily budget", 5);

        var hit = JsonDocument.Parse(output.Text).RootElement.GetProperty("data").GetProperty("results")[0];
        Assert.Equal("docs/arc42/08.md", hit.GetProperty("path").GetString());
        Assert.Equal("Budget rules", hit.GetProperty("heading").GetString());
    }

    [Fact]
    public void An_unknown_path_lists_the_available_documents()
    {
        var output = Service().Read("nope.md", null);

        Assert.Equal("docs.unknown_path", Code(output));
        Assert.Contains("docs/arc42/08.md", output.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void An_anchor_in_the_path_selects_the_section()
    {
        var output = Service().Read("docs/arc42/08.md#budget-rules", null);

        var data = JsonDocument.Parse(output.Text).RootElement.GetProperty("data");
        Assert.Equal("Budget rules", data.GetProperty("section").GetString());
    }

    [Fact]
    public void An_unknown_section_lists_the_sections_of_the_document()
    {
        var output = Service().Read("docs/arc42/08.md", "9.9");

        Assert.Equal("docs.unknown_section", Code(output));
    }

    [Fact]
    public void An_error_code_is_explained_from_the_tables()
    {
        var output = Service().ExplainErrorCode(" cv.encrypted ");

        var entry = JsonDocument.Parse(output.Text).RootElement.GetProperty("data").GetProperty("entries")[0];
        Assert.Equal("422", entry.GetProperty("status").GetString());
    }

    [Theory]
    [InlineData("Not A Code", "invalid_arguments")]
    [InlineData("screening.does_not_exist", "docs.unknown_error_code")]
    public void A_bad_or_unknown_error_code_is_a_tool_error(string code, string expected)
    {
        Assert.Equal(expected, Code(Service().ExplainErrorCode(code)));
    }

    private static DocumentationReadService Service()
    {
        var limits = Options.Create(new ToolLimits());
        var library = new DocumentationLibrary([MarkdownDocument.Parse("docs/arc42/08.md", Arc42)]);
        return new DocumentationReadService(library, new ToolOutputFactory(limits), limits);
    }

    private static string? Code(ToolOutput output)
    {
        Assert.True(output.IsError);
        return JsonDocument.Parse(output.Text).RootElement.GetProperty("error").GetProperty("code").GetString();
    }
}
