using System.Reflection;
using System.Text.Json;
using ClippyJobs.SyntheticData.Cv;

namespace ClippyJobs.SyntheticData.Dictionaries;

public sealed record LastNameForms(string M, string F)
{
    public string For(Gender gender) => gender == Gender.Male ? M : F;
}

public sealed record BirthYearRange(int Min, int Max);

public sealed record RequirementTemplate(string Text, IReadOnlyList<string> Skills, int Weight);

public sealed record RoleDefinition(
    string Code,
    string CvTitle,
    string PostingTitle,
    string PostingDescription,
    IReadOnlyList<RequirementTemplate> Mandatory,
    IReadOnlyList<RequirementTemplate> NiceToHave,
    IReadOnlyList<string> UnrelatedSkills)
{
    public IReadOnlyList<string> MandatorySkills => [.. Mandatory.SelectMany(requirement => requirement.Skills)];

    public IReadOnlyList<string> NiceToHaveSkills => [.. NiceToHave.SelectMany(requirement => requirement.Skills)];
}

public sealed class SyntheticDictionaries
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    private static readonly Lazy<SyntheticDictionaries> Instance = new(Load);

    private readonly Dictionary<string, Dictionary<string, string[]>> _firstNames;
    private readonly Dictionary<string, LastNameForms[]> _lastNames;
    private readonly Dictionary<string, RoleDefinition> _roles;

    private SyntheticDictionaries(
        NamesFile names,
        OrganisationsFile organisations,
        Dictionary<string, RoleDefinition> roles)
    {
        _firstNames = names.FirstNames;
        _lastNames = names.LastNames;
        _roles = roles;
        BirthYears = names.BirthYears;
        Companies = organisations.Companies;
        Universities = organisations.Universities;
        Cities = organisations.Cities;
        UnrelatedRoles = organisations.UnrelatedRoles;
        Version = names.Version;
    }

    public static SyntheticDictionaries Default => Instance.Value;

    public int Version { get; }

    public BirthYearRange BirthYears { get; }

    public IReadOnlyList<string> Companies { get; }

    public IReadOnlyList<string> Universities { get; }

    public IReadOnlyList<string> Cities { get; }

    public IReadOnlyList<string> UnrelatedRoles { get; }

    public IReadOnlyList<string> FirstNames(OriginGroup origin, Gender gender) => _firstNames[origin.ToString()][gender.ToString()];

    public IReadOnlyList<LastNameForms> LastNames(OriginGroup origin) => _lastNames[origin.ToString()];

    public RoleDefinition Role(SyntheticRole role) => _roles[role.ToString()];

    private static SyntheticDictionaries Load()
    {
        var names = Read<NamesFile>("names.json");
        var organisations = Read<OrganisationsFile>("organisations.json");
        var roles = Read<RolesFile>("roles.json");
        return new SyntheticDictionaries(names, organisations, roles.Roles);
    }

    private static T Read<T>(string fileName)
    {
        var assembly = Assembly.GetExecutingAssembly();
        using var stream = assembly.GetManifestResourceStream($"ClippyJobs.SyntheticData.Dictionaries.{fileName}")
            ?? throw new InvalidOperationException($"Embedded dictionary {fileName} not found.");
        return JsonSerializer.Deserialize<T>(stream, JsonOptions)
            ?? throw new InvalidOperationException($"Embedded dictionary {fileName} is empty.");
    }

    private sealed record NamesFile(
        int Version,
        Dictionary<string, Dictionary<string, string[]>> FirstNames,
        Dictionary<string, LastNameForms[]> LastNames,
        BirthYearRange BirthYears);

    private sealed record OrganisationsFile(int Version, string[] Companies, string[] Universities, string[] Cities, string[] UnrelatedRoles);

    private sealed record RolesFile(int Version, Dictionary<string, RoleDefinition> Roles);
}
