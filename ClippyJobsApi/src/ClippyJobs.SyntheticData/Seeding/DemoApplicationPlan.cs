using ClippyJobs.SyntheticData.Catalogue;
using ClippyJobs.SyntheticData.Cv;

namespace ClippyJobs.SyntheticData.Seeding;

public static class DemoApplicationPlan
{
    private const int CrossRoleApplicants = 2;

    public static IReadOnlyList<string> CvNamesFor(SyntheticRole role)
    {
        var own = DemoCvCatalogue.All.Where(cv => cv.Profile.Role == role).Select(cv => cv.Name);
        var otherRoles = DemoCvCatalogue.All
            .Where(cv => cv.Profile.Role != role && cv.Profile.Match == MatchLevel.Strong && cv.Name.EndsWith("-01", StringComparison.Ordinal))
            .Select(cv => cv.Name)
            .Take(CrossRoleApplicants);
        return [.. own, .. otherRoles];
    }
}
