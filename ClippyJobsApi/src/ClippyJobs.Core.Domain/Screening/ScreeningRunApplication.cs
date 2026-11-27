namespace ClippyJobs.Core.Domain.Screening;

public class ScreeningRunApplication
{
    private ScreeningRunApplication()
    {
    }

    internal ScreeningRunApplication(Guid screeningRunId, Guid applicationId)
    {
        ScreeningRunId = screeningRunId;
        ApplicationId = applicationId;
    }

    public Guid ScreeningRunId { get; private set; }

    public Guid ApplicationId { get; private set; }
}
