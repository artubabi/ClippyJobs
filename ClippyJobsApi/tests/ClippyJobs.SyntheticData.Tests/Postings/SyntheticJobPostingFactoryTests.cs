using ClippyJobs.Core.Domain.Abstractions;
using ClippyJobs.Core.Domain.Jobs;
using ClippyJobs.SyntheticData.Cv;
using ClippyJobs.SyntheticData.Dictionaries;
using ClippyJobs.SyntheticData.Postings;

namespace ClippyJobs.SyntheticData.Tests.Postings;

public class SyntheticJobPostingFactoryTests
{
    private sealed class FixedClock : IClock
    {
        public DateTimeOffset UtcNow { get; } = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    }

    [Fact]
    public void Creates_a_posting_for_every_role_with_unique_titles()
    {
        var postings = SyntheticJobPostingFactory.Create();

        Assert.Equal(["Backend .NET Developer", "Frontend Angular Developer", "Data Analyst"], postings.Select(posting => posting.Title));
        Assert.Equal(Enum.GetValues<SyntheticRole>(), postings.Select(posting => posting.Role));
    }

    [Fact]
    public void Every_posting_has_mandatory_and_nice_to_have_requirements()
    {
        Assert.All(SyntheticJobPostingFactory.Create(), posting =>
        {
            Assert.InRange(posting.Requirements.Count(requirement => requirement.Kind == RequirementKind.Mandatory), 2, 4);
            Assert.InRange(posting.Requirements.Count(requirement => requirement.Kind == RequirementKind.NiceToHave), 1, 4);
        });
    }

    [Fact]
    public void Postings_are_valid_for_the_domain_and_can_be_published()
    {
        foreach (var posting in SyntheticJobPostingFactory.Create())
        {
            var entity = JobPosting.Create(posting.Title, posting.Description, new FixedClock());
            foreach (var requirement in posting.Requirements)
            {
                entity.AddRequirement(requirement.Description, requirement.Kind, requirement.Weight);
            }

            entity.Publish(new FixedClock());

            Assert.Equal(JobStatus.Published, entity.Status);
            Assert.Equal(posting.Requirements.Count, entity.Requirements.Count);
        }
    }

    [Fact]
    public void Mandatory_requirements_match_the_skills_that_strong_cvs_have()
    {
        foreach (var posting in SyntheticJobPostingFactory.Create())
        {
            var definition = SyntheticDictionaries.Default.Role(posting.Role);
            var strong = new SyntheticCvGenerator(1).Generate(new SyntheticCvProfile(posting.Role, MatchLevel.Strong));

            Assert.Equal(definition.Mandatory.Select(requirement => requirement.Text), posting.Requirements.Where(requirement => requirement.Kind == RequirementKind.Mandatory).Select(requirement => requirement.Description));
            Assert.All(definition.MandatorySkills, skill => Assert.Contains(skill, strong.Skills));
        }
    }
}
