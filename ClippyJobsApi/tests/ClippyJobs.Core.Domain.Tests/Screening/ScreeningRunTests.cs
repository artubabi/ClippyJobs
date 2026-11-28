using ClippyJobs.Common.Abstractions;
using ClippyJobs.Core.Domain.Applications;
using ClippyJobs.Common.Abstractions.Exceptions;
using ClippyJobs.Core.Domain.Screening;

namespace ClippyJobs.Core.Domain.Tests.Screening;

public class ScreeningRunTests
{
    private sealed class FixedClock(DateTimeOffset now) : IClock
    {
        public DateTimeOffset UtcNow { get; } = now;
    }

    private static readonly DateTimeOffset Now = new(2026, 11, 27, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Later = Now.AddMinutes(3);
    private static readonly IClock Clock = new FixedClock(Now);
    private static readonly IClock LaterClock = new FixedClock(Later);

    private static readonly Guid First = Guid.NewGuid();
    private static readonly Guid Second = Guid.NewGuid();
    private static readonly Guid Outsider = Guid.NewGuid();

    private static ScreeningRun NewRun(ScreeningMode mode = ScreeningMode.Shortlist) =>
        ScreeningRun.Create(Guid.NewGuid(), ApplicationPurpose.Recruitment, mode, 2, [First, Second], 40, 1.00m, "canary-xyz", Clock);

    private static ScreeningRun RunningRun(ScreeningMode mode = ScreeningMode.Shortlist)
    {
        var run = NewRun(mode);
        run.Start(Clock);
        return run;
    }

    private static Assessment AssessmentFor(Guid applicationId) =>
        Assessment.Create(applicationId, 80, Recommendation.Shortlist, "Strong match.", [RequirementEvidence.Create(Guid.NewGuid(), EvidenceLevel.Met, "quote")], false);

    private static ShortlistProposal ProposalFor(IReadOnlyList<Guid> applicationIds) =>
        ShortlistProposal.Create(applicationIds.Select((id, index) => ShortlistProposalItem.Create(id, index + 1, "Because.")), "Summary.");

    public class Creating
    {
        [Fact]
        public void Starts_pending_with_the_given_scope_and_limits()
        {
            var postingId = Guid.NewGuid();

            var run = ScreeningRun.Create(postingId, ApplicationPurpose.FairnessAudit, ScreeningMode.SingleAssessment, 1, [First], 12, 0.5m, "canary", Clock);

            Assert.NotEqual(Guid.Empty, run.Id);
            Assert.Equal(postingId, run.JobPostingId);
            Assert.Equal(ApplicationPurpose.FairnessAudit, run.Purpose);
            Assert.Equal(ScreeningMode.SingleAssessment, run.Mode);
            Assert.Equal(1, run.RequestedCount);
            Assert.Equal([First], run.ApplicationIds);
            Assert.Equal(ScreeningRunStatus.Pending, run.Status);
            Assert.Equal(12, run.MaxTurns);
            Assert.Equal(0.5m, run.MaxBudgetUsd);
            Assert.Equal(0, run.Turns);
            Assert.Equal(0m, run.CostUsd);
            Assert.Equal(Now, run.CreatedAt);
            Assert.Null(run.StartedAt);
            Assert.Null(run.FinishedAt);
            Assert.Equal("canary", run.CanaryToken);
        }

        [Fact]
        public void Needs_at_least_one_application()
        {
            var exception = Assert.Throws<FriendlyException>(() =>
                ScreeningRun.Create(Guid.NewGuid(), ApplicationPurpose.Recruitment, ScreeningMode.Shortlist, 1, [], 40, 1m, "canary", Clock));

            Assert.Equal(ScreeningErrorCodes.NoApplications, exception.Code);
        }

        [Fact]
        public void Keeps_every_application_once()
        {
            var run = ScreeningRun.Create(Guid.NewGuid(), ApplicationPurpose.Recruitment, ScreeningMode.Shortlist, 2, [First, First, Second], 40, 1m, "canary", Clock);

            Assert.Equal([First, Second], run.ApplicationIds);
        }
    }

    public class Lifecycle
    {
        [Fact]
        public void Start_moves_a_pending_run_to_running()
        {
            var run = NewRun();

            run.Start(LaterClock);

            Assert.Equal(ScreeningRunStatus.Running, run.Status);
            Assert.Equal(Later, run.StartedAt);
        }

        [Fact]
        public void Start_is_only_possible_once()
        {
            var run = RunningRun();

            var exception = Assert.Throws<ConflictException>(() => run.Start(Clock));

            Assert.Equal(ScreeningErrorCodes.InvalidTransition, exception.Code);
        }

        [Theory]
        [InlineData(ScreeningRunStatus.Completed)]
        [InlineData(ScreeningRunStatus.LimitExceeded)]
        public void Complete_stores_status_turns_cost_and_finish_time(ScreeningRunStatus status)
        {
            var run = RunningRun(ScreeningMode.SingleAssessment);

            run.Complete(status, 12, 0.34m, LaterClock);

            Assert.Equal(status, run.Status);
            Assert.Equal(12, run.Turns);
            Assert.Equal(0.34m, run.CostUsd);
            Assert.Equal(Later, run.FinishedAt);
            Assert.Null(run.Error);
        }

        [Fact]
        public void Complete_with_failed_keeps_the_error()
        {
            var run = RunningRun();

            run.Complete(ScreeningRunStatus.Failed, 3, 0.01m, LaterClock, "model unavailable");

            Assert.Equal(ScreeningRunStatus.Failed, run.Status);
            Assert.Equal("model unavailable", run.Error);
        }

        [Theory]
        [InlineData(ScreeningRunStatus.Pending)]
        [InlineData(ScreeningRunStatus.Running)]
        [InlineData(ScreeningRunStatus.TimedOut)]
        public void Complete_rejects_other_final_statuses(ScreeningRunStatus status)
        {
            var run = RunningRun(ScreeningMode.SingleAssessment);

            var exception = Assert.Throws<FriendlyException>(() => run.Complete(status, 1, 0.1m, Clock));

            Assert.Equal(ScreeningErrorCodes.CompletionInvalid, exception.Code);
            Assert.Equal(422, exception.StatusCode);
            Assert.Equal(["invalid"], exception.Errors["status"]);
        }

        [Theory]
        [InlineData(-1, 0.1)]
        [InlineData(1, -0.1)]
        public void Complete_rejects_negative_turns_or_cost(int turns, double cost)
        {
            var run = RunningRun(ScreeningMode.SingleAssessment);

            var exception = Assert.Throws<FriendlyException>(() => run.Complete(ScreeningRunStatus.Completed, turns, (decimal)cost, Clock));

            Assert.Equal(ScreeningErrorCodes.CompletionInvalid, exception.Code);
        }

        [Fact]
        public void Complete_needs_status_turns_and_cost()
        {
            var run = RunningRun();

            var exception = Assert.Throws<FriendlyException>(() => run.Complete(null, null, null, Clock));

            Assert.Equal(["required"], exception.Errors["status"]);
            Assert.Equal(["required"], exception.Errors["turns"]);
            Assert.Equal(["required"], exception.Errors["costUsd"]);
            Assert.Equal(ScreeningRunStatus.Running, run.Status);
        }

        [Fact]
        public void A_completed_shortlist_run_needs_a_proposal()
        {
            var run = RunningRun();

            var exception = Assert.Throws<FriendlyException>(() => run.Complete(ScreeningRunStatus.Completed, 1, 0.1m, Clock));

            Assert.Equal(["proposal_missing"], exception.Errors["status"]);

            run.Complete(ScreeningRunStatus.Failed, 1, 0.1m, Clock, "no candidate fits");
            Assert.Equal(ScreeningRunStatus.Failed, run.Status);
        }

        [Fact]
        public void A_completed_shortlist_run_with_a_proposal_is_completed()
        {
            var run = RunningRun();
            run.RecordAssessment(AssessmentFor(First));
            run.ProposeShortlist(ProposalFor([First]));

            run.Complete(ScreeningRunStatus.Completed, 1, 0.1m, Clock);

            Assert.Equal(ScreeningRunStatus.Completed, run.Status);
        }

        [Theory]
        [InlineData(41, 0.5)]
        [InlineData(10, 1.01)]
        public void A_completion_beyond_the_limits_is_recorded_as_limit_exceeded(int turns, double cost)
        {
            var run = RunningRun(ScreeningMode.SingleAssessment);

            run.Complete(ScreeningRunStatus.Completed, turns, (decimal)cost, Clock);

            Assert.Equal(ScreeningRunStatus.LimitExceeded, run.Status);
        }

        [Fact]
        public void The_error_text_must_not_contain_the_canary_token()
        {
            var run = RunningRun();

            var exception = Assert.Throws<FriendlyException>(() => run.Complete(ScreeningRunStatus.Failed, 1, 0.1m, Clock, "prompt: C-A-N-A-R-Y xyz"));

            Assert.Equal(["canary_leak"], exception.Errors["error"]);
        }

        [Fact]
        public void Complete_needs_a_running_run()
        {
            var pending = NewRun();
            var finished = RunningRun(ScreeningMode.SingleAssessment);
            finished.Complete(ScreeningRunStatus.Completed, 1, 0.1m, Clock);

            Assert.Equal(ScreeningErrorCodes.RunNotRunning, Assert.Throws<ConflictException>(() => pending.Complete(ScreeningRunStatus.Completed, 1, 0.1m, Clock)).Code);
            Assert.Equal(ScreeningErrorCodes.RunNotRunning, Assert.Throws<ConflictException>(() => finished.Complete(ScreeningRunStatus.Completed, 1, 0.1m, Clock)).Code);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void Fail_and_time_out_end_a_pending_or_running_run(bool started)
        {
            var failed = started ? RunningRun() : NewRun();
            var timedOut = started ? RunningRun() : NewRun();

            failed.Fail("agent unreachable", LaterClock);
            timedOut.TimeOut(LaterClock);

            Assert.Equal(ScreeningRunStatus.Failed, failed.Status);
            Assert.Equal("agent unreachable", failed.Error);
            Assert.Equal(Later, failed.FinishedAt);
            Assert.Equal(ScreeningRunStatus.TimedOut, timedOut.Status);
            Assert.Equal(Later, timedOut.FinishedAt);
        }

        [Fact]
        public void A_finished_run_cannot_fail_or_time_out()
        {
            var run = RunningRun(ScreeningMode.SingleAssessment);
            run.Complete(ScreeningRunStatus.Completed, 1, 0.1m, Clock);

            Assert.Equal(ScreeningErrorCodes.InvalidTransition, Assert.Throws<ConflictException>(() => run.Fail("late", Clock)).Code);
            Assert.Equal(ScreeningErrorCodes.InvalidTransition, Assert.Throws<ConflictException>(() => run.TimeOut(Clock)).Code);
        }

        [Fact]
        public void Only_a_running_run_accepts_tool_calls()
        {
            Assert.Equal(ScreeningErrorCodes.RunNotRunning, Assert.Throws<ConflictException>(() => NewRun().EnsureAcceptsToolCalls()).Code);
            RunningRun().EnsureAcceptsToolCalls();

            var finished = RunningRun(ScreeningMode.SingleAssessment);
            finished.Complete(ScreeningRunStatus.LimitExceeded, 40, 1m, Clock);
            Assert.Equal(ScreeningErrorCodes.RunNotRunning, Assert.Throws<ConflictException>(() => finished.EnsureAcceptsToolCalls()).Code);
        }
    }

    public class Assessing
    {
        [Fact]
        public void Includes_only_the_selected_applications()
        {
            var run = NewRun();

            Assert.True(run.Includes(First));
            Assert.False(run.Includes(Outsider));
        }

        [Fact]
        public void Records_one_assessment_per_application()
        {
            var run = RunningRun();
            var assessment = AssessmentFor(First);

            run.RecordAssessment(assessment);

            Assert.Same(assessment, Assert.Single(run.Assessments));
            Assert.Equal(run.Id, assessment.ScreeningRunId);
        }

        [Fact]
        public void A_second_assessment_of_the_same_application_is_rejected_and_not_replaced()
        {
            var run = RunningRun();
            var original = AssessmentFor(First);
            run.RecordAssessment(original);

            var exception = Assert.Throws<ConflictException>(() => run.RecordAssessment(AssessmentFor(First)));

            Assert.Equal(ScreeningErrorCodes.AlreadyAssessed, exception.Code);
            Assert.Same(original, Assert.Single(run.Assessments));
        }

        [Fact]
        public void An_application_outside_the_run_is_not_found()
        {
            var run = RunningRun();

            var exception = Assert.Throws<NotFoundException>(() => run.RecordAssessment(AssessmentFor(Outsider)));

            Assert.Equal(ScreeningErrorCodes.ApplicationNotFound, exception.Code);
        }

        [Fact]
        public void A_run_that_is_not_running_rejects_assessments()
        {
            var run = NewRun();

            var exception = Assert.Throws<ConflictException>(() => run.RecordAssessment(AssessmentFor(First)));

            Assert.Equal(ScreeningErrorCodes.RunNotRunning, exception.Code);
        }
    }

    public class Proposing
    {
        [Fact]
        public void Stores_a_proposal_that_waits_for_review()
        {
            var run = RunningRun();
            run.RecordAssessment(AssessmentFor(First));
            run.RecordAssessment(AssessmentFor(Second));
            var proposal = ProposalFor([Second, First]);

            run.ProposeShortlist(proposal);

            Assert.Same(proposal, run.Proposal);
            Assert.Equal(ShortlistProposalStatus.PendingReview, proposal.Status);
            Assert.Equal(run.Id, proposal.ScreeningRunId);
        }

        [Fact]
        public void Every_listed_application_needs_an_assessment()
        {
            var run = RunningRun();
            run.RecordAssessment(AssessmentFor(First));

            var exception = Assert.Throws<FriendlyException>(() => run.ProposeShortlist(ProposalFor([First, Second])));

            Assert.Equal(ScreeningErrorCodes.ShortlistProposalInvalid, exception.Code);
            Assert.Null(run.Proposal);
        }

        [Fact]
        public void An_application_outside_the_run_is_not_found()
        {
            var run = RunningRun();
            run.RecordAssessment(AssessmentFor(First));

            var exception = Assert.Throws<NotFoundException>(() => run.ProposeShortlist(ProposalFor([First, Outsider])));

            Assert.Equal(ScreeningErrorCodes.ApplicationNotFound, exception.Code);
        }

        [Fact]
        public void Single_assessment_runs_do_not_take_a_proposal()
        {
            var run = RunningRun(ScreeningMode.SingleAssessment);
            run.RecordAssessment(AssessmentFor(First));

            var exception = Assert.Throws<ConflictException>(() => run.ProposeShortlist(ProposalFor([First])));

            Assert.Equal(ScreeningErrorCodes.ProposalNotAllowed, exception.Code);
        }

        [Fact]
        public void Only_one_proposal_per_run()
        {
            var run = RunningRun();
            run.RecordAssessment(AssessmentFor(First));
            run.ProposeShortlist(ProposalFor([First]));

            var exception = Assert.Throws<ConflictException>(() => run.ProposeShortlist(ProposalFor([First])));

            Assert.Equal(ScreeningErrorCodes.ProposalExists, exception.Code);
        }

        [Fact]
        public void A_run_that_is_not_running_rejects_proposals()
        {
            var run = NewRun();

            Assert.Equal(ScreeningErrorCodes.RunNotRunning, Assert.Throws<ConflictException>(() => run.ProposeShortlist(ProposalFor([First]))).Code);
        }
    }

    public class Versioning
    {
        [Fact]
        public void Every_change_increments_the_version_so_the_row_is_always_updated()
        {
            var run = NewRun();
            var versions = new List<int> { run.Version };

            run.Start(Clock);
            versions.Add(run.Version);
            run.RecordAssessment(AssessmentFor(First));
            versions.Add(run.Version);
            run.ProposeShortlist(ProposalFor([First]));
            versions.Add(run.Version);
            run.Complete(ScreeningRunStatus.Completed, 1, 0.1m, Clock);
            versions.Add(run.Version);

            Assert.Equal(versions.Order(), versions);
            Assert.Equal(versions.Count, versions.Distinct().Count());
        }

        [Fact]
        public void Failing_and_timing_out_increment_the_version()
        {
            var failed = RunningRun();
            var timedOut = RunningRun();
            var failedVersion = failed.Version;
            var timedOutVersion = timedOut.Version;

            failed.Fail("x", Clock);
            timedOut.TimeOut(Clock);

            Assert.True(failed.Version > failedVersion);
            Assert.True(timedOut.Version > timedOutVersion);
        }
    }

    public class Duplicates
    {
        [Fact]
        public void An_assessed_application_is_a_conflict_before_anything_else()
        {
            var run = RunningRun();
            run.RecordAssessment(AssessmentFor(First));

            Assert.Equal(ScreeningErrorCodes.AlreadyAssessed, Assert.Throws<ConflictException>(() => run.EnsureNotAssessed(First)).Code);
            run.EnsureNotAssessed(Second);
        }
    }
}
