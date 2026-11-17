using CircuitWeave.Studio.BindingsExplorer;

internal static class EdalizeConfigSmoke
{
    public static async Task RunAsync()
    {
        var root = Directory.CreateTempSubdirectory("cw-edalize-config-");
        var path = Path.Combine(root.FullName, "smoke.eda.yml");
        var yamlPath = Path.Combine(root.FullName, "smoke.eda.yaml");
        var marker = Path.Combine(root.FullName, "hook-ran.txt");
        try
        {
            var reader = new EdalizeConfigInspection();
            var raw = $"name: smoke\ntool: iverilog\nhooks:\n  pre_run: 'touch {marker}'\n";
            await File.WriteAllTextAsync(path, raw);
            var captured = await reader.LoadAsync(path);
            if (captured.Preview != raw || captured.Truncated || File.Exists(marker) || captured.Sha256.Length != 64)
                throw new Exception("Edalize raw capture executed or changed inert config content.");
            await reader.RequireCurrentAsync(captured);
            foreach (string malformedDigest in new[] { "short", new string('A', 63), new string('G', 64) })
            {
                try { await reader.RequireCurrentAsync(captured with { Sha256 = malformedDigest }); throw new Exception("Malformed Edalize digest accepted."); }
                catch (InvalidDataException ex) when (ex.Message == "Invalid captured Edalize config digest.") { }
            }
            await File.WriteAllTextAsync(yamlPath, "name: yaml-suffix\n");
            if ((await reader.LoadAsync(yamlPath)).Preview != "name: yaml-suffix\n")
                throw new Exception("Edalize .eda.yaml suffix was rejected.");

            await File.AppendAllTextAsync(path, "# stale\n");
            try { await reader.RequireCurrentAsync(captured); throw new Exception("Stale Edalize config accepted."); }
            catch (InvalidDataException) { }
            await File.WriteAllTextAsync(path, new string('a', 17_000));
            var large = await reader.LoadAsync(path);
            if (!large.Truncated || large.Preview.Length != 16_384)
                throw new Exception("Edalize preview bound failed.");
            await File.WriteAllTextAsync(path, new string('a', 17_000) + "\u202Ehidden");
            try { await reader.LoadAsync(path); throw new Exception("Unsafe Edalize display text accepted."); }
            catch (InvalidDataException) { }
            await File.WriteAllBytesAsync(path, [0xff]);
            try { await reader.LoadAsync(path); throw new Exception("Invalid Edalize UTF-8 accepted."); }
            catch (System.Text.DecoderFallbackException) { }
            await File.WriteAllBytesAsync(path, new byte[1024 * 1024 + 1]);
            try { await reader.LoadAsync(path); throw new Exception("Oversized Edalize config accepted."); }
            catch (InvalidDataException) { }
            try { await reader.LoadAsync(Path.Combine(root.FullName, "wrong.yml")); throw new Exception("Wrong Edalize suffix accepted."); }
            catch (InvalidDataException) { }
            foreach (string? missing in new string?[] { null, "", "  " })
            {
                try { await reader.LoadAsync(missing); throw new Exception("Missing Edalize selection accepted."); }
                catch (ArgumentException) { }
            }
            await File.WriteAllTextAsync(path, raw);
            using var cancelled = new CancellationTokenSource();
            cancelled.Cancel();
            try { await reader.LoadAsync(path, cancelled.Token); throw new Exception("Edalize cancellation ignored."); }
            catch (OperationCanceledException) { }
            Console.WriteLine("PASS Edalize bounded inert config preview, both suffixes, stale/size/UTF8/display/cancel cases · UNQUALIFIED");
        }
        finally
        {
            if (File.Exists(marker)) File.Delete(marker);
            root.Delete(recursive: true);
        }
    }
}
