namespace ClippyJobs.McpServer.Domain.Api;

/// <summary>JSON text that the domain passes on without looking into it. Infrastructure reads and writes it.</summary>
public sealed record RawJson(string Text);
