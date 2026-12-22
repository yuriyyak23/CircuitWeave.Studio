using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using CircuitWeave.Studio.ToolProviders.External;

internal static class ProducerRuntimeLockV2Smoke
{
    internal static async Task RunAsync()
    {
        static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
        static void Check(bool condition, string detail)
        {
            if (!condition) throw new InvalidOperationException("X1/G3 runtime lock: " + detail);
        }
        string root = Path.Combine(Path.GetTempPath(), "cw-producer-lock-v2-" + Guid.NewGuid().ToString("N"));
        string runtime = Path.Combine(root, "runtime");
        Directory.CreateDirectory(runtime);
        try
        {
            byte[] app = Encoding.UTF8.GetBytes("synthetic producer, never executed");
            byte[] launcher = Encoding.UTF8.GetBytes("synthetic launcher, never executed");
            string launcherPath = Path.Combine(root, "launcher.bin");
            string lockPath = Path.Combine(root, "runtime-lock.json");
            await File.WriteAllBytesAsync(Path.Combine(runtime, "CircuitWeave.Cli"), app);
            await File.WriteAllBytesAsync(launcherPath, launcher);
            var profile = new CSharpHlsProducerRuntimeProfile("Ubuntu-24.04", runtime, lockPath,
                new string('0', 64), new string('a', 40), "/opt/fixture/firtool", new string('b', 64), "1.160.0")
            {
                SourceSnapshotSha256 = new string('c', 64),
                BindDataLauncherPath = launcherPath, BindDataLauncherSha256 = Hash(launcher)
            };
            JsonObject Lock(string sdk) => new()
            {
                ["schema"] = "circuitweave.csharp-hls-runtime-lock/v2",
                ["producer"] = "CircuitWeave.Cli csharp-hls", ["rid"] = "linux-x64", ["selfContained"] = true,
                ["sourceHead"] = profile.SourceHead, ["sourceSnapshotSha256"] = profile.SourceSnapshotSha256,
                ["buildToolchain"] = new JsonObject
                {
                    ["schema"] = "circuitweave.csharp-hls-build-toolchain/v1", ["sdkVersion"] = sdk,
                    ["sdkTreeSha256"] = new string('1', 64), ["sdkFileCount"] = 1, ["sdkTotalBytes"] = 1,
                    ["sdkArchiveSha512Expected"] = new string('2', 128),
                    ["acquisitionManifestSha256Expected"] = new string('3', 64),
                    ["globalJsonSha256"] = new string('4', 64),
                    ["publishProfile"] = "release-linux-x64-self-contained-v1"
                },
                ["fileCount"] = 1, ["totalBytes"] = app.Length,
                ["files"] = new JsonArray(new JsonObject { ["path"] = "CircuitWeave.Cli",
                    ["bytes"] = app.Length, ["sha256"] = Hash(app) })
            };
            async Task<CSharpHlsProducerRuntimeSnapshot> Capture(JsonObject value, bool wrongPin = false)
            {
                byte[] bytes = Encoding.UTF8.GetBytes(value.ToJsonString());
                await File.WriteAllBytesAsync(lockPath, bytes);
                return await CSharpHlsProducerRuntimeSnapshot.CaptureAsync(profile with
                { LockFileSha256 = wrongPin ? new string('0', 64) : Hash(bytes) });
            }
            async Task Reject(JsonObject value, string detail, bool wrongPin = false)
            {
                try { await Capture(value, wrongPin); }
                catch (InvalidDataException) { return; }
                throw new InvalidOperationException("Accepted invalid runtime lock: " + detail);
            }
            foreach (string sdk in new[] { "11.0.100", "11.0.101" })
            {
                var snapshot = await Capture(Lock(sdk));
                Check(snapshot.TotalBytes == app.Length && snapshot.Files.Count == 1 &&
                    snapshot.SourceSnapshotSha256 == profile.SourceSnapshotSha256, "valid " + sdk);
            }
            await Reject(Lock("11.0.101"), "lock pin", true);
            foreach (var mutation in new Action<JsonObject>[]
            {
                t => t.Remove("sdkVersion"), t => t["extra"] = true,
                t => t["sdkVersion"] = "11.0.102", t => t["sdkTreeSha256"] = new string('A', 64),
                t => t["sdkFileCount"] = 30001, t => t["sdkTotalBytes"] = 4294967297L,
                t => t["sdkFileCount"] = "1", t => t["publishProfile"] = "other"
            })
            {
                JsonObject invalid = Lock("11.0.101");
                mutation(invalid["buildToolchain"]!.AsObject());
                await Reject(invalid, "build toolchain");
            }
            JsonObject badFile = Lock("11.0.101");
            badFile["files"]![0]!["sha256"] = new string('0', 64);
            await Reject(badFile, "file digest");
            await File.WriteAllBytesAsync(Path.Combine(runtime, "CircuitWeave.Cli"), [1, 2, 3]);
            await Reject(Lock("11.0.101"), "changed inventory bytes");
            Console.WriteLine("X1/G3 runtime-lock/v2 synthetic SDK compatibility and refusals PASS");
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}
