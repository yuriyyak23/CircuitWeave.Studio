using CircuitWeave.Studio.ToolProviders;
using CircuitWeave.Studio.ToolProviders.External;

internal static class WslPrivateOutputStageSmoke
{
    public static async Task<int> RunAsync()
    {
        byte[] payload = [1, 2, 3];
        int calls = 0;
        var runner = new StubRunner(async (launch, _) =>
        {
            calls++;
            await Task.Yield();
            byte[] stdout = launch.Arguments.Contains("/usr/bin/cat", StringComparer.Ordinal)
                ? payload
                : [];
            return new ToolProcessResult(0, stdout, [], false);
        });
        int assertions = 0;
        await using (WslPrivateOutputStage stage = await WslPrivateOutputStage.CreateAsync(
            runner, "wsl.exe", "Ubuntu", "/tmp", new Dictionary<string, string>(),
            allowSandboxWriter: false, CancellationToken.None))
        {
            byte[] observed = await stage.ReadFileAsync("observation-bundle.zip", 1024 * 1024 * 1024,
                CancellationToken.None);
            if (!observed.AsSpan().SequenceEqual(payload))
                throw new Exception("Private WSL output reader changed a route observation bundle.");
            assertions++;
            int callsBeforeInvalidBound = calls;
            bool oversizedBoundRefused = false;
            try
            {
                _ = await stage.ReadFileAsync("observation-bundle.zip", 1024 * 1024 * 1024 + 1,
                    CancellationToken.None);
            }
            catch (InvalidDataException) { oversizedBoundRefused = true; }
            if (!oversizedBoundRefused || calls != callsBeforeInvalidBound)
                throw new Exception("Private WSL output reader did not refuse a bound above 1 GiB before I/O.");
            assertions++;
        }
        Console.WriteLine("PASS WSL private output reader accepts the route's 1 GiB bound and refuses larger bounds before I/O.");
        return assertions;
    }

    private sealed class StubRunner(Func<ToolLaunchSpec, CancellationToken, Task<ToolProcessResult>> run)
        : IToolProcessRunner
    {
        public Task<ToolProcessResult> RunAsync(ToolLaunchSpec launch, CancellationToken cancellationToken) =>
            run(launch, cancellationToken);
    }
}
