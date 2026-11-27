using CircuitWeave.Studio.ToolProviders.External;
using System.Text.Json;

internal static class Intel8080StageSmoke
{
    public static async Task RunAsync(string runtime, string runtimeLock, string lockSha, string toolsProfile, string bridgeProfile)
    {
        var profile = await ExternalToolProfileReader.ReadAsync(toolsProfile);
        var sandbox = profile.YosysWslRuntime ?? throw new Exception("WSL sandbox profile missing.");
        using var config = JsonDocument.Parse(await File.ReadAllBytesAsync(bridgeProfile));
        string nativeDirectory = config.RootElement.GetProperty("nativeDirectory").GetString()!;
        var pins = config.RootElement.GetProperty("nativeFileSha256").EnumerateObject()
            .ToDictionary(p => p.Name, p => p.Value.GetString()!, StringComparer.Ordinal);
        string? stagePath = null;
        await using (var stage = await Intel8080BridgeStagedRuntime.CreateAsync(runtime, runtimeLock, lockSha, sandbox, nativeDirectory, pins))
        {
            stagePath = stage.Root;
            string pinnedFile = Path.Combine(stage.BridgeRoot, "HardwareBridge.Intel8080.AddMlir.dll");
            if (!File.Exists(pinnedFile) || stage.ProducerAssemblySha256.Length != 64)
                throw new Exception("Staged producer identity missing.");
            try
            {
                using FileStream writable = new(pinnedFile, FileMode.Open, FileAccess.Write, FileShare.ReadWrite);
                throw new Exception("Staged producer was writable during lease.");
            }
            catch (IOException) { }
            foreach (string protectedFile in new[] { Path.Combine(stage.NativeRoot, "libssl.so.3"),
                         Path.Combine(stage.SandboxRoot, "usr", "bin", "bwrap") })
            {
                try { using FileStream writable = new(protectedFile, FileMode.Open, FileAccess.Write, FileShare.ReadWrite);
                    throw new Exception("Staged native or launcher was writable during lease."); }
                catch (IOException) { }
            }
            try { await stage.ProbeCgroupAsync(false); throw new Exception("Unapproved cgroup probe ran."); }
            catch (UnauthorizedAccessException) { }
            await stage.ProbeCgroupAsync(true);
            Console.WriteLine("PASS explicitly approved cgroup boundary, identity and limits.");
            Console.WriteLine("PASS Bridge and WSL launcher staged and held read-only; write denied.");
        }
        if (stagePath is null || Directory.Exists(stagePath)) throw new Exception("Stage cleanup failed.");
        var badPins = new Dictionary<string, string>(pins, StringComparer.Ordinal) { ["libssl.so.3"] = new string('0', 64) };
        try { await using var invalid = await Intel8080BridgeStagedRuntime.CreateAsync(runtime, runtimeLock, lockSha, sandbox, nativeDirectory, badPins); throw new Exception("Wrong native pin accepted."); }
        catch (InvalidDataException) { }
        using CancellationTokenSource cancelled = new(); cancelled.Cancel();
        try { await Intel8080BridgeStagedRuntime.CreateAsync(runtime, runtimeLock, lockSha, sandbox, nativeDirectory, pins, cancelled.Token); throw new Exception("Cancellation ignored."); }
        catch (OperationCanceledException) { }
        Console.WriteLine("PASS staged runtime cleanup and pre-cancellation.");
    }
}
