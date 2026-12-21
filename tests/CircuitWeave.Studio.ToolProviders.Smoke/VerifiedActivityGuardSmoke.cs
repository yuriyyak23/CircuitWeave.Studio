using CircuitWeave.Studio.ToolProviders;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.ToolProviders.External;

// Synthetic input verifies rejection before any external tool is started.
internal static class VerifiedActivityGuardSmoke
{
    internal static async Task RunAsync()
    {
        var yosys = new YosysWslRuntimeProfile("Ubuntu", @"C:\synthetic", "", new Dictionary<string, string>(), "");
        var road = new OpenRoadWslRuntimeProfile("Ubuntu", @"C:\synthetic", "", "", "", "", "", "", "", "", "", "");
        var activity = new OpenRoadPowerActivitySnapshot([1, 2, 3], new string('a', 64),
            new string('b', 64), new string('c', 64));
        var runner = new OpenRoadWslPhysicalRun();
        async Task Expect(ToolRunStatus status, OpenRoadPowerActivitySnapshot input, bool approved,
            CancellationToken token = default)
        {
            var result = await runner.RunVerifiedPowerExperimentAsync(yosys, road, new byte[] { 1 },
                new string('d', 64), input, approved, token);
            if (result.Status != status || !result.ActivityReceiptBytes.IsEmpty || !result.ActivityVcdBytes.IsEmpty)
                throw new InvalidDataException("Unverified activity must not produce evidence.");
        }
        await Expect(ToolRunStatus.Blocked, activity, true);
        await Expect(ToolRunStatus.Blocked, activity with { ActivityVcd = [9] }, true);
        await Expect(ToolRunStatus.Blocked, activity, false);
        using CancellationTokenSource cancelled = new();
        cancelled.Cancel();
        await Expect(ToolRunStatus.Cancelled, activity, true, cancelled.Token);
        Console.WriteLine("PASS synthetic OpenROAD activity guard: missing receipt, changed VCD, approval and cancellation");
    }
}
