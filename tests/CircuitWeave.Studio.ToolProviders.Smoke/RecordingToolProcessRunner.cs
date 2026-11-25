using CircuitWeave.Studio.ToolProviders;

internal sealed class RecordingToolProcessRunner : IToolProcessRunner
{
    private readonly BoundedProcessRunner _inner = new();

    public List<ToolProcessResult> Results { get; } = [];
    public List<ToolLaunchSpec> Launches { get; } = [];

    public async Task<ToolProcessResult> RunAsync(ToolLaunchSpec launch, CancellationToken cancellationToken)
    {
        Launches.Add(launch);
        ToolProcessResult result = await _inner.RunAsync(launch, cancellationToken).ConfigureAwait(false);
        Results.Add(result);
        return result;
    }
}
