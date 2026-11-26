namespace ClippyJobs.Core.Domain.Auditing;

public interface ICurrentActorAccessor
{
    Actor Current { get; }
}
