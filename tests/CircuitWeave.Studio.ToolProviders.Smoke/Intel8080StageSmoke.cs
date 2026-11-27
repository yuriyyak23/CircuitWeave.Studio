using CircuitWeave.Studio.ToolProviders.External;
using System.Text.Json;
using System.Security.Cryptography;

internal static class Intel8080StageSmoke
{
    public static async Task RunAsync(string runtime, string runtimeLock, string lockSha, string toolsProfile, string bridgeProfile, string draftRoot)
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
            byte[] manifest = await File.ReadAllBytesAsync(Path.Combine(draftRoot, "export-manifest.json"));
            using var draft = JsonDocument.Parse(manifest);
            var input = new Dictionary<string, byte[]>(StringComparer.Ordinal) {
                ["draft/export-manifest.json"] = manifest,
                ["add-behavior-projection.json"] = await File.ReadAllBytesAsync(config.RootElement.GetProperty("projectionPath").GetString()!) };
            foreach (var row in draft.RootElement.GetProperty("Files").EnumerateArray())
            {
                string target = row.GetProperty("Target").GetString()!, source = row.GetProperty("Source").GetString()!;
                byte[] bytes = await File.ReadAllBytesAsync(Path.Combine(draftRoot, target));
                input.Add("draft/" + target, bytes);
                if (source is "Ops.cs" or "Flags.cs" or "Utils.cs") input.Add("sources/" + source, bytes);
            }
            string projectionPin = config.RootElement.GetProperty("projectionSha256").GetString()!;
            string manifestPin = Convert.ToHexString(SHA256.HashData(manifest));
            try { await stage.RunStagedAddAsync(input, projectionPin, manifestPin, false); throw new Exception("Unapproved Bridge launch."); }
            catch (UnauthorizedAccessException) { }
            try { await stage.RunStagedAddAsync(input, new string('0', 64), manifestPin, true); throw new Exception("Stale projection accepted."); }
            catch (InvalidDataException) { }
            var result = await stage.RunStagedAddAsync(input, projectionPin, manifestPin, true);
            if (result.Count != 8) throw new Exception("Incomplete candidate result.");
            Console.WriteLine("PASS real 8080 candidate in cgroup and namespace; receipt validated; unapproved and stale inputs rejected.");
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
