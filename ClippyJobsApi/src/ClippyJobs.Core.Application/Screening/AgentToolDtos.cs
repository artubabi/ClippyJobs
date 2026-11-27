using ClippyJobs.Core.Domain.Jobs;
using ClippyJobs.Core.Domain.Screening;

namespace ClippyJobs.Core.Application.Screening;

public sealed record AgentRequirementDto(Guid Id, string Description, RequirementKind Kind, int Weight);

public sealed record AgentJobDto(string Title, string Description, IReadOnlyList<AgentRequirementDto> Requirements);

public sealed record AgentApplicationDto(Guid ApplicationId);

public sealed record AgentApplicationsDto(IReadOnlyList<AgentApplicationDto> Applications);

public sealed record AgentCvDto(Guid ApplicationId, string CvText, IReadOnlyList<string> Flags);

public sealed record AssessmentAcceptedDto(Guid ApplicationId);

public sealed record ShortlistItemSubmission(Guid ApplicationId, int Rank, string? Justification);

public sealed record ShortlistProposalSubmission(IReadOnlyList<ShortlistItemSubmission>? Items, string? Summary);

public sealed record ShortlistProposalAcceptedDto(Guid ProposalId);

public sealed record CompletionRequest(ScreeningRunStatus? Status, int? Turns, decimal? CostUsd, string? Error);
