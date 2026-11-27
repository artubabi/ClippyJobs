namespace ClippyJobs.Core.Domain.Screening;

public static class ScreeningErrorCodes
{
    public const string RunNotFound = "screening.run_not_found";
    public const string RunNotRunning = "screening.run_not_running";
    public const string InvalidTransition = "screening.invalid_transition";
    public const string ApplicationNotFound = "screening.application_not_found";
    public const string AlreadyAssessed = "screening.already_assessed";
    public const string NoApplications = "screening.no_applications";
    public const string ProposalNotAllowed = "screening.proposal_not_allowed";
    public const string ProposalExists = "screening.proposal_exists";
    public const string CompletionInvalid = "screening.completion_invalid";
    public const string ChangedConcurrently = "screening.changed_concurrently";
    public const string InvalidCount = "screening.invalid_count";
    public const string DailyBudgetExceeded = "screening.daily_budget_exceeded";
    public const string NothingToScreen = "screening.nothing_to_screen";
    public const string AgentUnavailable = "screening.agent_unavailable";
    public const string AssessmentInvalid = "assessment.invalid";
    public const string ShortlistProposalInvalid = "shortlist_proposal.invalid";
    public const string ShortlistNotFound = "shortlist.not_found";
    public const string ShortlistAlreadyDecided = "shortlist.already_decided";
    public const string ShortlistRecruiterOnly = "shortlist.recruiter_only";
    public const string ShortlistSelectionInvalid = "shortlist.selection_invalid";
    public const string ShortlistRunNotFinished = "shortlist.run_not_finished";
    public const string ShortlistReasonRequired = "shortlist.reason_required";
    public const string ShortlistReasonTooLong = "shortlist.reason_too_long";
}
