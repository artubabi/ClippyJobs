namespace ClippyJobs.Core.Domain.Exceptions;

/// <summary>A requested resource does not exist (HTTP 404).</summary>
public class NotFoundException(string code) : FriendlyException(code, 404);
