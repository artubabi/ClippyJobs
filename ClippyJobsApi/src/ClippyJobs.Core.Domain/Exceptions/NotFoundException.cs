namespace ClippyJobs.Core.Domain.Exceptions;

public class NotFoundException(string code) : FriendlyException(code, 404);
