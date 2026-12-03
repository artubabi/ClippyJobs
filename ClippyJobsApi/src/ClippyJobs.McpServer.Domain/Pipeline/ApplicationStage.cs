namespace ClippyJobs.McpServer.Domain.Pipeline;

/// <summary>The pipeline stages of the API in pipeline order (arc42 8.1). A test keeps them equal to <c>PipelineStage</c> of Core.</summary>
public enum ApplicationStage
{
    New,
    Assessed,
    Shortlisted,
    Interviewed,
    Offer,
    Rejected,
}
