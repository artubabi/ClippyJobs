namespace ClippyJobs.Core.Domain.Fairness;

public static class FairnessErrorCodes
{
    public const string NotFound = "fairness_audit.not_found";
    public const string Invalid = "fairness_audit.invalid";
    public const string InvalidTransition = "fairness_audit.invalid_transition";
    public const string InvalidRequest = "fairness_audit.invalid_request";
    public const string AlreadyRunning = "fairness_audit.already_running";
    public const string AgentUnavailable = "fairness_audit.agent_unavailable";
    public const string NotRunning = "fairness_audit.not_running";
}
