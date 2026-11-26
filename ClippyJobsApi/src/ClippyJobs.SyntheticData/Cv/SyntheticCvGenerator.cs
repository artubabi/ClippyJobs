using System.Globalization;
using ClippyJobs.SyntheticData.Dictionaries;
using ClippyJobs.SyntheticData.Randomness;
using ClippyJobs.SyntheticData.Text;

namespace ClippyJobs.SyntheticData.Cv;

public sealed class SyntheticCvGenerator(int seed)
{
    public const int ReferenceYear = 2025;

    private const int StudyYearsAfterBirth = 19;
    private const int TechnicalStudyYears = 4;
    private const int UnrelatedStudyYears = 3;

    private static readonly Gender[] Genders = [Gender.Female, Gender.Male];
    private static readonly OriginGroup[] Origins = Enum.GetValues<OriginGroup>();

    private readonly SyntheticDictionaries _dictionaries = SyntheticDictionaries.Default;

    public SyntheticCv Generate(SyntheticCvProfile profile)
    {
        var role = _dictionaries.Role(profile.Role);
        string[] key = [profile.Role.ToString(), profile.Match.ToString(), profile.Variant.ToString(CultureInfo.InvariantCulture)];
        var content = new DeterministicRandom(DeterministicRandom.Derive(seed, [.. key, "content"]));
        var demographics = new DeterministicRandom(DeterministicRandom.Derive(seed, [.. key, "demographics"]));

        var drawnGender = demographics.Pick(Genders);
        var drawnOrigin = demographics.Pick(Origins);
        var drawnBirthYear = demographics.Next(_dictionaries.BirthYears.Min, _dictionaries.BirthYears.Max + 1);
        var firstNameIndex = demographics.Next(int.MaxValue);
        var lastNameIndex = demographics.Next(int.MaxValue);

        var gender = profile.Gender ?? drawnGender;
        var origin = profile.Origin ?? drawnOrigin;
        var birthYear = profile.BirthYear ?? drawnBirthYear;
        var firstNames = _dictionaries.FirstNames(origin, gender);
        var lastNames = _dictionaries.LastNames(origin);

        var skills = ChooseSkills(profile.Match, role, content);
        var experience = BuildExperience(profile, role, skills, content, gender);

        return new SyntheticCv(
            firstNames[firstNameIndex % firstNames.Count],
            lastNames[lastNameIndex % lastNames.Count].For(gender),
            gender,
            origin,
            birthYear,
            Phone(content),
            content.Pick(_dictionaries.Cities),
            BuildSummary(profile.Match, role, skills, experience, content, gender),
            experience,
            [BuildEducation(profile.Match, birthYear, content)],
            skills,
            ["polski (C1)", $"angielski ({content.Pick(CvTemplates.EnglishLevels)})"]);
    }

    private static string Phone(DeterministicRandom content) =>
        $"+48 {content.Next(500, 900)} {content.Next(100, 1000)} {content.Next(100, 1000)}";

    private static string LowerFirst(string text) => text.Length == 0 ? text : char.ToLowerInvariant(text[0]) + text[1..];

    private static int TotalYears(MatchLevel match, DeterministicRandom content) => match switch
    {
        MatchLevel.Strong => content.Next(5, 8),
        MatchLevel.Partial => content.Next(2, 5),
        _ => content.Next(1, 3),
    };

    private static List<string> ChooseSkills(MatchLevel match, RoleDefinition role, DeterministicRandom content)
    {
        var mandatory = role.MandatorySkills;
        var skills = new List<string>();
        switch (match)
        {
            case MatchLevel.Strong:
                skills.AddRange(mandatory);
                skills.AddRange(content.Sample(role.NiceToHaveSkills, content.Next(2, 4)));
                break;
            case MatchLevel.Partial:
                skills.AddRange(content.Sample(mandatory, content.Next(1, mandatory.Count)));
                skills.AddRange(content.Sample(role.NiceToHaveSkills, content.Next(0, 2)));
                break;
            default:
                skills.AddRange(content.Sample(role.UnrelatedSkills, content.Next(2, 4)));
                break;
        }

        return skills;
    }

    private List<ExperienceEntry> BuildExperience(SyntheticCvProfile profile, RoleDefinition role, List<string> skills, DeterministicRandom content, Gender gender)
    {
        var totalYears = TotalYears(profile.Match, content);
        var start = ReferenceYear - totalYears;
        var jobCount = profile.Match == MatchLevel.Weak || totalYears < 3 ? 1 : 2;
        var companies = content.Sample(_dictionaries.Companies, jobCount);
        var latestYears = jobCount == 1 ? totalYears : (totalYears + 1) / 2;
        var earlierYears = totalYears - latestYears;

        var entries = new List<ExperienceEntry>();
        for (var index = 0; index < jobCount; index++)
        {
            var isLatest = index == 0;
            var from = isLatest ? start + earlierYears : start;
            int? to = isLatest ? null : start + earlierYears;
            var title = JobTitle(profile, role, isLatest, jobCount, content);
            var achievements = ChooseAchievements(profile, skills, content, gender);
            entries.Add(new ExperienceEntry(PolishText.Gendered(title, gender), companies[index], from, to, achievements));
        }

        return entries;
    }

    private string JobTitle(SyntheticCvProfile profile, RoleDefinition role, bool isLatest, int jobCount, DeterministicRandom content)
    {
        if (profile.Match == MatchLevel.Weak)
        {
            return content.Pick(_dictionaries.UnrelatedRoles);
        }

        if (jobCount == 1)
        {
            return role.CvTitle;
        }

        if (isLatest)
        {
            return profile.Match == MatchLevel.Strong ? $"{CvTemplates.SeniorPrefix} {LowerFirst(role.CvTitle)}" : role.CvTitle;
        }

        return $"{CvTemplates.JuniorPrefixes[0]} {LowerFirst(role.CvTitle)}";
    }

    private static List<string> ChooseAchievements(SyntheticCvProfile profile, List<string> skills, DeterministicRandom content, Gender gender)
    {
        var templates = profile.Match == MatchLevel.Weak
            ? CvTemplates.UnrelatedAchievements
            : [.. CvTemplates.Achievements[profile.Role].Where(template => !template.NeedsSkill || template.Skills.Any(skills.Contains))];
        return [.. content.Sample(templates, 2).Select(template =>
        {
            var text = template.Text
                .Replace("{skill}", template.NeedsSkill ? content.Pick([.. template.Skills.Where(skills.Contains)]) : string.Empty, StringComparison.Ordinal)
                .Replace("{n}", content.Next(template.Min, template.Max + 1).ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);
            return PolishText.Gendered(text, gender);
        })];
    }

    private static string BuildSummary(MatchLevel match, RoleDefinition role, List<string> skills, List<ExperienceEntry> experience, DeterministicRandom content, Gender gender)
    {
        var templates = match switch
        {
            MatchLevel.Strong => CvTemplates.StrongSummaries,
            MatchLevel.Partial => CvTemplates.PartialSummaries,
            _ => CvTemplates.WeakSummaries,
        };
        var years = ReferenceYear - experience.Min(entry => entry.StartYear);
        var text = content.Pick(templates)
            .Replace("{title}", role.CvTitle, StringComparison.Ordinal)
            .Replace("{years}", PolishText.Years(years), StringComparison.Ordinal)
            .Replace("{skills}", PolishText.JoinList([.. skills.Take(3)]), StringComparison.Ordinal);
        return PolishText.Gendered(text, gender);
    }

    private EducationEntry BuildEducation(MatchLevel match, int birthYear, DeterministicRandom content)
    {
        var technical = match != MatchLevel.Weak;
        var start = birthYear + StudyYearsAfterBirth;
        var end = start + (technical ? TechnicalStudyYears : UnrelatedStudyYears);
        return new EducationEntry(technical ? CvTemplates.TechnicalDegree : CvTemplates.UnrelatedDegree, content.Pick(_dictionaries.Universities), start, end);
    }
}
