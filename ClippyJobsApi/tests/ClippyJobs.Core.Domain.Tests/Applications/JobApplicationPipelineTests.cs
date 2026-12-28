using ClippyJobs.Common.Abstractions;
using ClippyJobs.Core.Domain.Applications;
using ClippyJobs.Core.Domain.Auditing;
using ClippyJobs.Core.Domain.Candidates;
using ClippyJobs.Common.Abstractions.Exceptions;
using ClippyJobs.Core.Domain.Jobs;

namespace ClippyJobs.Core.Domain.Tests.Applications;

public class JobApplicationPipelineTests
{
    private sealed class FixedClock : IClock
    {
        public DateTimeOffset UtcNow { get; } = new(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);
    }

    private static readonly IClock Clock = new FixedClock();

    private static readonly PipelineStage[] AllStages = Enum.GetValues<PipelineStage>();

    private static JobApplication InStage(PipelineStage target)
    {
        var posting = JobPosting.Create("Backend developer", "Build the API.", Clock);
        posting.AddRequirement("C# and .NET", RequirementKind.Mandatory, 5);
        posting.Publish(Clock);
        var document = CvDocument.Create([1], "text", CvFlags.None);
        document.AttachSanitized("clean", CvFlags.None);
        var candidate = Candidate.Register(CvName.Create("backend-strong-01"), document, Clock);
        var application = JobApplication.Submit(posting, candidate, ApplicationPurpose.Recruitment, Clock);

        switch (target)
        {
            case PipelineStage.Assessed:
                application.MarkAssessed();
                break;
            case PipelineStage.Shortlisted:
                application.Shortlist(Actor.Recruiter);
                break;
            case PipelineStage.Interviewed:
                application.Shortlist(Actor.Recruiter);
                application.MoveTo(PipelineStage.Interviewed, Actor.Recruiter);
                break;
            case PipelineStage.Offer:
                application.Shortlist(Actor.Recruiter);
                application.MoveTo(PipelineStage.Interviewed, Actor.Recruiter);
                application.MoveTo(PipelineStage.Offer, Actor.Recruiter);
                break;
            case PipelineStage.Rejected:
                application.Reject(Actor.Recruiter, "Not a fit");
                break;
        }

        Assert.Equal(target, application.Stage);
        return application;
    }

    private static void AssertCode(string code, Action action) =>
        Assert.Equal(code, Assert.ThrowsAny<FriendlyException>(action).Code);

    public class MarkingAssessed
    {
        [Fact]
        public void Moves_a_new_application_to_assessed()
        {
            var application = InStage(PipelineStage.New);

            application.MarkAssessed();

            Assert.Equal(PipelineStage.Assessed, application.Stage);
        }

        [Theory]
        [InlineData(PipelineStage.Assessed)]
        [InlineData(PipelineStage.Shortlisted)]
        [InlineData(PipelineStage.Interviewed)]
        [InlineData(PipelineStage.Offer)]
        [InlineData(PipelineStage.Rejected)]
        public void Leaves_every_other_stage_unchanged(PipelineStage stage)
        {
            var application = InStage(stage);

            application.MarkAssessed();

            Assert.Equal(stage, application.Stage);
        }
    }

    public class Shortlisting
    {
        [Theory]
        [InlineData(PipelineStage.New)]
        [InlineData(PipelineStage.Assessed)]
        public void A_recruiter_shortlists_a_new_or_assessed_application(PipelineStage stage)
        {
            var application = InStage(stage);

            application.Shortlist(Actor.Recruiter);

            Assert.Equal(PipelineStage.Shortlisted, application.Stage);
        }

        [Theory]
        [InlineData(PipelineStage.Shortlisted)]
        [InlineData(PipelineStage.Interviewed)]
        [InlineData(PipelineStage.Offer)]
        [InlineData(PipelineStage.Rejected)]
        public void Is_not_allowed_from_later_stages(PipelineStage stage)
        {
            var application = InStage(stage);

            AssertCode(PipelineErrorCodes.TransitionNotAllowed, () => application.Shortlist(Actor.Recruiter));
            Assert.Equal(stage, application.Stage);
        }

        [Theory]
        [InlineData(Actor.Agent)]
        [InlineData(Actor.Auditor)]
        [InlineData(Actor.Candidate)]
        [InlineData(Actor.System)]
        public void Only_the_recruiter_may_shortlist(Actor actor)
        {
            var application = InStage(PipelineStage.Assessed);

            var exception = Assert.ThrowsAny<FriendlyException>(() => application.Shortlist(actor));

            Assert.Equal(PipelineErrorCodes.RecruiterOnly, exception.Code);
            Assert.Equal(403, exception.StatusCode);
            Assert.Equal(PipelineStage.Assessed, application.Stage);
        }
    }

    public class Moving
    {
        public static TheoryData<PipelineStage, PipelineStage> Allowed => new()
        {
            { PipelineStage.Shortlisted, PipelineStage.Interviewed },
            { PipelineStage.Interviewed, PipelineStage.Offer },
        };

        public static TheoryData<PipelineStage, PipelineStage> Forbidden
        {
            get
            {
                var data = new TheoryData<PipelineStage, PipelineStage>();
                foreach (var from in AllStages)
                {
                    foreach (var to in AllStages.Where(to => !IsAllowedMove(from, to)))
                    {
                        data.Add(from, to);
                    }
                }

                return data;
            }
        }

        private static bool IsAllowedMove(PipelineStage from, PipelineStage to) =>
            (from, to) is (PipelineStage.Shortlisted, PipelineStage.Interviewed)
                or (PipelineStage.Interviewed, PipelineStage.Offer);

        [Theory]
        [MemberData(nameof(Allowed))]
        public void Follows_the_moves_that_are_not_shortlisting_or_rejecting(PipelineStage from, PipelineStage to)
        {
            var application = InStage(from);

            application.MoveTo(to, Actor.Recruiter);

            Assert.Equal(to, application.Stage);
        }

        [Theory]
        [MemberData(nameof(Forbidden))]
        public void Rejects_every_other_transition_including_shortlisting_rejection_and_assessment(PipelineStage from, PipelineStage to)
        {
            var application = InStage(from);

            var reasonBefore = application.RejectionReason;

            AssertCode(PipelineErrorCodes.TransitionNotAllowed, () => application.MoveTo(to, Actor.Recruiter));
            Assert.Equal(from, application.Stage);
            Assert.Equal(reasonBefore, application.RejectionReason);
        }

        [Theory]
        [InlineData(Actor.Agent)]
        [InlineData(Actor.Auditor)]
        [InlineData(Actor.Candidate)]
        [InlineData(Actor.System)]
        public void Only_the_recruiter_may_move(Actor actor)
        {
            var application = InStage(PipelineStage.Shortlisted);

            AssertCode(PipelineErrorCodes.RecruiterOnly, () => application.MoveTo(PipelineStage.Interviewed, actor));
            Assert.Equal(PipelineStage.Shortlisted, application.Stage);
        }
    }

    public class Rejecting
    {
        public static TheoryData<PipelineStage> NonTerminal => new()
        {
            PipelineStage.New,
            PipelineStage.Assessed,
            PipelineStage.Shortlisted,
            PipelineStage.Interviewed,
        };

        [Theory]
        [MemberData(nameof(NonTerminal))]
        public void A_recruiter_rejects_from_every_non_terminal_stage_and_the_reason_is_audited(PipelineStage stage)
        {
            var application = InStage(stage);

            application.Reject(Actor.Recruiter, "Missing the mandatory experience");

            Assert.Equal(PipelineStage.Rejected, application.Stage);
            Assert.Equal("Missing the mandatory experience", application.RejectionReason);
            Assert.Equal("Missing the mandatory experience", ((IHasAuditReason)application).AuditReason);
        }

        [Fact]
        public void The_reason_is_trimmed()
        {
            var application = InStage(PipelineStage.New);

            application.Reject(Actor.Recruiter, "  Not a fit \n");

            Assert.Equal("Not a fit", application.RejectionReason);
        }

        [Theory]
        [InlineData(PipelineStage.Offer)]
        [InlineData(PipelineStage.Rejected)]
        public void Is_not_allowed_from_a_terminal_stage(PipelineStage stage)
        {
            var application = InStage(stage);
            var reasonBefore = application.RejectionReason;

            AssertCode(PipelineErrorCodes.TransitionNotAllowed, () => application.Reject(Actor.Recruiter, "Changed my mind"));
            Assert.Equal(stage, application.Stage);
            Assert.Equal(reasonBefore, application.RejectionReason);
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("\t\n")]
        public void Requires_a_reason(string reason)
        {
            var application = InStage(PipelineStage.Assessed);

            AssertCode(PipelineErrorCodes.ReasonRequired, () => application.Reject(Actor.Recruiter, reason));
            Assert.Equal(PipelineStage.Assessed, application.Stage);
            Assert.Null(application.RejectionReason);
        }

        [Fact]
        public void Limits_the_length_of_the_reason()
        {
            var application = InStage(PipelineStage.New);

            AssertCode(PipelineErrorCodes.ReasonTooLong, () => application.Reject(Actor.Recruiter, new string('x', JobApplication.MaxReasonLength + 1)));
            application.Reject(Actor.Recruiter, new string('x', JobApplication.MaxReasonLength));

            Assert.Equal(PipelineStage.Rejected, application.Stage);
        }

        [Theory]
        [InlineData(Actor.Agent)]
        [InlineData(Actor.Auditor)]
        [InlineData(Actor.Candidate)]
        [InlineData(Actor.System)]
        public void Only_the_recruiter_may_reject(Actor actor)
        {
            var application = InStage(PipelineStage.Assessed);

            var exception = Assert.ThrowsAny<FriendlyException>(() => application.Reject(actor, "A perfectly good reason"));

            Assert.Equal(PipelineErrorCodes.RecruiterOnly, exception.Code);
            Assert.Equal(403, exception.StatusCode);
            Assert.Equal(PipelineStage.Assessed, application.Stage);
            Assert.Null(application.RejectionReason);
        }

        [Fact]
        public void The_actor_is_checked_before_the_reason()
        {
            var application = InStage(PipelineStage.New);

            AssertCode(PipelineErrorCodes.RecruiterOnly, () => application.Reject(Actor.Agent, string.Empty));
        }
    }

    public class Unshortlisting
    {
        [Theory]
        [InlineData(true, PipelineStage.Assessed)]
        [InlineData(false, PipelineStage.New)]
        public void Goes_back_to_assessed_with_an_assessment_and_to_new_without(bool hasAssessment, PipelineStage expected)
        {
            var application = InStage(PipelineStage.Shortlisted);

            application.Unshortlist(Actor.Recruiter, hasAssessment, null);

            Assert.Equal(expected, application.Stage);
        }

        [Theory]
        [InlineData(PipelineStage.New)]
        [InlineData(PipelineStage.Assessed)]
        [InlineData(PipelineStage.Interviewed)]
        [InlineData(PipelineStage.Offer)]
        [InlineData(PipelineStage.Rejected)]
        public void Is_not_allowed_from_any_other_stage(PipelineStage stage)
        {
            foreach (var hasAssessment in new[] { true, false })
            {
                var application = InStage(stage);

                AssertCode(PipelineErrorCodes.TransitionNotAllowed, () => application.Unshortlist(Actor.Recruiter, hasAssessment, "Too early"));
                Assert.Equal(stage, application.Stage);
            }
        }

        [Theory]
        [InlineData(Actor.Agent)]
        [InlineData(Actor.Auditor)]
        [InlineData(Actor.Candidate)]
        [InlineData(Actor.System)]
        public void Only_the_recruiter_may_step_back(Actor actor)
        {
            var application = InStage(PipelineStage.Shortlisted);

            var exception = Assert.ThrowsAny<FriendlyException>(() => application.Unshortlist(actor, true, null));

            Assert.Equal(PipelineErrorCodes.RecruiterOnly, exception.Code);
            Assert.Equal(403, exception.StatusCode);
            Assert.Equal(PipelineStage.Shortlisted, application.Stage);
        }

        [Fact]
        public void The_reason_is_trimmed_and_audited_but_not_stored_as_a_rejection_reason()
        {
            var application = InStage(PipelineStage.Shortlisted);

            application.Unshortlist(Actor.Recruiter, true, "  Shortlisted by mistake \n");

            Assert.Equal("Shortlisted by mistake", ((IHasAuditReason)application).AuditReason);
            Assert.Null(application.RejectionReason);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public void The_reason_is_optional(string? reason)
        {
            var application = InStage(PipelineStage.Shortlisted);

            application.Unshortlist(Actor.Recruiter, false, reason);

            Assert.Equal(PipelineStage.New, application.Stage);
            Assert.Null(((IHasAuditReason)application).AuditReason);
        }

        [Fact]
        public void Limits_the_length_of_the_reason()
        {
            var application = InStage(PipelineStage.Shortlisted);

            AssertCode(PipelineErrorCodes.ReasonTooLong, () => application.Unshortlist(Actor.Recruiter, true, new string('x', JobApplication.MaxReasonLength + 1)));
            Assert.Equal(PipelineStage.Shortlisted, application.Stage);

            application.Unshortlist(Actor.Recruiter, true, new string('x', JobApplication.MaxReasonLength));
            Assert.Equal(PipelineStage.Assessed, application.Stage);
        }

        [Fact]
        public void A_stepped_back_application_can_be_shortlisted_again()
        {
            var application = InStage(PipelineStage.Shortlisted);
            application.Unshortlist(Actor.Recruiter, true, "Wait for the interview slots");

            application.Shortlist(Actor.Recruiter);

            Assert.Equal(PipelineStage.Shortlisted, application.Stage);
            Assert.Null(((IHasAuditReason)application).AuditReason);
        }

        [Fact]
        public void A_stepped_back_new_application_can_be_assessed_again()
        {
            var application = InStage(PipelineStage.Shortlisted);
            application.Unshortlist(Actor.Recruiter, false, null);

            application.MarkAssessed();

            Assert.Equal(PipelineStage.Assessed, application.Stage);
        }

        [Theory]
        [InlineData(PipelineStage.New)]
        [InlineData(PipelineStage.Assessed)]
        public void Moving_cannot_be_used_to_step_back(PipelineStage target)
        {
            var application = InStage(PipelineStage.Shortlisted);

            AssertCode(PipelineErrorCodes.TransitionNotAllowed, () => application.MoveTo(target, Actor.Recruiter));
            Assert.Equal(PipelineStage.Shortlisted, application.Stage);
        }
    }

    public class TerminalStages
    {
        [Theory]
        [InlineData(PipelineStage.Offer)]
        [InlineData(PipelineStage.Rejected)]
        public void Cannot_change_in_any_way(PipelineStage stage)
        {
            var application = InStage(stage);

            application.MarkAssessed();
            AssertCode(PipelineErrorCodes.TransitionNotAllowed, () => application.Shortlist(Actor.Recruiter));
            foreach (var target in AllStages)
            {
                AssertCode(PipelineErrorCodes.TransitionNotAllowed, () => application.MoveTo(target, Actor.Recruiter));
            }

            Assert.Equal(stage, application.Stage);
        }

        [Fact]
        public void A_transition_failure_is_a_conflict_and_a_missing_right_is_forbidden()
        {
            var application = InStage(PipelineStage.Offer);

            Assert.Equal(409, Assert.ThrowsAny<FriendlyException>(() => application.Shortlist(Actor.Recruiter)).StatusCode);
            Assert.Equal(403, Assert.ThrowsAny<FriendlyException>(() => application.Shortlist(Actor.Agent)).StatusCode);
        }
    }

    public class Reason
    {
        [Fact]
        public void Is_empty_until_the_application_is_rejected()
        {
            var application = InStage(PipelineStage.Shortlisted);

            Assert.Null(((IHasAuditReason)application).AuditReason);
        }

        [Fact]
        public void Belongs_to_the_rejection_only_and_not_to_later_changes()
        {
            var application = InStage(PipelineStage.Shortlisted);
            application.Unshortlist(Actor.Recruiter, true, "Shortlisted by mistake");

            application.Reject(Actor.Recruiter, "Not a fit");

            Assert.Equal("Not a fit", ((IHasAuditReason)application).AuditReason);
        }
    }
}
