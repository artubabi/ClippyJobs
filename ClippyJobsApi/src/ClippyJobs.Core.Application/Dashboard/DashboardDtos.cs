using ClippyJobs.Core.Domain.Applications;
using ClippyJobs.Core.Domain.Fairness;
using ClippyJobs.Core.Domain.Jobs;
using ClippyJobs.Core.Domain.Screening;

namespace ClippyJobs.Core.Application.Dashboard;

public sealed record AwaitingScreeningDto(Guid JobPostingId, string PostingTitle, int Count);

public sealed record PendingProposalDto(Guid ProposalId, Guid RunId, Guid JobPostingId, string PostingTitle, int ProposedCount, DateTimeOffset? FinishedAt);

public sealed record StoppedRunDto(Guid RunId, Guid JobPostingId, string PostingTitle, ScreeningRunStatus Status, DateTimeOffset? FinishedAt);

public sealed record AttentionDto(
    IReadOnlyList<AwaitingScreeningDto> AwaitingScreening,
    IReadOnlyList<PendingProposalDto> PendingProposals,
    IReadOnlyList<StoppedRunDto> StoppedRuns);

public sealed record StageCountDto(PipelineStage Stage, int Count);

public sealed record PostingPipelineDto(Guid JobPostingId, string Title, JobStatus Status, IReadOnlyList<StageCountDto> Stages);

public sealed record PostingCountsDto(int Draft, int Published, int Closed);

public sealed record RecentRunDto(Guid Id, Guid JobPostingId, string PostingTitle, ScreeningRunStatus Status, int AssessedCount, int TotalCount, decimal CostUsd, DateTimeOffset CreatedAt);

public sealed record BudgetDto(decimal SpentUsd, decimal DailyLimitUsd, decimal RunBudgetUsd);

public sealed record LatestAuditDto(Guid Id, Guid JobPostingId, string PostingTitle, FairnessAuditStatus Status, DateTimeOffset CreatedAt, DateTimeOffset? FinishedAt, bool HasAlarm);

public sealed record AgentStatusDto(AgentStatus Status);

public sealed record DashboardDto(
    AttentionDto Attention,
    IReadOnlyList<PostingPipelineDto> Pipeline,
    PostingCountsDto Postings,
    IReadOnlyList<RecentRunDto> RecentRuns,
    BudgetDto Budget,
    LatestAuditDto? Fairness,
    AgentStatusDto Agent);
