using ClippyJobs.Core.Domain.Jobs;
using ClippyJobs.SyntheticData.Cv;
using ClippyJobs.SyntheticData.Dictionaries;

namespace ClippyJobs.SyntheticData.Postings;

public static class SyntheticJobPostingFactory
{
    public static IReadOnlyList<SyntheticJobPosting> Create()
    {
        var dictionaries = SyntheticDictionaries.Default;
        return [.. Enum.GetValues<SyntheticRole>().Select(role => CreatePosting(role, dictionaries.Role(role)))];
    }

    private static SyntheticJobPosting CreatePosting(SyntheticRole role, RoleDefinition definition) =>
        new(
            role,
            definition.PostingTitle,
            definition.PostingDescription,
            [
                .. definition.Mandatory.Select(requirement => new SyntheticRequirement(requirement.Text, RequirementKind.Mandatory, requirement.Weight)),
                .. definition.NiceToHave.Select(requirement => new SyntheticRequirement(requirement.Text, RequirementKind.NiceToHave, requirement.Weight)),
            ]);
}
