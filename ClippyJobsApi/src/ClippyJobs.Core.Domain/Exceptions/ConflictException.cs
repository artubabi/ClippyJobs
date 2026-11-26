namespace ClippyJobs.Core.Domain.Exceptions;

/// <summary>The request conflicts with the current state of a resource (HTTP 409).</summary>
public class ConflictException(string code) : FriendlyException(code, 409);
