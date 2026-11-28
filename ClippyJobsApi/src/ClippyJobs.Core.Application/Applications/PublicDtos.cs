using ClippyJobs.Core.Domain.Jobs;

namespace ClippyJobs.Core.Application.Applications;

public sealed record PublicRequirementDto(string Description, RequirementKind Kind);

public sealed record PublicJobPostingSummaryDto(Guid Id, string Title, string Description);

public sealed record PublicJobPostingDto(Guid Id, string Title, string Description, IReadOnlyList<PublicRequirementDto> Requirements);

public sealed record PublicCvDto(string CvName);

public sealed record PublicCvAvailabilityDto(string CvName, bool AlreadyApplied);

public sealed record ApplicationSubmissionResult(string ReferenceNumber);
