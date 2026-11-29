using System.Threading.Channels;

namespace ClippyJobs.Core.Application.Fairness;

/// <summary>
/// The in-process hand-over from <see cref="FairnessAuditService"/> to the hosted background service of the API, which runs the audits one at a
/// time (arc42 5.2.10). It holds the single audit slot of this process and the cancellation of the audit in it.
/// </summary>
public sealed class FairnessAuditDispatcher : IDisposable
{
    private readonly Channel<Guid> _channel = Channel.CreateUnbounded<Guid>(new UnboundedChannelOptions { SingleReader = true });
    private readonly Lock _gate = new();
    private Guid? _current;
    private CancellationTokenSource? _cancellation;

    /// <summary>
    /// Takes the single audit slot for the audit before it is stored, so that the end of interrupted audits never mistakes it for a left-over.
    /// False when an audit is being started, waits or runs.
    /// </summary>
    public bool TryReserve(Guid auditId)
    {
        lock (_gate)
        {
            if (_current is not null)
            {
                return false;
            }

            _current = auditId;
            _cancellation = new CancellationTokenSource();
            return true;
        }
    }

    /// <summary>Hands the stored audit to the background service.</summary>
    public void Enqueue(Guid auditId) => _channel.Writer.TryWrite(auditId);

    public bool IsTracked(Guid auditId)
    {
        lock (_gate)
        {
            return _current == auditId;
        }
    }

    /// <summary>Requests the cancellation of the audit. False when this process does not hold it.</summary>
    public bool TryCancel(Guid auditId)
    {
        CancellationTokenSource? cancellation;
        lock (_gate)
        {
            cancellation = _current == auditId ? _cancellation : null;
        }

        if (cancellation is null)
        {
            return false;
        }

        try
        {
            cancellation.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // The audit ended in the meantime.
        }

        return true;
    }

    public CancellationToken CancellationOf(Guid auditId)
    {
        lock (_gate)
        {
            return _current == auditId && _cancellation is not null ? _cancellation.Token : CancellationToken.None;
        }
    }

    /// <summary>Frees the slot once the audit has ended, or when its start failed before <see cref="Enqueue"/>.</summary>
    public void Complete(Guid auditId)
    {
        lock (_gate)
        {
            if (_current != auditId)
            {
                return;
            }

            _cancellation?.Dispose();
            _cancellation = null;
            _current = null;
        }
    }

    public IAsyncEnumerable<Guid> ReadAllAsync(CancellationToken cancellationToken) => _channel.Reader.ReadAllAsync(cancellationToken);

    public void Dispose()
    {
        lock (_gate)
        {
            _cancellation?.Dispose();
            _cancellation = null;
        }
    }
}
