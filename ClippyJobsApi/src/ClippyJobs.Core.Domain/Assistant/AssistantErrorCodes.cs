namespace ClippyJobs.Core.Domain.Assistant;

public static class AssistantErrorCodes
{
    public const string InvalidRequest = "assistant.invalid_request";
    public const string AgentUnavailable = "assistant.agent_unavailable";
    public const string ToolsUnavailable = "assistant.tools_unavailable";
    public const string TokenExchangeFailed = "assistant.token_exchange_failed";
    public const string AnswerWithheld = "assistant.answer_withheld";
    public const string Timeout = "assistant.timeout";
}
