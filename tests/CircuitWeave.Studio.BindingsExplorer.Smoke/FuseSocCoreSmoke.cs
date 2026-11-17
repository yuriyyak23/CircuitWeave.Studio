using CircuitWeave.Studio.BindingsExplorer;

internal static class FuseSocCoreSmoke
{
    public static async Task RunAsync(IReadOnlyList<string> realPaths)
    {
        var root = Directory.CreateTempSubdirectory("cw-core-smoke-");
        var path = Path.Combine(root.FullName, "fixture.core");
        var marker = Path.Combine(root.FullName, "marker.txt");
        try
        {
            var reader = new FuseSocCoreInspection();
            foreach (var missing in new string?[] { null, "", "  " })
            {
                try { await reader.LoadAsync(missing); throw new Exception("Missing core path was accepted."); }
                catch (ArgumentException) { }
            }
            try { await reader.LoadAsync(Path.Combine(root.FullName, "fixture.yaml")); throw new Exception("Non-core path was accepted."); }
            catch (InvalidDataException) { }
            var synthetic = "CAPI=2:\nname: example:fixture:1.0\nscripts:\n  build:\n    cmd: [touch, marker.txt]\n";
            await File.WriteAllTextAsync(path, synthetic);
            var candidate = await reader.LoadAsync(path);
            if (candidate.Header != "CAPI=2:" || candidate.Preview != synthetic || candidate.Truncated || File.Exists(marker))
                throw new Exception("Core raw-text capture failed or hook was executed.");
            await reader.RequireCurrentAsync(candidate);
            foreach (string malformedDigest in new[] { "short", new string('A', 63), new string('G', 64) })
            {
                try { await reader.RequireCurrentAsync(candidate with { Sha256 = malformedDigest }); throw new Exception("Malformed FuseSoC digest accepted."); }
                catch (InvalidDataException ex) when (ex.Message == "FuseSoC observation digest is invalid.") { }
            }
            await File.AppendAllTextAsync(path, "# modified\n");
            try { await reader.RequireCurrentAsync(candidate); throw new Exception("Stale core was accepted."); }
            catch (InvalidDataException) { }
            await File.WriteAllTextAsync(path, "CAPI=2:\n#" + new string('x', 17000));
            if (!(await reader.LoadAsync(path)).Truncated) throw new Exception("Long core preview was not limited.");
            await File.WriteAllTextAsync(path, "CAPI=2:\n# обычный текст\n");
            if (!(await reader.LoadAsync(path)).Preview.Contains("обычный", StringComparison.Ordinal))
                throw new Exception("Ordinary Unicode was rejected.");
            foreach (var bad in new[] { "CAPI=1:\nname: wrong\n", "CAPI=2:\n\u001b[2J",
                         "CAPI=2:\n#" + new string('x', 17000) + "\u2066hidden",
                         "CAPI=2:\n# line\u2028break", "CAPI=2:\n# line\u2029break",
                         "CAPI=2:\n# soft\u00adhyphen", "CAPI=2:\n# zero\u200bwidth" })
            {
                await File.WriteAllTextAsync(path, bad);
                try { await reader.LoadAsync(path); throw new Exception("Invalid core accepted."); }
                catch (InvalidDataException) { }
            }
            await File.WriteAllBytesAsync(path, [0xff]);
            try { await reader.LoadAsync(path); throw new Exception("Invalid UTF-8 accepted."); }
            catch (System.Text.DecoderFallbackException) { }
            using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
            try { await reader.LoadAsync(path, cancelled.Token); throw new Exception("Cancellation ignored."); }
            catch (OperationCanceledException) { }
            foreach (var real in realPaths)
            {
                var observed = await reader.LoadAsync(real);
                if (!observed.Preview.Contains("filesets:", StringComparison.Ordinal))
                    throw new Exception("Expected real PULP core filesets text.");
                await reader.RequireCurrentAsync(observed);
            }
            Console.WriteLine($"PASS raw FuseSoC core text, inert hooks, stale/cancel/error cases, {realPaths.Count} real files · UNQUALIFIED");
        }
        finally { File.Delete(path); if (File.Exists(marker)) File.Delete(marker); root.Delete(); }
    }
}
