using ClippyJobs.McpServer.Domain;
using ClippyJobs.McpServer.Domain.Documentation;
using Microsoft.Extensions.Options;

namespace ClippyJobs.McpServer.Application.Tests;

public class DocumentationReadServiceTests
{
    private readonly FakeIndex _index = new();
    private readonly RecordingWriter _writer = new();

    [Fact]
    public void A_query_without_searchable_words_is_an_invalid_argument()
    {
        _index.Searchable = false;

        Assert.Equal("error:search_docs:invalid_arguments", Service().Search("a").Text);
    }

    [Fact]
    public void A_query_over_the_maximum_length_is_an_invalid_argument()
    {
        Assert.Equal("error:search_docs:invalid_arguments", Service().Search(new string('a', IDocumentationIndex.MaxQueryLength + 1)).Text);
    }

    [Fact]
    public void A_search_writes_the_hits_of_the_index()
    {
        var output = Service().Search("budget");

        Assert.Equal("typed:search_docs", output.Text);
        var result = Assert.IsType<DocumentSearchResult>(Assert.Single(_writer.Typed));
        Assert.Equal("budget", result.Query);
        Assert.Equal("A", Assert.Single(result.Results).Heading);
    }

    [Fact]
    public void An_unknown_document_is_written_with_the_available_documents()
    {
        _index.Reading = new DocumentRead(DocumentReadOutcome.UnknownDocument, null, null, ["a.md"]);

        Assert.Equal("error:read_doc:docs.unknown_path", Service().Read("nope.md").Text);
    }

    [Fact]
    public void An_unknown_section_is_written_with_the_sections_of_the_document()
    {
        _index.Reading = new DocumentRead(DocumentReadOutcome.UnknownSection, null, "a.md", ["One"]);

        Assert.Equal("error:read_doc:docs.unknown_section", Service().Read("a.md", "9.9").Text);
    }

    [Fact]
    public void An_excerpt_that_does_not_fit_is_asked_again_with_a_smaller_budget()
    {
        _writer.RefuseTypedTimes = 2;

        var output = Service().Read("a.md");

        Assert.False(output.IsError);
        Assert.Equal([30_000, 22_500, 16_875], _index.Budgets);
    }

    [Fact]
    public void An_excerpt_that_never_fits_ends_at_the_floor_of_the_budget()
    {
        _writer.RefuseTypedTimes = int.MaxValue;

        var output = Service().Read("a.md");

        Assert.True(output.IsError);
        Assert.Equal(1000, _index.Budgets[^1]);
    }

    [Fact]
    public void An_error_code_is_trimmed_validated_and_explained_by_the_index()
    {
        _index.Explanation = new ErrorCodeExplanation("cv.encrypted", [new ErrorCodeEntry("422", "d", "p", "s", "a")], []);

        Assert.Equal("typed:explain_error_code", Service().ExplainErrorCode(" cv.encrypted ").Text);
        Assert.Equal("cv.encrypted", Assert.IsType<ErrorCodeExplanation>(Assert.Single(_writer.Typed)).Code);
    }

    [Theory]
    [InlineData("Not A Code", "invalid_arguments")]
    [InlineData("screening.does_not_exist", "docs.unknown_error_code")]
    public void A_bad_or_unknown_error_code_is_a_failure(string code, string expected)
    {
        Assert.Equal($"error:explain_error_code:{expected}", Service().ExplainErrorCode(code).Text);
    }

    private DocumentationReadService Service() => new(_index, _writer, Options.Create(new ToolLimits()));
}
