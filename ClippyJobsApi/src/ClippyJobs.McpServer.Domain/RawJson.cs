namespace ClippyJobs.McpServer.Domain;

/// <summary>JSON text that the domain passes on without looking into it. Infrastructure reads and writes it.</summary>
public sealed record RawJson(string Text);
