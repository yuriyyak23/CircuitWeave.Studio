using CircuitWeave.Studio.BindingsExplorer;

internal static class BenderManifestSmoke
{
    public static async Task RunAsync(IReadOnlyList<string> realPaths)
    {
        var root = Directory.CreateTempSubdirectory("cw-bender-smoke-");
        var path = Path.Combine(root.FullName, "Bender.yml");
        var lockPath = Path.Combine(root.FullName, "Bender.lock");
        var marker = Path.Combine(root.FullName, "marker.txt");
        try
        {
            var reader = new BenderManifestInspection();
            var raw = "package:\n  name: пример\nscripts:\n  build: touch marker.txt\n";
            await File.WriteAllTextAsync(path, raw);
            var observation = await reader.LoadAsync(path);
            if (observation.Preview != raw || observation.Truncated || File.Exists(marker)) throw new Exception("Raw capture failed.");
            await reader.RequireCurrentAsync(observation);
            foreach (string invalidDigest in new[] { "short", new string('A', 63), new string('G', 64) })
            {
                try
                {
                    await reader.RequireCurrentAsync(observation with { Sha256 = invalidDigest });
                    throw new Exception("Malformed Bender observation digest accepted.");
                }
                catch (InvalidDataException ex) when (ex.Message == "Bender observation digest is invalid.") { }
            }
            await File.WriteAllTextAsync(lockPath, "packages: {}\n");
            if ((await reader.LoadAsync(lockPath)).Preview != "packages: {}\n") throw new Exception("Lock capture failed.");
            await File.AppendAllTextAsync(path, "# stale\n");
            try { await reader.RequireCurrentAsync(observation); throw new Exception("Stale file accepted."); }
            catch (InvalidDataException) { }
            await File.WriteAllTextAsync(path, new string('a', 17000));
            if (!(await reader.LoadAsync(path)).Truncated) throw new Exception("Preview not bounded.");
            await File.WriteAllTextAsync(path, new string('a', 17000) + "\u202Ehidden");
            try { await reader.LoadAsync(path); throw new Exception("Unsafe suffix accepted."); }
            catch (InvalidDataException) { }
            await File.WriteAllBytesAsync(path, [0xff]);
            try { await reader.LoadAsync(path); throw new Exception("Invalid UTF-8 accepted."); }
            catch (System.Text.DecoderFallbackException) { }
            await File.WriteAllBytesAsync(path, new byte[1024 * 1024 + 1]);
            try { await reader.LoadAsync(path); throw new Exception("Oversized file accepted."); }
            catch (InvalidDataException) { }
            try { await reader.LoadAsync(Path.Combine(root.FullName, "other.yml")); throw new Exception("Wrong name accepted."); }
            catch (InvalidDataException) { }
            try { await reader.LoadAsync(null!); throw new Exception("Null file selection accepted."); }
            catch (ArgumentException) { }
            try { await reader.LoadAsync("  "); throw new Exception("Empty file selection accepted."); }
            catch (ArgumentException) { }
            await File.WriteAllTextAsync(path, raw);
            using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
            try { await reader.LoadAsync(path, cancelled.Token); throw new Exception("Cancellation ignored."); }
            catch (OperationCanceledException) { }
            foreach (var real in realPaths)
            {
                var captured = await reader.LoadAsync(real);
                if (!captured.Preview.Contains("package:", StringComparison.OrdinalIgnoreCase) &&
                    !captured.Preview.Contains("packages:", StringComparison.OrdinalIgnoreCase))
                    throw new Exception("Missing package declaration text.");
                await reader.RequireCurrentAsync(captured);
            }
            Console.WriteLine($"PASS Bender raw capture, inert content, stale/cancel/error cases, {realPaths.Count} real files · UNQUALIFIED");
        }
        finally { File.Delete(path); File.Delete(lockPath); if (File.Exists(marker)) File.Delete(marker); root.Delete(); }
    }
}
