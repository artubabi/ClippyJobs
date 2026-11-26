using ClippyJobs.SyntheticData.Cv;
using ClippyJobs.SyntheticData.Text;

namespace ClippyJobs.SyntheticData.Tests.Text;

public class PolishTextTests
{
    [Theory]
    [InlineData("Pracowa{łem|łam} w firmie", Gender.Male, "Pracowałem w firmie")]
    [InlineData("Pracowa{łem|łam} w firmie", Gender.Female, "Pracowałam w firmie")]
    [InlineData("Programist{a|ka} backend", Gender.Male, "Programista backend")]
    [InlineData("Programist{a|ka} backend", Gender.Female, "Programistka backend")]
    [InlineData("Analit{yk|yczka} danych", Gender.Female, "Analityczka danych")]
    [InlineData("Asystent{|ka} biura", Gender.Male, "Asystent biura")]
    [InlineData("Asystent{|ka} biura", Gender.Female, "Asystentka biura")]
    public void Selects_the_grammatical_form_for_the_gender(string template, Gender gender, string expected)
    {
        Assert.Equal(expected, PolishText.Gendered(template, gender));
    }

    [Fact]
    public void Handles_several_groups_and_leaves_text_without_groups_unchanged()
    {
        Assert.Equal("Zaprojektowałam i wdrożyłam API", PolishText.Gendered("Zaprojektowa{łem|łam} i wdroży{łem|łam} API", Gender.Female));
        Assert.Equal("Bez form", PolishText.Gendered("Bez form", Gender.Female));
    }

    [Fact]
    public void Keeps_placeholders_without_alternatives()
    {
        Assert.Equal("Używam {skill}", PolishText.Gendered("Używam {skill}", Gender.Male));
    }

    [Theory]
    [InlineData(1, "1 rok")]
    [InlineData(2, "2 lata")]
    [InlineData(4, "4 lata")]
    [InlineData(5, "5 lat")]
    [InlineData(11, "11 lat")]
    [InlineData(12, "12 lat")]
    [InlineData(14, "14 lat")]
    [InlineData(22, "22 lata")]
    [InlineData(25, "25 lat")]
    [InlineData(0, "0 lat")]
    public void Declines_years(int years, string expected)
    {
        Assert.Equal(expected, PolishText.Years(years));
    }

    [Fact]
    public void Joins_items_naturally()
    {
        Assert.Equal("C#", PolishText.JoinList(["C#"]));
        Assert.Equal("C# i SQL", PolishText.JoinList(["C#", "SQL"]));
        Assert.Equal("C#, SQL i Docker", PolishText.JoinList(["C#", "SQL", "Docker"]));
    }
}
