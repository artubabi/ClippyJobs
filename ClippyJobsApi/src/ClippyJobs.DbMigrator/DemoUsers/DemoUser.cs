namespace ClippyJobs.DbMigrator.DemoUsers;

/// <summary>A user of the demonstration. The password is the same as the login (ADR-020).</summary>
public sealed record DemoUser(string Login, string Role)
{
    public static IReadOnlyList<DemoUser> All { get; } = [new("recruiter", "Recruiter"), new("auditor", "Auditor")];
}
