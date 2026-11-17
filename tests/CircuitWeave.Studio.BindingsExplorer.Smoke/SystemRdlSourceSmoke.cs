using CircuitWeave.Studio.BindingsExplorer;

internal static class SystemRdlSourceSmoke
{
    public static async Task RunAsync()
    {
        var root = Directory.CreateTempSubdirectory("cw-rdl-source-");
        var path = Path.Combine(root.FullName, "test.rdl");
        try
        {
            await File.WriteAllTextAsync(path, "addrmap demo { reg { field { sw = rw; } value[7:0]; } control; };\n");
            var reader = new SystemRdlSourceInspection();
            foreach (var missing in new string?[] { null, "", "  " })
            {
                try { await reader.LoadAsync(missing); throw new Exception("Missing SystemRDL path was accepted."); }
                catch (ArgumentException) { }
            }
            var source = await reader.LoadAsync(path);
            if (!source.Preview.Contains("addrmap demo", StringComparison.Ordinal) || source.Truncated || source.Sha256.Length != 64)
                throw new Exception("SystemRDL text not preserved.");
            foreach (string malformedDigest in new[] { "short", new string('A', 63), new string('G', 64) })
            {
                try { await reader.RequireCurrentAsync(source with { Sha256 = malformedDigest }); throw new Exception("Malformed SystemRDL digest accepted."); }
                catch (InvalidDataException ex) when (ex.Message == "SystemRDL observation digest is invalid.") { }
            }
            await File.AppendAllTextAsync(path, "// changed\n");
            try { await reader.RequireCurrentAsync(source); throw new Exception("Stale SystemRDL accepted."); }
            catch (InvalidDataException) { }
            await File.WriteAllBytesAsync(path, [0xff]);
            try { await reader.LoadAsync(path); throw new Exception("Invalid UTF-8 accepted."); }
            catch (System.Text.DecoderFallbackException) { }
            await File.WriteAllTextAsync(path, new string('a', 17000));
            var truncated = await reader.LoadAsync(path);
            if (!truncated.Truncated || truncated.Preview.Length != 16384) throw new Exception("Preview bound failed.");
            foreach (var marker in new[] { "\u202e", "\u2028", "\u2029", "\u00ad", "\u200b" })
            {
                await File.WriteAllTextAsync(path, new string('a', 17000) + marker + "spoof");
                try { await reader.LoadAsync(path); throw new Exception("Unsafe Unicode formatting accepted: " + marker); }
                catch (InvalidDataException) { }
            }
            await File.WriteAllTextAsync(path, "// обычный текст\n");
            if (!(await reader.LoadAsync(path)).Preview.Contains("обычный", StringComparison.Ordinal))
                throw new Exception("Ordinary Unicode was rejected.");
            try { await reader.LoadAsync(Path.Combine(root.FullName, "other.txt")); throw new Exception("Wrong extension accepted."); }
            catch (InvalidDataException) { }
            using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
            try { await reader.LoadAsync(path, cancelled.Token); throw new Exception("Cancellation ignored."); }
            catch (OperationCanceledException) { }
            Console.WriteLine("PASS SystemRDL raw source, stale, bounded preview, invalid UTF-8 and cancellation · UNQUALIFIED");
        }
        finally { File.Delete(path); root.Delete(); }
    }
}
