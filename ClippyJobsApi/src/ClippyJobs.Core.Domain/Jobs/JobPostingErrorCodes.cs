namespace ClippyJobs.Core.Domain.Jobs;

public static class JobPostingErrorCodes
{
    public const string NotFound = "job_posting.not_found";
    public const string RequirementNotFound = "job_posting.requirement_not_found";
    public const string Closed = "job_posting.closed";
    public const string NotDraft = "job_posting.not_draft";
    public const string NotPublished = "job_posting.not_published";
    public const string NoMandatoryRequirement = "job_posting.no_mandatory_requirement";
}
