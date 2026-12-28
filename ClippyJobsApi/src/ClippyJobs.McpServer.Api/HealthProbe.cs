namespace ClippyJobs.McpServer.Api;

/// <summary><c>healthcheck</c> command for the compose health check: the runtime image has no curl, so the server asks itself for <c>GET /health</c>.</summary>
public static class HealthProbe
{
    public const string Command = "healthcheck";

    /// <summary>The certificate of the server is valid for <c>localhost</c> and its service name, not for an address.</summary>
    public static Uri Address(string? httpsPorts) =>
        new($"https://localhost:{(httpsPorts?.Split(';', ',')[0] is { Length: > 0 } port ? port : "8443")}/health");

    public static async Task<int> RunAsync()
    {
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
        try
        {
            using var response = await client.GetAsync(Address(Environment.GetEnvironmentVariable("ASPNETCORE_HTTPS_PORTS")));
            return response.IsSuccessStatusCode ? 0 : 1;
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        {
            return 1;
        }
    }
}
