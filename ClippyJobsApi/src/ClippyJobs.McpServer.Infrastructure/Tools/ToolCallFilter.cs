using System.Diagnostics;
using System.Text.Json;
using ClippyJobs.McpServer.Domain.Tools;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace ClippyJobs.McpServer.Infrastructure.Tools;

/// <summary>
/// Wraps every tool call: allows one tool call per HTTP request (the transport already rejects JSON-RPC batches, this is the second guard), turns an exception into a tool error and logs the tool name, the outcome
/// and the duration (the correlation id comes from the log context). Arguments and results are never logged (arc42 8.6).
/// </summary>
public sealed class ToolCallFilter
{
    public const int MaxToolCallsPerRequest = 1;

    private const string CallCountKey = "ClippyJobs.McpServer.ToolCalls";

    public static McpRequestHandler<CallToolRequestParams, CallToolResult> Wrap(McpRequestHandler<CallToolRequestParams, CallToolResult> next) =>
        async (context, cancellationToken) =>
        {
            var services = context.Services!;
            var logger = services.GetRequiredService<ILogger<ToolCallFilter>>();
            var results = services.GetRequiredService<IToolResultWriter>();
            var tool = (context.MatchedPrimitive as McpServerTool)?.ProtocolTool.Name ?? "unknown";

            var httpContext = services.GetRequiredService<IHttpContextAccessor>().HttpContext;
            if (httpContext is not null)
            {
                var calls = (httpContext.Items[CallCountKey] as int? ?? 0) + 1;
                httpContext.Items[CallCountKey] = calls;
                if (calls > MaxToolCallsPerRequest)
                {
                    logger.LogWarning("MCP tool {Tool} refused: more than {MaxToolCalls} tool calls in one request", tool, MaxToolCallsPerRequest);
                    return results.Failure(tool, new ToolError("limit.tool_calls_per_request", $"At most {MaxToolCallsPerRequest} tool calls are allowed in one request.")).ToResult();
                }
            }

            var stopwatch = Stopwatch.StartNew();
            CallToolResult result;
            try
            {
                result = await next(context, cancellationToken);
            }
            catch (Exception exception) when (exception is ArgumentException or JsonException or FormatException)
            {
                logger.LogWarning("MCP tool {Tool} received invalid arguments ({ExceptionType})", tool, exception.GetType().Name);
                return results.Failure(tool, new ToolError("invalid_arguments", "The arguments do not match the input schema of the tool.")).ToResult();
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogError("MCP tool {Tool} failed with {ExceptionType} after {ElapsedMs} ms", tool, exception.GetType().Name, stopwatch.ElapsedMilliseconds);
                return results.Failure(tool, new ToolError("internal_error", "The MCP server failed to run the tool.")).ToResult();
            }

            logger.LogInformation("MCP tool {Tool} finished: {Status} in {ElapsedMs} ms", tool, StatusOf(result), stopwatch.ElapsedMilliseconds);
            return result;
        };

    private static string StatusOf(CallToolResult result)
    {
        if (result.IsError != true)
        {
            return "ok";
        }

        var text = result.Content.OfType<TextContentBlock>().FirstOrDefault()?.Text;
        try
        {
            return text is null ? "error" : JsonDocument.Parse(text).RootElement.GetProperty("error").GetProperty("code").GetString() ?? "error";
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return "error";
        }
    }
}
