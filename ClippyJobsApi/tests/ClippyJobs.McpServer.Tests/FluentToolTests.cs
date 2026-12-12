using System.Text.Json;
using ClippyJobs.McpServer.Domain.Pipeline;
using ClippyJobs.McpServer.Infrastructure.Tools.Fluent;

namespace ClippyJobs.McpServer.Tests;

/// <summary>The fluent tool definitions: the arguments a tool reads, and calls through the MCP client with every kind of argument.</summary>
public class FluentToolTests(McpServerFactory factory) : IClassFixture<McpServerFactory>
{
    private static readonly string Token = TestTokens.Create();
    private static readonly Guid Id = Guid.Parse("11111111-2222-3333-4444-555555555555");

    [Fact]
    public void An_argument_is_read_by_its_declared_name_and_kind()
    {
        var arguments = Arguments(
            [ToolArgument.Id("id", "d"), ToolArgument.OptionalId("other", "d"), ToolArgument.Text("text", "d", 10), ToolArgument.OptionalText("maybe", "d", 10), ToolArgument.OptionalEnum<ApplicationStage>("stage", "d"), ToolArgument.Number("count", "d", 5, 1, 10)],
            $$"""{"id":"{{Id}}","text":"abc","stage":"Offer","count":7}""");

        Assert.Equal(Id, arguments.Id("id"));
        Assert.Null(arguments.OptionalId("other"));
        Assert.Equal("abc", arguments.Text("text"));
        Assert.Null(arguments.OptionalText("maybe"));
        Assert.Equal(ApplicationStage.Offer, arguments.OptionalEnum<ApplicationStage>("stage"));
        Assert.Equal(7, arguments.Number("count"));
    }

    [Fact]
    public void A_number_that_is_not_supplied_has_its_declared_default_and_null_counts_as_not_supplied()
    {
        var arguments = Arguments([ToolArgument.Number("count", "d", 5, 1, 10), ToolArgument.OptionalId("other", "d")], """{"other":null}""");

        Assert.Equal(5, arguments.Number("count"));
        Assert.Null(arguments.OptionalId("other"));
    }

    [Fact]
    public void A_missing_required_argument_is_an_argument_exception()
    {
        var arguments = Arguments([ToolArgument.Id("id", "d")], "{}");

        Assert.Throws<ArgumentException>(() => arguments.Id("id"));
    }

    [Theory]
    [InlineData("""{"id":"not-a-guid"}""")]
    [InlineData("""{"id":12}""")]
    public void A_value_of_the_wrong_type_is_a_json_exception(string json)
    {
        var arguments = Arguments([ToolArgument.Id("id", "d")], json);

        Assert.ThrowsAny<JsonException>(() => arguments.Id("id"));
    }

    [Fact]
    public async Task A_call_passes_a_guid_and_an_enum_argument_to_the_service()
    {
        factory.Api.Json($"/job-postings/{Id}/applications?stage=Shortlisted", "[]");
        await using var client = await factory.ConnectAsync(Token);

        var result = await client.CallToolAsync("list_applications", new Dictionary<string, object?> { ["postingId"] = Id, ["stage"] = "Shortlisted" }, cancellationToken: CancellationToken.None);

        Assert.NotEqual(true, result.IsError);
        Assert.Contains(factory.Api.Requests, request => request.PathAndQuery == $"/job-postings/{Id}/applications?stage=Shortlisted");
    }

    [Fact]
    public async Task A_call_without_an_optional_argument_uses_the_endpoint_for_all()
    {
        factory.Api.Json("/screening-runs", "[]");
        await using var client = await factory.ConnectAsync(Token);

        var result = await client.CallToolAsync("list_screening_runs", new Dictionary<string, object?>(), cancellationToken: CancellationToken.None);

        Assert.NotEqual(true, result.IsError);
        Assert.Contains(factory.Api.Requests, request => request.PathAndQuery == "/screening-runs");
    }

    [Fact]
    public async Task A_call_passes_the_page_of_pairs_as_numbers()
    {
        var pairs = string.Join(',', Enumerable.Range(0, 20).Select(i => $$"""{"n":{{i}}}"""));
        factory.Api.Json($"/fairness-audits/{Id}", $$"""{"id":"x","pairs":[{{pairs}}]}""");
        await using var client = await factory.ConnectAsync(Token);

        var result = await client.CallToolAsync("get_fairness_audit", new Dictionary<string, object?> { ["id"] = Id, ["pairsFrom"] = 5, ["pairsCount"] = 3 }, cancellationToken: CancellationToken.None);

        var data = ToolHarness.Data(result);
        Assert.Equal(5, data.GetProperty("pairsFrom").GetInt32());
        Assert.Equal(3, data.GetProperty("pairs").GetArrayLength());
    }

    [Fact]
    public async Task A_call_without_a_required_argument_is_an_invalid_arguments_error()
    {
        await using var client = await factory.ConnectAsync(Token);

        var result = await client.CallToolAsync("get_posting", new Dictionary<string, object?>(), cancellationToken: CancellationToken.None);

        Assert.Equal("invalid_arguments", ToolHarness.Error(result).GetProperty("code").GetString());
    }

    [Fact]
    public async Task A_documentation_call_passes_text_and_number_arguments()
    {
        await using var client = await factory.ConnectAsync(Token);

        var result = await client.CallToolAsync("search_docs", new Dictionary<string, object?> { ["query"] = "error handling", ["maxResults"] = 2 }, cancellationToken: CancellationToken.None);

        Assert.InRange(ToolHarness.Data(result).GetProperty("results").GetArrayLength(), 1, 2);
    }

    private static ToolArguments Arguments(IReadOnlyList<ToolArgument> declared, string json) =>
        new(declared, JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json));
}
