namespace ClippyJobs.Core.Domain.Exceptions;

public class ConflictException(string code) : FriendlyException(code, 409);
