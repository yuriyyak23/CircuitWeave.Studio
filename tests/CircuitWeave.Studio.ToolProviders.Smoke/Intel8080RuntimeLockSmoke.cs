using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Studio.ToolProviders.External;

internal static class Intel8080RuntimeLockSmoke
{
    public static async Task RunAsync()
    {
        string temp = Path.Combine(Path.GetTempPath(), "cw-8080-lock-" + Guid.NewGuid().ToString("N"));
        string runtime = Path.Combine(temp, "runtime"); Directory.CreateDirectory(runtime);
        try
        {
            string executable = Path.Combine(runtime, "HardwareBridge.Intel8080.AddMlir");
            await File.WriteAllTextAsync(executable, "fixture executable");
            byte[] bytes = await File.ReadAllBytesAsync(executable);
            byte[] manifest = JsonSerializer.SerializeToUtf8Bytes(new {
                schema = "studio.intel8080-bridge-runtime-lock/v1", entrypoint = "HardwareBridge.Intel8080.AddMlir",
                files = new[] { new { path = "HardwareBridge.Intel8080.AddMlir", length = bytes.Length,
                    sha256 = Convert.ToHexString(SHA256.HashData(bytes)) } } });
            string lockPath = Path.Combine(temp, "runtime.lock.json"); await File.WriteAllBytesAsync(lockPath, manifest);
            string pin = Convert.ToHexString(SHA256.HashData(manifest));
            var valid = await Intel8080BridgeRuntimeLock.VerifyAsync(runtime, lockPath, pin);
            if (valid.Files.Count != 1) throw new Exception("Valid Bridge lock rejected.");
            async Task Refuse(Func<Task> action)
            {
                try { await action(); } catch (Exception ex) when (ex is InvalidDataException or IOException) { return; }
                throw new Exception("Invalid Bridge runtime was accepted.");
            }
            await Refuse(() => Intel8080BridgeRuntimeLock.VerifyAsync(runtime, lockPath, new string('0', 64)));
            await File.WriteAllTextAsync(executable, "changed executable");
            await Refuse(() => Intel8080BridgeRuntimeLock.VerifyAsync(runtime, lockPath, pin));
            File.Delete(executable);
            await Refuse(() => Intel8080BridgeRuntimeLock.VerifyAsync(runtime, lockPath, pin));
            await File.WriteAllBytesAsync(executable, bytes);
            await File.WriteAllTextAsync(Path.Combine(runtime, "extra"), "extra");
            await Refuse(() => Intel8080BridgeRuntimeLock.VerifyAsync(runtime, lockPath, pin));
            using CancellationTokenSource cancelled = new(); cancelled.Cancel();
            try { await Intel8080BridgeRuntimeLock.VerifyAsync(runtime, lockPath, pin, cancelled.Token); throw new Exception("Cancellation ignored."); }
            catch (OperationCanceledException) { }
            Console.WriteLine("PASS Intel8080 runtime lock: valid, altered lock, altered or missing executable, extra file, cancellation.");
        }
        finally { Directory.Delete(temp, recursive: true); }
    }
}
