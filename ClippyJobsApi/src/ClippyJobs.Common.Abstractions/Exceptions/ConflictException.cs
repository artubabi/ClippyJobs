namespace ClippyJobs.Common.Abstractions.Exceptions;

public class ConflictException(string code) : FriendlyException(code, 409);
