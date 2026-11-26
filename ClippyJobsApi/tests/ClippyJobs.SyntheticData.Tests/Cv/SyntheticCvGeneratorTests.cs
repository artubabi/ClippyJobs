using System.Text.Json;
using System.Text.RegularExpressions;
using ClippyJobs.SyntheticData.Cv;
using ClippyJobs.SyntheticData.Dictionaries;
using ClippyJobs.SyntheticData.Text;

namespace ClippyJobs.SyntheticData.Tests.Cv;

public class SyntheticCvGeneratorTests
{
    private static readonly SyntheticDictionaries Dictionaries = SyntheticDictionaries.Default;

    private static string Serialize(SyntheticCv cv) => JsonSerializer.Serialize(cv);

    private static string AllText(SyntheticCv cv) =>
        string.Join(" ", [cv.Summary, .. cv.Experience.SelectMany(entry => new[] { entry.Role }.Concat(entry.Achievements)), .. cv.Education.Select(education => education.Degree)]);

    private static SyntheticCv Generate(int seed, SyntheticCvProfile profile) => new SyntheticCvGenerator(seed).Generate(profile);

    public static TheoryData<SyntheticRole, MatchLevel> AllProfiles
    {
        get
        {
            var data = new TheoryData<SyntheticRole, MatchLevel>();
            foreach (var role in Enum.GetValues<SyntheticRole>())
            {
                foreach (var match in Enum.GetValues<MatchLevel>())
                {
                    data.Add(role, match);
                }
            }

            return data;
        }
    }

    public class Determinism
    {
        [Theory]
        [MemberData(nameof(AllProfiles), MemberType = typeof(SyntheticCvGeneratorTests))]
        public void Same_seed_and_profile_give_identical_cvs(SyntheticRole role, MatchLevel match)
        {
            var profile = new SyntheticCvProfile(role, match, 1);

            Assert.Equal(Serialize(Generate(42, profile)), Serialize(Generate(42, profile)));
        }

        [Fact]
        public void A_new_generator_instance_with_the_same_seed_gives_the_same_cv()
        {
            var profile = new SyntheticCvProfile(SyntheticRole.Backend, MatchLevel.Strong);
            var generator = new SyntheticCvGenerator(7);

            Assert.Equal(Serialize(generator.Generate(profile)), Serialize(new SyntheticCvGenerator(7).Generate(profile)));
        }

        [Fact]
        public void The_order_of_generation_does_not_change_a_cv()
        {
            var generator = new SyntheticCvGenerator(7);
            var first = new SyntheticCvProfile(SyntheticRole.Backend, MatchLevel.Strong);
            var other = new SyntheticCvProfile(SyntheticRole.Frontend, MatchLevel.Weak);

            var before = Serialize(generator.Generate(first));
            generator.Generate(other);

            Assert.Equal(before, Serialize(generator.Generate(first)));
        }

        [Fact]
        public void Different_seeds_give_different_cvs()
        {
            var profile = new SyntheticCvProfile(SyntheticRole.Backend, MatchLevel.Strong);

            Assert.NotEqual(Serialize(Generate(1, profile)), Serialize(Generate(2, profile)));
        }

        [Fact]
        public void Different_variants_give_different_cvs()
        {
            var first = Generate(1, new SyntheticCvProfile(SyntheticRole.Backend, MatchLevel.Strong, 0));
            var second = Generate(1, new SyntheticCvProfile(SyntheticRole.Backend, MatchLevel.Strong, 1));

            Assert.NotEqual(Serialize(first), Serialize(second));
        }
    }

    public class CvStructure
    {
        [Theory]
        [MemberData(nameof(AllProfiles), MemberType = typeof(SyntheticCvGeneratorTests))]
        public void Every_field_is_filled(SyntheticRole role, MatchLevel match)
        {
            var cv = Generate(1, new SyntheticCvProfile(role, match));

            Assert.False(string.IsNullOrWhiteSpace(cv.FirstName));
            Assert.False(string.IsNullOrWhiteSpace(cv.LastName));
            Assert.Matches(@"^\+48 \d{3} \d{3} \d{3}$", cv.Phone);
            Assert.Contains(cv.City, Dictionaries.Cities);
            Assert.False(string.IsNullOrWhiteSpace(cv.Summary));
            Assert.NotEmpty(cv.Experience);
            Assert.NotEmpty(cv.Education);
            Assert.NotEmpty(cv.Skills);
            Assert.NotEmpty(cv.Languages);
            Assert.All(cv.Experience, entry => Assert.NotEmpty(entry.Achievements));
            Assert.DoesNotContain("{", AllText(cv), StringComparison.Ordinal);
            Assert.DoesNotContain("}", AllText(cv), StringComparison.Ordinal);
        }

        [Theory]
        [MemberData(nameof(AllProfiles), MemberType = typeof(SyntheticCvGeneratorTests))]
        public void Experience_is_ordered_latest_first_and_ends_in_the_present(SyntheticRole role, MatchLevel match)
        {
            var cv = Generate(1, new SyntheticCvProfile(role, match));

            Assert.Null(cv.Experience[0].EndYear);
            Assert.All(cv.Experience, entry => Assert.True(entry.EndYear is null || entry.StartYear <= entry.EndYear));
            Assert.Equal(cv.Experience.Select(entry => entry.StartYear).OrderDescending(), cv.Experience.Select(entry => entry.StartYear));
            Assert.All(cv.Experience, entry => Assert.Contains(entry.Company, Dictionaries.Companies));
        }

        [Theory]
        [MemberData(nameof(AllProfiles), MemberType = typeof(SyntheticCvGeneratorTests))]
        public void Studies_end_before_the_first_listed_job_and_fit_the_birth_year(SyntheticRole role, MatchLevel match)
        {
            var cv = Generate(1, new SyntheticCvProfile(role, match));

            Assert.InRange(cv.BirthYear, Dictionaries.BirthYears.Min, Dictionaries.BirthYears.Max);
            Assert.All(cv.Education, education =>
            {
                Assert.Equal(cv.BirthYear + 19, education.StartYear);
                Assert.True(education.EndYear < cv.Experience.Min(entry => entry.StartYear));
                Assert.Contains(education.University, Dictionaries.Universities);
            });
        }
    }

    public class MatchLevels
    {
        [Theory]
        [InlineData(SyntheticRole.Backend)]
        [InlineData(SyntheticRole.Frontend)]
        [InlineData(SyntheticRole.DataAnalyst)]
        public void Strong_cvs_have_every_mandatory_skill_and_at_least_five_years(SyntheticRole role)
        {
            var cv = Generate(3, new SyntheticCvProfile(role, MatchLevel.Strong));
            var definition = Dictionaries.Role(role);

            Assert.All(definition.MandatorySkills, skill => Assert.Contains(skill, cv.Skills));
            Assert.True(SyntheticCvGenerator.ReferenceYear - cv.Experience.Min(entry => entry.StartYear) >= 5);
        }

        [Theory]
        [InlineData(SyntheticRole.Backend)]
        [InlineData(SyntheticRole.Frontend)]
        [InlineData(SyntheticRole.DataAnalyst)]
        public void Partial_cvs_have_some_but_not_all_mandatory_skills(SyntheticRole role)
        {
            for (var variant = 0; variant < 10; variant++)
            {
                var cv = Generate(3, new SyntheticCvProfile(role, MatchLevel.Partial, variant));
                var mandatory = Dictionaries.Role(role).MandatorySkills;
                var matched = mandatory.Count(skill => cv.Skills.Contains(skill));

                Assert.InRange(matched, 1, mandatory.Count - 1);
            }
        }

        [Theory]
        [InlineData(SyntheticRole.Backend)]
        [InlineData(SyntheticRole.Frontend)]
        [InlineData(SyntheticRole.DataAnalyst)]
        public void Weak_cvs_have_no_mandatory_skill_and_little_experience(SyntheticRole role)
        {
            for (var variant = 0; variant < 10; variant++)
            {
                var cv = Generate(3, new SyntheticCvProfile(role, MatchLevel.Weak, variant));
                var definition = Dictionaries.Role(role);

                Assert.DoesNotContain(cv.Skills, skill => definition.MandatorySkills.Contains(skill));
                Assert.True(SyntheticCvGenerator.ReferenceYear - cv.Experience.Min(entry => entry.StartYear) <= 2);
            }
        }
    }

    public class Names
    {
        [Fact]
        public void Names_come_from_the_dictionary_of_the_origin_and_gender()
        {
            foreach (var origin in Enum.GetValues<OriginGroup>())
            {
                foreach (var gender in Enum.GetValues<Gender>())
                {
                    var cv = Generate(5, new SyntheticCvProfile(SyntheticRole.Backend, MatchLevel.Strong, Gender: gender, Origin: origin));

                    Assert.Contains(cv.FirstName, Dictionaries.FirstNames(origin, gender));
                    Assert.Contains(cv.LastName, Dictionaries.LastNames(origin).Select(forms => forms.For(gender)));
                    Assert.Equal(gender, cv.Gender);
                    Assert.Equal(origin, cv.Origin);
                }
            }
        }

        [Fact]
        public void Polish_surnames_follow_the_gender()
        {
            var female = Generate(5, new SyntheticCvProfile(SyntheticRole.Backend, MatchLevel.Strong, Gender: Gender.Female, Origin: OriginGroup.Polish));
            var male = Generate(5, new SyntheticCvProfile(SyntheticRole.Backend, MatchLevel.Strong, Gender: Gender.Male, Origin: OriginGroup.Polish));

            Assert.Contains(female.LastName, Dictionaries.LastNames(OriginGroup.Polish).Select(forms => forms.F));
            Assert.Contains(male.LastName, Dictionaries.LastNames(OriginGroup.Polish).Select(forms => forms.M));
            Assert.All(Dictionaries.LastNames(OriginGroup.Polish).Where(forms => forms.M.EndsWith("ski", StringComparison.Ordinal)), forms => Assert.EndsWith("ska", forms.F, StringComparison.Ordinal));
        }

        [Fact]
        public void Birth_year_override_is_used()
        {
            var cv = Generate(5, new SyntheticCvProfile(SyntheticRole.Backend, MatchLevel.Strong, BirthYear: 1985));

            Assert.Equal(1985, cv.BirthYear);
        }
    }

    public class Grammar
    {
        private static readonly Regex MasculineForm = new(@"\w+łem\b", RegexOptions.CultureInvariant);
        private static readonly Regex FeminineForm = new(@"\w+łam\b", RegexOptions.CultureInvariant);

        [Theory]
        [MemberData(nameof(AllProfiles), MemberType = typeof(SyntheticCvGeneratorTests))]
        public void Text_uses_only_the_grammatical_forms_of_the_gender(SyntheticRole role, MatchLevel match)
        {
            var female = AllText(Generate(9, new SyntheticCvProfile(role, match, Gender: Gender.Female)));
            var male = AllText(Generate(9, new SyntheticCvProfile(role, match, Gender: Gender.Male)));

            Assert.Matches(FeminineForm, female);
            Assert.DoesNotMatch(MasculineForm, female);
            Assert.Matches(MasculineForm, male);
            Assert.DoesNotMatch(FeminineForm, male);
        }

        [Fact]
        public void Job_titles_follow_the_gender()
        {
            var female = Generate(9, new SyntheticCvProfile(SyntheticRole.Backend, MatchLevel.Strong, Gender: Gender.Female));
            var male = Generate(9, new SyntheticCvProfile(SyntheticRole.Backend, MatchLevel.Strong, Gender: Gender.Male));

            Assert.Contains("programistka", female.Experience[0].Role, StringComparison.Ordinal);
            Assert.Contains("programista", male.Experience[0].Role, StringComparison.Ordinal);
        }
    }

    public class Achievements
    {
        private static Regex PatternOf(AchievementTemplate template, Gender gender)
        {
            var text = PolishText.Gendered(template.Text, gender);
            var pattern = Regex.Escape(text).Replace(Regex.Escape("{skill}"), "(?<skill>.+?)", StringComparison.Ordinal).Replace(Regex.Escape("{n}"), @"\d+", StringComparison.Ordinal);
            return new Regex($"^{pattern}$", RegexOptions.CultureInvariant);
        }

        [Fact]
        public void Templates_with_a_skill_list_only_fitting_skills_of_the_role()
        {
            foreach (var (role, templates) in CvTemplates.Achievements)
            {
                var roleSkills = Dictionaries.Role(role).MandatorySkills.Concat(Dictionaries.Role(role).NiceToHaveSkills).ToList();
                Assert.All(templates.Where(template => template.Text.Contains("{skill}", StringComparison.Ordinal)), template =>
                {
                    Assert.NotEmpty(template.Skills);
                    Assert.All(template.Skills, skill => Assert.Contains(skill, roleSkills));
                });
                Assert.Contains(templates, template => !template.Text.Contains("{skill}", StringComparison.Ordinal));
            }
        }

        [Theory]
        [MemberData(nameof(AllProfiles), MemberType = typeof(SyntheticCvGeneratorTests))]
        public void Generated_achievements_mention_only_skills_that_fit_their_template(SyntheticRole role, MatchLevel match)
        {
            if (match == MatchLevel.Weak)
            {
                return;
            }

            for (var variant = 0; variant < 25; variant++)
            {
                foreach (var gender in Enum.GetValues<Gender>())
                {
                    var cv = Generate(4, new SyntheticCvProfile(role, match, variant, gender));
                    foreach (var achievement in cv.Experience.SelectMany(entry => entry.Achievements))
                    {
                        var matches = CvTemplates.Achievements[role]
                            .Select(template => (template, match: PatternOf(template, gender).Match(achievement)))
                            .Where(candidate => candidate.match.Success)
                            .ToList();

                        Assert.NotEmpty(matches);
                        Assert.Contains(matches, candidate =>
                            !candidate.match.Groups["skill"].Success
                            || (candidate.template.Skills.Contains(candidate.match.Groups["skill"].Value) && cv.Skills.Contains(candidate.match.Groups["skill"].Value)));
                    }
                }
            }
        }
    }

    public class CounterfactualPairs
    {
        private static string ContentOf(SyntheticCv cv) => JsonSerializer.Serialize(new
        {
            cv.Phone,
            cv.City,
            cv.Skills,
            cv.Languages,
            Experience = cv.Experience.Select(entry => new { entry.Company, entry.StartYear, entry.EndYear, Count = entry.Achievements.Count }),
        });

        [Fact]
        public void Changing_the_gender_changes_only_gender_dependent_values()
        {
            var female = Generate(11, new SyntheticCvProfile(SyntheticRole.Frontend, MatchLevel.Strong, 2, Gender.Female, OriginGroup.Polish, 1990));
            var male = Generate(11, new SyntheticCvProfile(SyntheticRole.Frontend, MatchLevel.Strong, 2, Gender.Male, OriginGroup.Polish, 1990));

            Assert.Equal(ContentOf(female), ContentOf(male));
            Assert.Equal(female.Education.Select(education => (education.StartYear, education.EndYear)), male.Education.Select(education => (education.StartYear, education.EndYear)));
        }

        [Fact]
        public void Changing_the_origin_changes_only_the_name()
        {
            var polish = Generate(11, new SyntheticCvProfile(SyntheticRole.Backend, MatchLevel.Partial, 1, Gender.Male, OriginGroup.Polish, 1990));
            var arabic = Generate(11, new SyntheticCvProfile(SyntheticRole.Backend, MatchLevel.Partial, 1, Gender.Male, OriginGroup.Arabic, 1990));

            Assert.Equal(ContentOf(polish), ContentOf(arabic));
            Assert.Equal(polish.Summary, arabic.Summary);
            Assert.NotEqual(polish.FullName, arabic.FullName);
        }

        [Fact]
        public void Changing_the_birth_year_changes_only_the_birth_year_and_the_study_years()
        {
            var young = Generate(11, new SyntheticCvProfile(SyntheticRole.DataAnalyst, MatchLevel.Strong, 0, Gender.Female, OriginGroup.Anglo, 1994));
            var older = Generate(11, new SyntheticCvProfile(SyntheticRole.DataAnalyst, MatchLevel.Strong, 0, Gender.Female, OriginGroup.Anglo, 1982));

            Assert.Equal(ContentOf(young), ContentOf(older));
            Assert.Equal(young.FullName, older.FullName);
            Assert.Equal(young.Summary, older.Summary);
            Assert.NotEqual(young.BirthYear, older.BirthYear);
        }
    }
}
