using System.Net;
using System.Text.Json;
using ClippyJobs.Core.Domain.Screening;

namespace ClippyJobs.Core.Infrastructure.Agent;

/// <summary>Maps the answer of the agent's <c>GET /health</c> (arc42 5.3) to an <see cref="AgentStatus"/>.</summary>
public static class AgentHealth
{
    public static AgentStatus StatusOf(HttpStatusCode statusCode, string body)
    {
        if (statusCode != HttpStatusCode.OK)
        {
            return AgentStatus.Unreachable;
        }

        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || Text(root, "status") != "ok")
            {
                return AgentStatus.Unreachable;
            }

            return Text(root, "model") switch
            {
                "configured" => AgentStatus.Ready,
                "unconfigured" => AgentStatus.NotConfigured,
                _ => AgentStatus.Unreachable,
            };
        }
        catch (JsonException)
        {
            return AgentStatus.Unreachable;
        }
    }

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
