using CircuitWeave.Studio.ToolProviders;

internal sealed class IcarusCgroupOomProbeRunner : IToolProcessRunner
{
    private readonly BoundedProcessRunner _inner = new();
    public int Calls { get; private set; }
    public string CleanupOutput { get; private set; } = "";

    public async Task<ToolProcessResult> RunAsync(ToolLaunchSpec launch, CancellationToken cancellationToken)
    {
        Calls++;
        ToolProcessResult result = await _inner.RunAsync(launch, cancellationToken).ConfigureAwait(false);
        if (launch.Arguments.Any(argument => argument.Contains("memory.events", StringComparison.Ordinal)))
            CleanupOutput = result.StdoutText;
        return result;
    }
}

