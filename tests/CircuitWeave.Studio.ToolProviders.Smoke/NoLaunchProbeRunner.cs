using CircuitWeave.Studio.ToolProviders;

internal sealed class NoLaunchProbeRunner : IToolProcessRunner
{
    public int InvocationCount { get; private set; }

    public Task<ToolProcessResult> RunAsync(ToolLaunchSpec launch, CancellationToken cancellationToken)
    {
        InvocationCount++;
        return Task.FromResult(new ToolProcessResult(0, [], [], false));
    }
}
