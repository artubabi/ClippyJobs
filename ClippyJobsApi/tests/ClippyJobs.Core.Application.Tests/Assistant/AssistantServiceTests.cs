using ClippyJobs.Common.Abstractions.Exceptions;
using ClippyJobs.Core.Application.Assistant;
using ClippyJobs.Core.Application.Screening;
using ClippyJobs.Core.Domain.Assistant;
using ClippyJobs.Core.Domain.Screening;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ClippyJobs.Core.Application.Tests.Assistant;

public class AssistantServiceTests
{
    private const string Token = "recruiter-token-for-the-assistant";
    private const string McpToken = "exchanged-token-for-the-mcp-server";
    private const string QuestionMarker = "QUESTION-MARKER-9e21";
    private const string AnswerMarker = "ANSWER-MARKER-0c4d";

    private sealed class FakeAgent(AgentStatus status) : IAgentClient
    {
        public Task StartRunAsync(Guid runId, ScreeningMode mode, string canaryToken, AgentRunLimits limits, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<AgentStatus> GetStatusAsync(CancellationToken cancellationToken) => Task.FromResult(status);
    }

    private sealed class FakeAssistant : IAssistantClient
    {
        public AssistantFailure? Failure { get; init; }

        public List<(AssistantQuestion Question, string Token)> Calls { get; } = [];

        public Task<AssistantAnswer> AskAsync(AssistantQuestion question, string mcpToken, CancellationToken cancellationToken)
        {
            Calls.Add((question, mcpToken));
            return Failure is { } failure
                ? throw new AssistantFailedException(failure)
                : Task.FromResult(new AssistantAnswer(AnswerMarker, [new AssistantSource("page", "Pipeline", "/recruiter/pipeline")], "turns", 8, 0.21m));
        }
    }

    private sealed class FakeTokenExchange : IAssistantTokenExchange
    {
        public bool Fails { get; init; }

        public List<string> Subjects { get; } = [];

        public Task<string> ForMcpServerAsync(string recruiterToken, CancellationToken cancellationToken)
        {
            Subjects.Add(recruiterToken);
            return Fails ? throw new AssistantFailedException(AssistantFailure.TokenExchangeFailed) : Task.FromResult(McpToken);
        }
    }

    private sealed class CapturingLogger : ILogger<AssistantService>
    {
        public List<string> Lines { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Lines.Add($"{formatter(state, exception)} {state}");
    }

    private static AssistantChatRequest Question(string content = QuestionMarker, string role = "user", string? language = "en") =>
        new([new AssistantMessageDto(role, content)], language);

    private static AssistantService Service(FakeAssistant assistant, AgentStatus status = AgentStatus.Ready, CapturingLogger? logger = null, FakeTokenExchange? exchange = null) =>
        new(assistant, exchange ?? new FakeTokenExchange(), new AgentStatusService(new FakeAgent(status)), Options.Create(new AssistantOptions()), logger ?? new CapturingLogger());

    [Fact]
    public async Task Forwards_the_question_with_the_exchanged_token_and_returns_answer_sources_and_limit()
    {
        var assistant = new FakeAssistant();
        var exchange = new FakeTokenExchange();

        var answer = await Service(assistant, exchange: exchange).AskAsync(
            new AssistantChatRequest([new("user", "First"), new("assistant", "Reply"), new("user", "Second")], "pl"),
            Token,
            CancellationToken.None);

        var (question, token) = Assert.Single(assistant.Calls);
        Assert.Equal([Token], exchange.Subjects);
        Assert.Equal(McpToken, token);
        Assert.Equal("pl", question.Language);
        Assert.Equal(90 - AssistantOptions.AgentMarginSeconds, question.TimeoutSeconds);
        Assert.Equal(["user", "assistant", "user"], question.Messages.Select(message => message.Role));
        Assert.Equal(AnswerMarker, answer.Answer);
        Assert.Equal("/recruiter/pipeline", Assert.Single(answer.Sources).Target);
        Assert.Equal("turns", answer.Limit);
    }

    public static TheoryData<AssistantChatRequest, string, string> InvalidRequests() => new()
    {
        { new AssistantChatRequest(null, "en"), "messages", "required" },
        { new AssistantChatRequest([], "en"), "messages", "required" },
        { new AssistantChatRequest([.. Enumerable.Repeat(new AssistantMessageDto("user", "q"), 21)], "en"), "messages", "too_many" },
        { Question(role: "system"), "messages[0].role", "invalid" },
        { Question(content: " "), "messages[0].content", "required" },
        { Question(content: new string('x', 2001)), "messages[0].content", "too_long" },
        { Question(role: "assistant"), "messages", "last_must_be_user" },
        { new AssistantChatRequest([null], "en"), "messages[0].role", "invalid" },
        { Question(language: "de"), "language", "invalid" },
        { Question(language: null), "language", "invalid" },
    };

    [Theory]
    [MemberData(nameof(InvalidRequests))]
    public async Task An_invalid_request_is_refused_before_the_agent_is_asked(AssistantChatRequest request, string field, string code)
    {
        var assistant = new FakeAssistant();

        var exception = await Assert.ThrowsAsync<FriendlyException>(() => Service(assistant).AskAsync(request, Token, CancellationToken.None));

        Assert.Equal((AssistantErrorCodes.InvalidRequest, 422), (exception.Code, exception.StatusCode));
        Assert.Contains(code, exception.Errors[field]);
        Assert.Empty(assistant.Calls);
    }

    [Theory]
    [InlineData(AgentStatus.NotConfigured)]
    [InlineData(AgentStatus.Unreachable)]
    public async Task An_agent_that_cannot_work_is_unavailable_without_a_question(AgentStatus status)
    {
        var assistant = new FakeAssistant();

        var exception = await Assert.ThrowsAsync<FriendlyException>(() => Service(assistant, status).AskAsync(Question(), Token, CancellationToken.None));

        Assert.Equal((AssistantErrorCodes.AgentUnavailable, 502), (exception.Code, exception.StatusCode));
        Assert.Empty(assistant.Calls);
    }

    [Fact]
    public async Task Without_an_exchanged_token_the_agent_is_not_asked()
    {
        var assistant = new FakeAssistant();
        var logger = new CapturingLogger();

        var exception = await Assert.ThrowsAsync<FriendlyException>(() =>
            Service(assistant, logger: logger, exchange: new FakeTokenExchange { Fails = true }).AskAsync(Question(), Token, CancellationToken.None));

        Assert.Equal((AssistantErrorCodes.TokenExchangeFailed, 502), (exception.Code, exception.StatusCode));
        Assert.Empty(assistant.Calls);
        Assert.DoesNotContain(Token, Assert.Single(logger.Lines), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(AssistantFailure.AgentUnavailable, AssistantErrorCodes.AgentUnavailable, 502)]
    [InlineData(AssistantFailure.ToolsUnavailable, AssistantErrorCodes.ToolsUnavailable, 502)]
    [InlineData(AssistantFailure.AnswerWithheld, AssistantErrorCodes.AnswerWithheld, 502)]
    [InlineData(AssistantFailure.Timeout, AssistantErrorCodes.Timeout, 504)]
    public async Task A_failure_of_the_agent_maps_to_its_code(AssistantFailure failure, string code, int status)
    {
        var exception = await Assert.ThrowsAsync<FriendlyException>(() =>
            Service(new FakeAssistant { Failure = failure }).AskAsync(Question(), Token, CancellationToken.None));

        Assert.Equal((code, status), (exception.Code, exception.StatusCode));
    }

    [Theory]
    [InlineData(5, false)]
    [InlineData(6, true)]
    [InlineData(115, true)]
    [InlineData(116, false)]
    [InlineData(120, false)]
    public void The_wait_for_the_agent_stays_above_the_agents_limit_and_below_nginx(int seconds, bool valid)
    {
        var options = new AssistantOptions { RequestTimeoutSeconds = seconds };

        var ok = System.ComponentModel.DataAnnotations.Validator.TryValidateObject(
            options, new System.ComponentModel.DataAnnotations.ValidationContext(options), [], validateAllProperties: true);

        Assert.Equal(valid, ok);
        Assert.True(!valid || options.AgentTimeoutSeconds is > 0 and < AssistantOptions.NginxReadTimeoutSeconds);
    }

    [Theory]
    [InlineData(21, 2000)]
    [InlineData(20, 2001)]
    [InlineData(0, 2000)]
    public void The_conversation_limits_cannot_exceed_what_the_agent_accepts(int messages, int length)
    {
        var options = new AssistantOptions { MaxMessages = messages, MaxMessageLength = length };

        Assert.False(System.ComponentModel.DataAnnotations.Validator.TryValidateObject(
            options, new System.ComponentModel.DataAnnotations.ValidationContext(options), [], validateAllProperties: true));
    }

    [Fact]
    public async Task A_failed_question_logs_its_cost_as_unknown_not_zero()
    {
        var logger = new CapturingLogger();

        await Assert.ThrowsAsync<FriendlyException>(() =>
            Service(new FakeAssistant { Failure = AssistantFailure.Timeout }, logger: logger).AskAsync(Question(), Token, CancellationToken.None));

        var line = Assert.Single(logger.Lines);
        Assert.Contains("assistant.timeout", line, StringComparison.Ordinal);
        Assert.DoesNotContain(" 0 USD", line, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Only_metadata_is_logged()
    {
        var logger = new CapturingLogger();

        await Service(new FakeAssistant(), logger: logger).AskAsync(Question(), Token, CancellationToken.None);

        var line = Assert.Single(logger.Lines);
        Assert.Contains("limit_turns", line, StringComparison.Ordinal);
        Assert.Contains("8 turns", line, StringComparison.Ordinal);
        Assert.DoesNotContain(QuestionMarker, line, StringComparison.Ordinal);
        Assert.DoesNotContain(AnswerMarker, line, StringComparison.Ordinal);
        Assert.DoesNotContain(Token, line, StringComparison.Ordinal);
        Assert.DoesNotContain(McpToken, line, StringComparison.Ordinal);
    }
}
