using System.Security.Cryptography;
using CircuitWeave.Studio.ToolProviders.External;

internal static class RuntimeInventoryBoundsSmoke
{
    internal static async Task RunAsync()
    {
        string root = Directory.CreateTempSubdirectory("cw-inventory-bounds-").FullName;
        string runtime = Directory.CreateDirectory(Path.Combine(root, "runtime")).FullName;
        try
        {
            byte[] content = [1, 2, 3];
            await File.WriteAllBytesAsync(Path.Combine(runtime, "tool.bin"), content);
            string hash = Convert.ToHexString(SHA256.HashData(content));
            async Task Reject(IReadOnlyDictionary<string, string> pins, Func<string, long?>? length = null,
                CancellationToken token = default)
            {
                try
                {
                    await using var lease = await PinnedRuntimeLease.OpenAsync(root, runtime, pins, token,
                        expectedLength: length);
                }
                catch (InvalidDataException) { return; }
                throw new InvalidOperationException("Invalid runtime inventory was admitted.");
            }
            foreach (string path in new[] { "../tool.bin", "/tool.bin", "C:tool.bin", "a\\b", "./tool.bin" })
                await Reject(new Dictionary<string, string> { [path] = hash });
            await Reject(new Dictionary<string, string> { ["tool.bin"] = hash, ["TOOL.BIN"] = hash });
            await Reject(new Dictionary<string, string> { ["tool.bin"] = hash }, _ => 4);
            await Reject(new Dictionary<string, string> { ["tool.bin"] = hash }, _ => 2);
            await Reject(new Dictionary<string, string>());
            using var cancelled = new CancellationTokenSource();
            cancelled.Cancel();
            try
            {
                await using var lease = await PinnedRuntimeLease.OpenAsync(root, runtime,
                    new Dictionary<string, string> { ["tool.bin"] = hash }, cancelled.Token);
                throw new InvalidOperationException("Cancelled inventory was admitted.");
            }
            catch (OperationCanceledException) { }
            await using (await PinnedRuntimeLease.OpenAsync(root, runtime,
                new Dictionary<string, string> { ["tool.bin"] = hash }, default, expectedLength: _ => 3)) { }
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}
