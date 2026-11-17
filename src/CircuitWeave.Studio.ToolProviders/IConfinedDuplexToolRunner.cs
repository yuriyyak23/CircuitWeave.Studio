namespace CircuitWeave.Studio.ToolProviders;

/// <summary>
/// Trusted host broker for a duplex native process. An implementation owns the process,
/// bounded stderr draining, stream lifetime and cleanup, and must enforce filesystem,
/// network and child-process isolation before invoking the callback. It must stop the
/// process when cancellation is signalled or the callback returns or throws. It must
/// reject output quota violations and failed process termination.
/// </summary>
/// <remarks>
/// Studio supplies no default implementation. A mocked implementation establishes
/// neither OS confinement nor compatibility with a real language server.
/// </remarks>
public interface IConfinedDuplexToolRunner
{
    Task RunAsync(ToolLaunchSpec launch,
        Func<Stream, Stream, CancellationToken, Task> session,
        CancellationToken cancellationToken);
}
