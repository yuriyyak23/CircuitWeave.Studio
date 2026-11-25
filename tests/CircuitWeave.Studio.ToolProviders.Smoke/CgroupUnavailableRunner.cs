using CircuitWeave.Studio.ToolProviders;

internal sealed class CgroupUnavailableRunner : IToolProcessRunner
{
    public List<ToolLaunchSpec> Launches { get; } = [];

    public Task<ToolProcessResult> RunAsync(ToolLaunchSpec launch, CancellationToken cancellationToken)
    {
        Launches.Add(launch);
        // Simulate a guest whose cgroup controller/helper is unavailable. The
        // second call is the host's separate cleanup of a group that was never created.
        ToolProcessResult result = Launches.Count == 1
            ? new ToolProcessResult(125, [], "cgroup controller unavailable"u8.ToArray(), false)
            : new ToolProcessResult(0, [], [], false);
        return Task.FromResult(result);
    }
}
