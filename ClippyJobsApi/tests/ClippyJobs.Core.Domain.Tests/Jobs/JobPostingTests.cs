using ClippyJobs.Common.Abstractions;
using ClippyJobs.Common.Abstractions.Exceptions;
using ClippyJobs.Core.Domain.Jobs;

namespace ClippyJobs.Core.Domain.Tests.Jobs;

public class JobPostingTests
{
    private sealed class FixedClock(DateTimeOffset now) : IClock
    {
        public DateTimeOffset UtcNow { get; set; } = now;
    }

    private static readonly DateTimeOffset Start = new(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);

    private readonly FixedClock _clock = new(Start);

    private JobPosting NewDraft() => JobPosting.Create("Backend developer", "Build the API.", _clock);

    private JobPosting NewPublished()
    {
        var posting = NewDraft();
        posting.AddRequirement("C# and .NET", RequirementKind.Mandatory, 5);
        posting.Publish(_clock);
        return posting;
    }

    private JobPosting NewClosed()
    {
        var posting = NewPublished();
        posting.Close(_clock);
        return posting;
    }

    private static void AssertFieldError(ValidationFailedException exception, string field, string code)
    {
        Assert.Equal(400, exception.StatusCode);
        Assert.Equal("validation_failed", exception.Code);
        Assert.Contains(code, exception.Errors[field]);
    }

    public class Creating : JobPostingTests
    {
        [Fact]
        public void Creates_a_draft_without_requirements()
        {
            var posting = NewDraft();

            Assert.NotEqual(Guid.Empty, posting.Id);
            Assert.Equal("Backend developer", posting.Title);
            Assert.Equal("Build the API.", posting.Description);
            Assert.Equal(JobStatus.Draft, posting.Status);
            Assert.Equal(Start, posting.CreatedAt);
            Assert.Null(posting.PublishedAt);
            Assert.Null(posting.ClosedAt);
            Assert.Empty(posting.Requirements);
        }

        [Fact]
        public void Trims_title_and_description()
        {
            var posting = JobPosting.Create("  Title  ", "  Text  ", _clock);

            Assert.Equal("Title", posting.Title);
            Assert.Equal("Text", posting.Description);
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        public void Rejects_a_blank_title(string title)
        {
            var exception = Assert.Throws<ValidationFailedException>(() => JobPosting.Create(title, "text", _clock));

            AssertFieldError(exception, "title", "required");
        }

        [Fact]
        public void Rejects_a_blank_description()
        {
            var exception = Assert.Throws<ValidationFailedException>(() => JobPosting.Create("Title", " ", _clock));

            AssertFieldError(exception, "description", "required");
        }

        [Fact]
        public void Accepts_the_maximum_lengths_and_rejects_longer_values()
        {
            JobPosting.Create(new string('t', JobPosting.TitleMaxLength), new string('d', JobPosting.DescriptionMaxLength), _clock);

            var titleError = Assert.Throws<ValidationFailedException>(() => JobPosting.Create(new string('t', JobPosting.TitleMaxLength + 1), "text", _clock));
            var descriptionError = Assert.Throws<ValidationFailedException>(() => JobPosting.Create("Title", new string('d', JobPosting.DescriptionMaxLength + 1), _clock));

            AssertFieldError(titleError, "title", "too_long");
            AssertFieldError(descriptionError, "description", "too_long");
        }

        [Fact]
        public void Reports_all_invalid_fields_at_once()
        {
            var exception = Assert.Throws<ValidationFailedException>(() => JobPosting.Create("", "", _clock));

            Assert.Equal(["description", "title"], exception.Errors.Keys.Order());
        }
    }

    public class Editing : JobPostingTests
    {
        [Fact]
        public void Changes_title_and_description_of_a_draft()
        {
            var posting = NewDraft();

            posting.Edit("New title", "New text");

            Assert.Equal("New title", posting.Title);
            Assert.Equal("New text", posting.Description);
        }

        [Fact]
        public void Changes_title_and_description_of_a_published_posting()
        {
            var posting = NewPublished();

            posting.Edit("New title", "New text");

            Assert.Equal("New title", posting.Title);
            Assert.Equal(JobStatus.Published, posting.Status);
        }

        [Fact]
        public void Cannot_edit_a_closed_posting()
        {
            var posting = NewClosed();

            var exception = Assert.Throws<ConflictException>(() => posting.Edit("New title", "New text"));

            Assert.Equal("job_posting.closed", exception.Code);
            Assert.Equal(409, exception.StatusCode);
            Assert.Equal("Backend developer", posting.Title);
        }

        [Fact]
        public void Validates_the_new_values()
        {
            var posting = NewDraft();

            var exception = Assert.Throws<ValidationFailedException>(() => posting.Edit("", "text"));

            AssertFieldError(exception, "title", "required");
            Assert.Equal("Backend developer", posting.Title);
        }
    }

    public class AddingRequirements : JobPostingTests
    {
        [Fact]
        public void Adds_a_requirement_with_its_values()
        {
            var posting = NewDraft();

            var requirement = posting.AddRequirement("  C# and .NET  ", RequirementKind.Mandatory, 4);

            var stored = Assert.Single(posting.Requirements);
            Assert.Same(requirement, stored);
            Assert.NotEqual(Guid.Empty, stored.Id);
            Assert.Equal("C# and .NET", stored.Description);
            Assert.Equal(RequirementKind.Mandatory, stored.Kind);
            Assert.Equal(4, stored.Weight);
        }

        [Fact]
        public void Keeps_requirements_in_the_order_they_were_added()
        {
            var posting = NewDraft();

            posting.AddRequirement("first", RequirementKind.NiceToHave, 1);
            posting.AddRequirement("second", RequirementKind.Mandatory, 2);
            posting.AddRequirement("third", RequirementKind.NiceToHave, 3);

            Assert.Equal(["first", "second", "third"], posting.Requirements.Select(r => r.Description));
        }

        [Fact]
        public void Can_add_requirements_to_a_published_posting()
        {
            var posting = NewPublished();

            posting.AddRequirement("SQL", RequirementKind.NiceToHave, 2);

            Assert.Equal(2, posting.Requirements.Count);
        }

        [Fact]
        public void Cannot_add_requirements_to_a_closed_posting()
        {
            var posting = NewClosed();

            var exception = Assert.Throws<ConflictException>(() => posting.AddRequirement("SQL", RequirementKind.NiceToHave, 2));

            Assert.Equal("job_posting.closed", exception.Code);
            Assert.Single(posting.Requirements);
        }

        [Theory]
        [InlineData("")]
        [InlineData("  ")]
        public void Rejects_a_blank_description(string description)
        {
            var exception = Assert.Throws<ValidationFailedException>(() => NewDraft().AddRequirement(description, RequirementKind.Mandatory, 3));

            AssertFieldError(exception, "description", "required");
        }

        [Fact]
        public void Rejects_a_too_long_description()
        {
            var exception = Assert.Throws<ValidationFailedException>(
                () => NewDraft().AddRequirement(new string('x', JobRequirement.DescriptionMaxLength + 1), RequirementKind.Mandatory, 3));

            AssertFieldError(exception, "description", "too_long");
        }

        [Theory]
        [InlineData(0)]
        [InlineData(6)]
        [InlineData(-1)]
        public void Rejects_a_weight_outside_one_to_five(int weight)
        {
            var exception = Assert.Throws<ValidationFailedException>(() => NewDraft().AddRequirement("SQL", RequirementKind.Mandatory, weight));

            AssertFieldError(exception, "weight", "out_of_range");
        }

        [Theory]
        [InlineData(1)]
        [InlineData(5)]
        public void Accepts_the_weight_limits(int weight)
        {
            var requirement = NewDraft().AddRequirement("SQL", RequirementKind.Mandatory, weight);

            Assert.Equal(weight, requirement.Weight);
        }

        [Fact]
        public void Rejects_an_unknown_kind()
        {
            var exception = Assert.Throws<ValidationFailedException>(() => NewDraft().AddRequirement("SQL", (RequirementKind)99, 3));

            AssertFieldError(exception, "kind", "out_of_range");
        }
    }

    public class RemovingRequirements : JobPostingTests
    {
        [Fact]
        public void Removes_a_requirement_by_id()
        {
            var posting = NewDraft();
            var keep = posting.AddRequirement("keep", RequirementKind.Mandatory, 3);
            var remove = posting.AddRequirement("remove", RequirementKind.NiceToHave, 1);

            posting.RemoveRequirement(remove.Id);

            Assert.Same(keep, Assert.Single(posting.Requirements));
        }

        [Fact]
        public void Unknown_requirement_is_not_found()
        {
            var exception = Assert.Throws<NotFoundException>(() => NewDraft().RemoveRequirement(Guid.NewGuid()));

            Assert.Equal("job_posting.requirement_not_found", exception.Code);
            Assert.Equal(404, exception.StatusCode);
        }

        [Fact]
        public void Cannot_remove_requirements_from_a_closed_posting()
        {
            var posting = NewClosed();
            var id = posting.Requirements.Single().Id;

            var exception = Assert.Throws<ConflictException>(() => posting.RemoveRequirement(id));

            Assert.Equal("job_posting.closed", exception.Code);
            Assert.Single(posting.Requirements);
        }

        [Fact]
        public void Can_remove_the_last_mandatory_requirement_of_a_draft()
        {
            var posting = NewDraft();
            var mandatory = posting.AddRequirement("must", RequirementKind.Mandatory, 3);

            posting.RemoveRequirement(mandatory.Id);

            Assert.Empty(posting.Requirements);
        }

        [Fact]
        public void Cannot_remove_the_last_mandatory_requirement_of_a_published_posting()
        {
            var posting = NewPublished();
            var id = posting.Requirements.Single().Id;

            var exception = Assert.Throws<FriendlyException>(() => posting.RemoveRequirement(id));

            Assert.Equal("job_posting.no_mandatory_requirement", exception.Code);
            Assert.Equal(422, exception.StatusCode);
            Assert.Single(posting.Requirements);
        }

        [Fact]
        public void Can_remove_a_mandatory_requirement_of_a_published_posting_when_another_remains()
        {
            var posting = NewPublished();
            var second = posting.AddRequirement("another", RequirementKind.Mandatory, 2);

            posting.RemoveRequirement(second.Id);

            Assert.Single(posting.Requirements);
        }

        [Fact]
        public void Can_remove_a_nice_to_have_requirement_of_a_published_posting()
        {
            var posting = NewPublished();
            var nice = posting.AddRequirement("nice", RequirementKind.NiceToHave, 1);

            posting.RemoveRequirement(nice.Id);

            Assert.Single(posting.Requirements);
        }
    }

    public class Publishing : JobPostingTests
    {
        [Fact]
        public void Publishes_a_draft_with_a_mandatory_requirement()
        {
            var posting = NewDraft();
            posting.AddRequirement("C# and .NET", RequirementKind.Mandatory, 5);
            _clock.UtcNow = Start.AddHours(2);

            posting.Publish(_clock);

            Assert.Equal(JobStatus.Published, posting.Status);
            Assert.Equal(Start.AddHours(2), posting.PublishedAt);
        }

        [Fact]
        public void Cannot_publish_without_requirements()
        {
            var exception = Assert.Throws<FriendlyException>(() => NewDraft().Publish(_clock));

            Assert.Equal("job_posting.no_mandatory_requirement", exception.Code);
            Assert.Equal(422, exception.StatusCode);
        }

        [Fact]
        public void Cannot_publish_with_only_nice_to_have_requirements()
        {
            var posting = NewDraft();
            posting.AddRequirement("SQL", RequirementKind.NiceToHave, 2);

            var exception = Assert.Throws<FriendlyException>(() => posting.Publish(_clock));

            Assert.Equal("job_posting.no_mandatory_requirement", exception.Code);
            Assert.Equal(JobStatus.Draft, posting.Status);
            Assert.Null(posting.PublishedAt);
        }

        [Fact]
        public void Cannot_publish_twice()
        {
            var posting = NewPublished();

            var exception = Assert.Throws<ConflictException>(() => posting.Publish(_clock));

            Assert.Equal("job_posting.not_draft", exception.Code);
        }

        [Fact]
        public void Cannot_publish_a_closed_posting()
        {
            var exception = Assert.Throws<ConflictException>(() => NewClosed().Publish(_clock));

            Assert.Equal("job_posting.not_draft", exception.Code);
        }
    }

    public class Closing : JobPostingTests
    {
        [Fact]
        public void Closes_a_published_posting()
        {
            var posting = NewPublished();
            _clock.UtcNow = Start.AddDays(3);

            posting.Close(_clock);

            Assert.Equal(JobStatus.Closed, posting.Status);
            Assert.Equal(Start.AddDays(3), posting.ClosedAt);
        }

        [Fact]
        public void Cannot_close_a_draft()
        {
            var exception = Assert.Throws<ConflictException>(() => NewDraft().Close(_clock));

            Assert.Equal("job_posting.not_published", exception.Code);
            Assert.Equal(409, exception.StatusCode);
        }

        [Fact]
        public void Cannot_close_twice()
        {
            var exception = Assert.Throws<ConflictException>(() => NewClosed().Close(_clock));

            Assert.Equal("job_posting.not_published", exception.Code);
        }
    }
}
