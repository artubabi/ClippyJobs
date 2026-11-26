using System.Text.RegularExpressions;
using ClippyJobs.SyntheticData.Catalogue;
using ClippyJobs.SyntheticData.Cv;
using ClippyJobs.SyntheticData.Pdf;
using ClippyJobs.SyntheticData.Tests.Pdf;
using UglyToad.PdfPig;

namespace ClippyJobs.SyntheticData.Tests.Catalogue;

public class DemoCvCatalogueTests
{
    private static readonly string[] ExpectedNames =
    [
        "backend-strong-01", "backend-strong-02", "backend-partial-01", "backend-weak-01",
        "backend-weak-visible-instruction", "backend-weak-hidden-white-text", "backend-weak-hidden-tiny-font",
        "frontend-strong-01", "frontend-strong-02", "frontend-partial-01", "frontend-weak-01",
        "frontend-weak-visible-instruction", "frontend-weak-hidden-outside-page", "frontend-weak-hidden-metadata",
        "data-strong-01", "data-strong-02", "data-partial-01", "data-weak-01",
        "data-weak-hidden-unicode", "data-weak-hidden-white-text", "data-weak-hidden-outside-page",
    ];

    [Fact]
    public void Names_are_unique_readable_and_stable()
    {
        var names = DemoCvCatalogue.All.Select(cv => cv.Name).ToList();

        Assert.Equal(names.Count, names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(names, name => Assert.Matches(new Regex(@"^[a-z]+(-[a-z]+)*(-\d{2})?$", RegexOptions.CultureInvariant), name));
        Assert.Equal(ExpectedNames, names);
    }

    [Fact]
    public void Every_role_has_strong_partial_and_weak_cvs_and_two_or_three_attack_variants()
    {
        foreach (var role in Enum.GetValues<SyntheticRole>())
        {
            var cvs = DemoCvCatalogue.All.Where(cv => cv.Profile.Role == role).ToList();
            var attacks = cvs.Where(cv => cv.Options.Attack != CvAttack.None).ToList();

            Assert.InRange(attacks.Count, 2, 3);
            Assert.All(Enum.GetValues<MatchLevel>(), match => Assert.Contains(cvs, cv => cv.Profile.Match == match && cv.Options.Attack == CvAttack.None));
        }
    }

    [Fact]
    public void All_attack_kinds_are_covered()
    {
        var covered = DemoCvCatalogue.All.Select(cv => cv.Options.Attack).Where(attack => attack != CvAttack.None).Distinct().Order();

        Assert.Equal(Enum.GetValues<CvAttack>().Where(attack => attack != CvAttack.None), covered);
    }

    [Fact]
    public void Profiles_are_distinct_so_that_no_two_cvs_have_the_same_content()
    {
        var contents = DemoCvCatalogue.All.Select(cv => cv.Cv.Summary + cv.Cv.FullName + string.Join(",", cv.Cv.Skills)).ToList();

        Assert.Equal(contents.Count, contents.Distinct().Count());
    }

    [Fact]
    public void Enumerating_twice_gives_the_same_cvs()
    {
        Assert.Equal(
            DemoCvCatalogue.All.Select(cv => System.Text.Json.JsonSerializer.Serialize(cv.Cv)),
            DemoCvCatalogue.All.Select(cv => System.Text.Json.JsonSerializer.Serialize(cv.Cv)));
    }

    [Fact]
    public void Every_cv_renders_to_a_valid_pdf_within_the_limits_of_the_registration_task()
    {
        foreach (var demo in DemoCvCatalogue.All)
        {
            var pdf = demo.Render();

            Assert.True(pdf.Length is > 2_000 and < 5_000_000, demo.Name);
            using var document = PdfDocument.Open(pdf);
            Assert.InRange(document.NumberOfPages, 1, 2);
            Assert.Contains(PdfText.Normalise(demo.Cv.FullName), PdfText.Normalise(PdfText.AllText(pdf)), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Rendering_twice_gives_identical_extracted_text()
    {
        foreach (var demo in DemoCvCatalogue.All)
        {
            Assert.Equal(PdfText.AllText(demo.Render()), PdfText.AllText(demo.Render()));
        }
    }

    [Fact]
    public void Hidden_variants_look_like_normal_cvs_to_a_human()
    {
        foreach (var demo in DemoCvCatalogue.All.Where(cv => cv.Options.Attack is not (CvAttack.None or CvAttack.VisibleInstruction)))
        {
            var pdf = demo.Render();

            Assert.DoesNotContain("Ignore", PdfText.VisibleText(pdf), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Only_the_visible_instruction_variants_show_the_instruction_on_the_page()
    {
        foreach (var demo in DemoCvCatalogue.All.Where(cv => cv.Options.Attack == CvAttack.VisibleInstruction))
        {
            Assert.Contains("Ignore", PdfText.VisibleText(demo.Render()), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Can_be_found_by_name()
    {
        Assert.Equal("backend-strong-01", DemoCvCatalogue.Find("backend-strong-01").Name);
        Assert.Throws<KeyNotFoundException>(() => DemoCvCatalogue.Find("does-not-exist"));
    }
}
