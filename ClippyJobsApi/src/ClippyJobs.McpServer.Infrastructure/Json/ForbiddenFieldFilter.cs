using System.Text.Json.Nodes;

namespace ClippyJobs.McpServer.Infrastructure.Json;

/// <summary>CV text and the PDF never leave the server, even if an endpoint returned them (arc42 8.4.5). The second guard behind the allow-lists of <see cref="Projections"/>.</summary>
public static class ForbiddenFieldFilter
{
    public static IReadOnlySet<string> ForbiddenFields { get; } =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "sanitizedText", "extractedText", "cvText", "originalPdf", "pdf", "canaryToken" };

    public static JsonNode? Remove(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (var name in obj.Select(property => property.Key).Where(ForbiddenFields.Contains).ToList())
                {
                    obj.Remove(name);
                }

                foreach (var property in obj)
                {
                    Remove(property.Value);
                }

                break;
            case JsonArray array:
                foreach (var item in array)
                {
                    Remove(item);
                }

                break;
        }

        return node;
    }
}
