namespace ClippyJobs.TestSupport;

/// <summary>Why a host refuses to start.</summary>
public static class StartupFailure
{
    private const int MaxAttempts = 20;

    /// <summary>
    /// The exception that stopped the start. The application runs on its own thread in the test host: when it fails and disposes its services
    /// before the test host asks for them, the test host reports only an <see cref="ObjectDisposedException"/>. The host did stop then,
    /// but the reason is lost, so it is started again.
    /// </summary>
    /// <param name="start">Creates a new host, starts it and disposes it.</param>
    public static Exception Of(Action start)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                start();
            }
            catch (Exception exception) when (exception is not ObjectDisposedException || attempt == MaxAttempts)
            {
                return exception;
            }
            catch (ObjectDisposedException)
            {
                continue;
            }

            throw new InvalidOperationException("The host started, although it should refuse to.");
        }
    }
}
