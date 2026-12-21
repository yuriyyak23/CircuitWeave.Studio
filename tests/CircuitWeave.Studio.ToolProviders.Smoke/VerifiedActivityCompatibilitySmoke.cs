using CircuitWeave.Studio.ToolProviders;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.ToolProviders.External;

internal static class VerifiedActivityCompatibilitySmoke
{
    internal static async Task RunAsync()
    {
        var yosys = new YosysWslRuntimeProfile("Ubuntu", @"C:\synthetic", "", new Dictionary<string, string>(), "");
        var road = new OpenRoadWslRuntimeProfile("Ubuntu", @"C:\synthetic", "", "", "", "", "", "", "", "", "", "");
        var runner = new OpenRoadWslPhysicalRun();
        var snapshot = new OpenRoadPowerActivitySnapshot([9], CorePowerActivityExperimentPins.ActivityVcdSha256,
            CorePowerActivityExperimentPins.ActivityReceiptSha256, new string('0', 64));
        var unverified = await runner.RunVerifiedPowerExperimentAsync(yosys, road, new byte[] { 1 },
            CorePowerActivityExperimentPins.SourceSha256, snapshot, true);
        var legacy = await runner.RunCoreCandidatePowerExperimentAsync(yosys, road, new byte[] { 1 },
            CorePowerActivityExperimentPins.SourceSha256, snapshot.ActivityVcd,
            snapshot.ActivityVcdSha256, snapshot.ActivityReceiptSha256, true);
        foreach (var result in new[] { unverified, legacy })
            if (result.Status != ToolRunStatus.Blocked || !result.ActivityReceiptBytes.IsEmpty || !result.ActivityVcdBytes.IsEmpty)
                throw new InvalidDataException("Synthetic activity must not produce evidence.");
        Console.WriteLine("PASS synthetic unverified activity and legacy digest rejection");
    }
}
