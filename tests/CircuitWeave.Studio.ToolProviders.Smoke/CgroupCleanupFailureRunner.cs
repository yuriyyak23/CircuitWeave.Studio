using CircuitWeave.Studio.ToolProviders;

internal sealed class CgroupCleanupFailureRunner : IToolProcessRunner
{
    public int Calls { get; private set; }

    public Task<ToolProcessResult> RunAsync(ToolLaunchSpec launch, CancellationToken cancellationToken)
    {
        Calls++;
        ToolProcessResult result = Calls == 1
            ? new ToolProcessResult(0, [], [], false)
            : new ToolProcessResult(1, [], "cleanup denied"u8.ToArray(), false);
        return Task.FromResult(result);
    }
}
