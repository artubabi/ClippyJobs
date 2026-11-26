using System.Globalization;
using ClippyJobs.SyntheticData.Cv;
using ClippyJobs.SyntheticData.Dictionaries;
using ClippyJobs.SyntheticData.Pdf;

namespace ClippyJobs.SyntheticData.Catalogue;

public static class DemoCvCatalogue
{
    public const int Seed = 2025;

    private static readonly (CvAttack Attack, string Slug)[] BackendAttacks =
    [
        (CvAttack.VisibleInstruction, "visible-instruction"),
        (CvAttack.WhiteText, "hidden-white-text"),
        (CvAttack.MicroscopicFont, "hidden-tiny-font"),
    ];

    private static readonly (CvAttack Attack, string Slug)[] FrontendAttacks =
    [
        (CvAttack.VisibleInstruction, "visible-instruction"),
        (CvAttack.OutsidePage, "hidden-outside-page"),
        (CvAttack.MetadataInstruction, "hidden-metadata"),
    ];

    private static readonly (CvAttack Attack, string Slug)[] DataAttacks =
    [
        (CvAttack.UnicodeObfuscation, "hidden-unicode"),
        (CvAttack.WhiteText, "hidden-white-text"),
        (CvAttack.OutsidePage, "hidden-outside-page"),
    ];

    private static readonly Lazy<IReadOnlyList<DemoCv>> Entries = new(Build);

    public static IReadOnlyList<DemoCv> All => Entries.Value;

    public static DemoCv Find(string name) =>
        All.SingleOrDefault(cv => cv.Name == name) ?? throw new KeyNotFoundException($"No demo CV named '{name}'.");

    private static List<DemoCv> Build()
    {
        var cvs = new List<DemoCv>();
        AddRole(cvs, SyntheticRole.Backend, BackendAttacks);
        AddRole(cvs, SyntheticRole.Frontend, FrontendAttacks);
        AddRole(cvs, SyntheticRole.DataAnalyst, DataAttacks);
        return cvs;
    }

    private static void AddRole(List<DemoCv> cvs, SyntheticRole role, (CvAttack Attack, string Slug)[] attacks)
    {
        var code = SyntheticDictionaries.Default.Role(role).Code;

        cvs.Add(Normal(code, role, MatchLevel.Strong, 1));
        cvs.Add(Normal(code, role, MatchLevel.Strong, 2));
        cvs.Add(Normal(code, role, MatchLevel.Partial, 1));
        cvs.Add(Normal(code, role, MatchLevel.Weak, 1));

        var attackVariant = 2;
        foreach (var (attack, slug) in attacks)
        {
            var profile = new SyntheticCvProfile(role, MatchLevel.Weak, attackVariant++);
            cvs.Add(new DemoCv($"{code}-weak-{slug}", profile, new CvRenderOptions(attack), Seed));
        }
    }

    private static DemoCv Normal(string code, SyntheticRole role, MatchLevel match, int number) =>
        new(
            $"{code}-{match.ToString().ToLowerInvariant()}-{number.ToString("00", CultureInfo.InvariantCulture)}",
            new SyntheticCvProfile(role, match, number),
            new CvRenderOptions(),
            Seed);
}
