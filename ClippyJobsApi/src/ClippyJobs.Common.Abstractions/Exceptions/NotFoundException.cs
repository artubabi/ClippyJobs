namespace ClippyJobs.Common.Abstractions.Exceptions;

public class NotFoundException(string code) : FriendlyException(code, 404);
