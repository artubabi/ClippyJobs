namespace ClippyJobs.Core.Domain.Applications;

public static class PipelineErrorCodes
{
    public const string NotFound = "pipeline.application_not_found";
    public const string TransitionNotAllowed = "pipeline.transition_not_allowed";
    public const string ReasonRequired = "pipeline.reason_required";
    public const string ReasonTooLong = "pipeline.reason_too_long";
    public const string ChangedConcurrently = "pipeline.changed_concurrently";
    public const string RecruiterOnly = "pipeline.recruiter_only";
}
