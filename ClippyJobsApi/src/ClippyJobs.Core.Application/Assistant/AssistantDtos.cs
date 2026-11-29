namespace ClippyJobs.Core.Application.Assistant;

public sealed record AssistantMessageDto(string? Role, string? Content);

public sealed record AssistantChatRequest(IReadOnlyList<AssistantMessageDto?>? Messages, string? Language);

public sealed record AssistantSourceDto(string Kind, string Label, string Target);

public sealed record AssistantChatResponse(string Answer, IReadOnlyList<AssistantSourceDto> Sources, string? Limit);
