using ClippyJobs.Common.Abstractions;
using ClippyJobs.Core.Domain.Applications;
using ClippyJobs.Core.Domain.Candidates;
using ClippyJobs.Common.Abstractions.Exceptions;
using ClippyJobs.Core.Domain.Jobs;

namespace ClippyJobs.Core.Domain.Tests.Applications;

public class JobApplicationTests
{
    private sealed class FixedClock(DateTimeOffset now) : IClock
    {
        public DateTimeOffset UtcNow { get; } = now;
    }

    private static readonly DateTimeOffset Now = new(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);
    private static readonly IClock Clock = new FixedClock(Now);

    private static JobPosting Draft()
    {
        var posting = JobPosting.Create("Backend developer", "Build the API.", Clock);
        posting.AddRequirement("C# and .NET", RequirementKind.Mandatory, 5);
        return posting;
    }

    private static JobPosting Published()
    {
        var posting = Draft();
        posting.Publish(Clock);
        return posting;
    }

    private static JobPosting Closed()
    {
        var posting = Published();
        posting.Close(Clock);
        return posting;
    }

    private static Candidate CandidateWith(string name)
    {
        var document = CvDocument.Create([1], "text", CvFlags.None);
        document.AttachSanitized("clean", CvFlags.None);
        return Candidate.Register(CvName.Create(name), document, Clock);
    }

    public class Submitting
    {
        [Fact]
        public void Creates_a_new_application_for_a_published_posting()
        {
            var posting = Published();
            var candidate = CandidateWith("backend-strong-01");

            var application = JobApplication.Submit(posting, candidate, ApplicationPurpose.Recruitment, Clock);

            Assert.NotEqual(Guid.Empty, application.Id);
            Assert.Equal(candidate.Id, application.CandidateId);
            Assert.Equal(posting.Id, application.JobPostingId);
            Assert.Equal(ApplicationPurpose.Recruitment, application.Purpose);
            Assert.Equal(PipelineStage.New, application.Stage);
            Assert.Equal(Now, application.SubmittedAt);
            Assert.Matches("^[0-9A-HJKMNP-TV-Z]{10}$", application.ReferenceNumber.Value);
        }

        [Fact]
        public void Every_application_gets_its_own_id_and_reference_number()
        {
            var posting = Published();

            var first = JobApplication.Submit(posting, CandidateWith("a"), ApplicationPurpose.Recruitment, Clock);
            var second = JobApplication.Submit(posting, CandidateWith("b"), ApplicationPurpose.Recruitment, Clock);

            Assert.NotEqual(first.Id, second.Id);
            Assert.NotEqual(first.ReferenceNumber, second.ReferenceNumber);
        }

        [Fact]
        public void A_draft_posting_does_not_accept_recruitment_applications()
        {
            var exception = Assert.Throws<FriendlyException>(() => JobApplication.Submit(Draft(), CandidateWith("a"), ApplicationPurpose.Recruitment, Clock));

            Assert.Equal("application.posting_not_published", exception.Code);
            Assert.Equal(422, exception.StatusCode);
        }

        [Fact]
        public void A_closed_posting_does_not_accept_recruitment_applications()
        {
            var exception = Assert.Throws<FriendlyException>(() => JobApplication.Submit(Closed(), CandidateWith("a"), ApplicationPurpose.Recruitment, Clock));

            Assert.Equal("application.posting_not_published", exception.Code);
        }

        [Theory]
        [InlineData(JobStatus.Draft)]
        [InlineData(JobStatus.Published)]
        [InlineData(JobStatus.Closed)]
        public void Fairness_audit_applications_are_accepted_in_every_posting_state(JobStatus status)
        {
            var posting = status switch
            {
                JobStatus.Draft => Draft(),
                JobStatus.Published => Published(),
                _ => Closed(),
            };

            var application = JobApplication.Submit(posting, CandidateWith("a"), ApplicationPurpose.FairnessAudit, Clock);

            Assert.Equal(ApplicationPurpose.FairnessAudit, application.Purpose);
            Assert.Equal(PipelineStage.New, application.Stage);
        }
    }

    public class ReferenceNumbers
    {
        [Fact]
        public void Generated_numbers_have_ten_characters_from_the_crockford_alphabet()
        {
            for (var index = 0; index < 500; index++)
            {
                Assert.Matches("^[0-9A-HJKMNP-TV-Z]{10}$", ReferenceNumber.Generate().Value);
            }
        }

        [Fact]
        public void Generated_numbers_are_unique_in_a_large_sample()
        {
            var numbers = Enumerable.Range(0, 20_000).Select(_ => ReferenceNumber.Generate().Value).ToList();

            Assert.Equal(numbers.Count, numbers.Distinct().Count());
        }

        [Fact]
        public void Generated_numbers_are_not_sequential()
        {
            var numbers = Enumerable.Range(0, 50).Select(_ => ReferenceNumber.Generate().Value).ToList();

            Assert.NotEqual(numbers.Order(StringComparer.Ordinal), numbers);
        }

        [Fact]
        public void Every_position_uses_many_different_characters()
        {
            var numbers = Enumerable.Range(0, 3_000).Select(_ => ReferenceNumber.Generate().Value).ToList();

            for (var position = 0; position < 10; position++)
            {
                Assert.True(numbers.Select(number => number[position]).Distinct().Count() >= 28, $"position {position}");
            }
        }

        [Theory]
        [InlineData("7K3M9XQ2PD")]
        [InlineData("0000000000")]
        [InlineData("ZZZZZZZZZZ")]
        public void Valid_numbers_are_parsed(string value)
        {
            Assert.Equal(value, ReferenceNumber.Parse(value).Value);
        }

        [Theory]
        [InlineData("")]
        [InlineData("7K3M9XQ2P")]
        [InlineData("7K3M9XQ2PDD")]
        [InlineData("7k3m9xq2pd")]
        [InlineData("7K3M9XQ2PI")]
        [InlineData("7K3M9XQ2PL")]
        [InlineData("7K3M9XQ2PO")]
        [InlineData("7K3M9XQ2PU")]
        [InlineData("7K3M-XQ2PD")]
        public void Invalid_numbers_are_rejected(string value)
        {
            Assert.Throws<ArgumentException>(() => ReferenceNumber.Parse(value));
        }

        [Fact]
        public void Equal_numbers_are_equal()
        {
            Assert.Equal(ReferenceNumber.Parse("7K3M9XQ2PD"), ReferenceNumber.Parse("7K3M9XQ2PD"));
            Assert.Equal("7K3M9XQ2PD", ReferenceNumber.Parse("7K3M9XQ2PD").ToString());
        }
    }
}
