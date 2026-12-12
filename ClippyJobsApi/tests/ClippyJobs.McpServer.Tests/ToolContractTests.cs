using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ClippyJobs.McpServer.Tests;

/// <summary>
/// The golden list of tool names, descriptions, input schemas and annotations, read through the SDK's client. A change to the tools must be
/// deliberate: update <c>tool-contract.json</c> (the failing test writes the current contract next to the test binaries as <c>tool-contract.actual.json</c>).
/// </summary>
public class ToolContractTests(McpServerFactory factory) : IClassFixture<McpServerFactory>
{
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    [Fact]
    public async Task The_tools_match_the_golden_contract()
    {
        await using var client = await factory.ConnectAsync(TestTokens.Create());
        var tools = await client.ListToolsAsync(cancellationToken: CancellationToken.None);

        var actual = new JsonArray([.. tools.OrderBy(tool => tool.Name, StringComparer.Ordinal).Select(tool => (JsonNode)new JsonObject
        {
            ["name"] = tool.Name,
            ["description"] = tool.Description,
            ["inputSchema"] = JsonNode.Parse(tool.ProtocolTool.InputSchema.GetRawText()),
            ["annotations"] = JsonSerializer.SerializeToNode(tool.ProtocolTool.Annotations),
        })]);
        var actualText = actual.ToJsonString(Indented).ReplaceLineEndings("\n");
        var goldenPath = Path.Combine(AppContext.BaseDirectory, "tool-contract.json");
        var golden = File.Exists(goldenPath) ? (await File.ReadAllTextAsync(goldenPath)).ReplaceLineEndings("\n").Trim() : string.Empty;

        if (golden != actualText.Trim())
        {
            await File.WriteAllTextAsync(Path.Combine(AppContext.BaseDirectory, "tool-contract.actual.json"), actualText + "\n");
        }

        Assert.Equal(golden, actualText.Trim());
    }
}
