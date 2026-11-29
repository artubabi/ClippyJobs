using ClippyJobs.Core.Domain.Assistant;

namespace ClippyJobs.Api.IntegrationTests;

/// <summary>Stands in for the agent's assistant and records what the API sent it.</summary>
public sealed class FakeAssistantClient : IAssistantClient
{
    public const string AnswerMarker = "ANSWER-MARKER-b7e3";

    private readonly List<(AssistantQuestion Question, string Token)> _calls = [];

    /// <summary>A failure to play instead of an answer. The test that sets it resets it.</summary>
    public AssistantFailure? Failure { get; set; }

    public IReadOnlyList<(AssistantQuestion Question, string Token)> Calls
    {
        get
        {
            lock (_calls)
            {
                return [.. _calls];
            }
        }
    }

    public Task<AssistantAnswer> AskAsync(AssistantQuestion question, string recruiterToken, CancellationToken cancellationToken)
    {
        lock (_calls)
        {
            _calls.Add((question, recruiterToken));
        }

        return Failure is { } failure
            ? throw new AssistantFailedException(failure)
            : Task.FromResult(new AssistantAnswer(
                $"{AnswerMarker} Two applications wait for screening.",
                [new AssistantSource("page", "Screening", "/recruiter/screening")],
                null,
                3,
                0.04m));
    }
}
