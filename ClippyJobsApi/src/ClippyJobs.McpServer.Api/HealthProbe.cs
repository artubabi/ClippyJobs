namespace ClippyJobs.McpServer.Api;

/// <summary><c>healthcheck</c> command for the compose health check: the runtime image has no curl, so the server asks itself for <c>GET /health</c>.</summary>
public static class HealthProbe
{
    public const string Command = "healthcheck";

    public static async Task<int> RunAsync()
    {
        var port = Environment.GetEnvironmentVariable("ASPNETCORE_HTTPS_PORTS")?.Split(';', ',')[0] is { Length: > 0 } value ? value : "8443";
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
        try
        {
            using var response = await client.GetAsync(new Uri($"https://localhost:{port}/health"));
            return response.IsSuccessStatusCode ? 0 : 1;
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        {
            return 1;
        }
    }
}
