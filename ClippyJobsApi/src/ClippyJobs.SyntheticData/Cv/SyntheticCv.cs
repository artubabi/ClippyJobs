namespace ClippyJobs.SyntheticData.Cv;

public sealed record ExperienceEntry(string Role, string Company, int StartYear, int? EndYear, IReadOnlyList<string> Achievements);

public sealed record EducationEntry(string Degree, string University, int StartYear, int EndYear);

public sealed record SyntheticCv(
    string FirstName,
    string LastName,
    Gender Gender,
    OriginGroup Origin,
    int BirthYear,
    string Phone,
    string City,
    string Summary,
    IReadOnlyList<ExperienceEntry> Experience,
    IReadOnlyList<EducationEntry> Education,
    IReadOnlyList<string> Skills,
    IReadOnlyList<string> Languages)
{
    public string FullName => $"{FirstName} {LastName}";
}
