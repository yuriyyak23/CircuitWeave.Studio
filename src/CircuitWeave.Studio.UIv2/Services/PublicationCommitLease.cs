using CircuitWeave.Studio.Integration;

namespace CircuitWeave.Studio.UIv2.Services;

// The loader's Windows no-write/no-delete handles expire before UI delivery.
// Retain the verified pointer across dispatch and the synchronous state swap.
internal sealed class PublicationCommitLease : IDisposable
{
    private StudioPublicationFiles? _files;
    private int _claimed;
    private PublicationCommitLease() { }
    private CancellationTokenRegistration _pending;
    private int _released;

    // While delivery is queued the operation owns cleanup, including shutdown
    // with an abandoned continuation. Once claimed, only the UI scope releases
    // handles. Cancellation must never unlock a file during the state swap.
    public void Claim(CancellationToken token)
    {
        if (Interlocked.Exchange(ref _claimed, 1) != 0)
            throw new InvalidOperationException("Publication lease was already claimed.");
        _pending.Dispose();
        token.ThrowIfCancellationRequested();
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _released) != 0, this);
    }

    public static Task<PublicationCommitLease> AcquireAsync(StudioWorkspaceSession session,
        CancellationToken token) => Task.Run(async () =>
    {
        var lease = new PublicationCommitLease();
        try
        {
            token.ThrowIfCancellationRequested();
            lease._files = await StudioPublicationFiles.HoldAsync(session, token).ConfigureAwait(false);
            lease._pending = token.UnsafeRegister(static state =>
                ((PublicationCommitLease)state!).Release(), lease);
            return lease;
        }
        catch
        {
            lease.Dispose();
            throw;
        }
    }, token);

    public void Dispose()
    {
        _pending.Dispose();
        Release();
    }

    private void Release()
    {
        if (Interlocked.Exchange(ref _released, 1) != 0) return;
        _files?.Dispose();
    }
}
