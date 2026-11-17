using System.Text;
using CircuitWeave.Studio.ToolProviders;
using CircuitWeave.Studio.ToolProviders.External;

internal static class VeribleLiveSmoke
{
    public static async Task RunAsync(string[] args)
    {
        if (args.Length != 3)
            throw new ArgumentException("Provide Verible executable path, version and expected SHA-256.");
        var pin = new VeriblePin(args[0], args[1], args[2]);
        var root = Directory.CreateTempSubdirectory("cw-verible-smoke-");
        var source = Path.Combine(root.FullName, "fixture.sv");
        var lint = new VeribleLint();
        const string Broken = "module bad; /* é🚀 */ assign x = ; endmodule\n";
        try
        {
            await File.WriteAllTextAsync(source, Broken);
            var observed = await lint.RunAsync(pin, source, true);
            Require(observed, ToolRunStatus.CompletedUnqualified, "real syntax diagnostics");
            if (observed.Findings?.Any(f => f.Severity == "Error" &&
                                           f.Location is { Line: 1, Column: 34 }) != true)
                throw new Exception("Expected Unicode-aware syntax error at 1:34.");
            var excerpt = await VeribleLint.ReadExcerptAsync(source, observed.SourceSha256!, 1, 34);
            if (!excerpt.Lines.Any(x => x.Text.Contains("assign x", StringComparison.Ordinal)))
                throw new Exception("Lint diagnostic excerpt does not show the selected source.");
            try { await VeribleLint.ReadExcerptAsync(source, new string('0', 64), 1, 34); throw new Exception("Stale excerpt accepted."); }
            catch (InvalidDataException) { }
            try { await VeribleLint.ReadExcerptAsync(source, observed.SourceSha256!, 1, 9999); throw new Exception("Invalid position accepted."); }
            catch (InvalidDataException) { }
            var emojiOffset = Broken.IndexOf("🚀", StringComparison.Ordinal);
            try { await VeribleLint.ReadExcerptAsync(source, observed.SourceSha256!, 1, emojiOffset + 2); throw new Exception("Mid-surrogate coordinate accepted."); }
            catch (InvalidDataException) { }
            using (var cancelledExcerpt = new CancellationTokenSource())
            {
                cancelledExcerpt.Cancel();
                try { await VeribleLint.ReadExcerptAsync(source, observed.SourceSha256!, 1, 1, cancelledExcerpt.Token); throw new Exception("Cancelled excerpt accepted."); }
                catch (OperationCanceledException) { }
            }
            var longSource = "module x; //" + new string('a', 800) + "FOCUS" + new string('b', 800) + "\nendmodule\n";
            await File.WriteAllTextAsync(source, longSource);
            var longHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(await File.ReadAllBytesAsync(source)));
            var focusColumn = longSource.IndexOf("FOCUS", StringComparison.Ordinal) + 1;
            var longExcerpt = await VeribleLint.ReadExcerptAsync(source, longHash, 1, focusColumn);
            var focusLine = longExcerpt.Lines.Single(x => x.Number == 1).Text;
            if (!focusLine.Contains("FOCUS", StringComparison.Ordinal) || !focusLine.StartsWith("…", StringComparison.Ordinal) || focusLine.Length > 514)
                throw new Exception("Long-line excerpt does not contain the focused position within bounds.");
            await File.AppendAllTextAsync(source, "// changed\n");
            try { await VeribleLint.ReadExcerptAsync(source, longHash, 1, focusColumn); throw new Exception("Changed source excerpt accepted."); }
            catch (InvalidDataException) { }

            await File.WriteAllTextAsync(source, "module Broken; wire [0:3] bad; endmodule\n");
            var style = await lint.RunAsync(pin, source, true);
            Require(style, ToolRunStatus.CompletedUnqualified, "real style range");
            if (style.Findings?.Any(f => f.DiagnosticId == "packed-dimensions-range-ordering" &&
                                        f.Location is { Line: 1, Column: 22 }) != true)
                throw new Exception("Expected a packed dimensions style finding at 1:22.");

            await File.WriteAllTextAsync(source, "module Clean;\nendmodule\n");
            var clean = await lint.RunAsync(pin, source, true);
            Require(clean, ToolRunStatus.CompletedUnqualified, "clean empty stdout");
            if (clean.Findings?.Count != 0) throw new Exception("Expected an empty diagnostic list.");
            await VeribleLint.RequireCurrentAsync(source, clean.SourceSha256!, CancellationToken.None);
            const string outsideInclude = "`include \"C:/Windows/win.ini\"\nmodule top; endmodule\n";
            await File.WriteAllTextAsync(source, outsideInclude);
            var realInclude = await lint.RunAsync(pin, source, true);
            Require(realInclude, ToolRunStatus.CompletedUnqualified, "real outside include lint");
            await File.WriteAllTextAsync(source, outsideInclude.Replace("win.ini", "zzz.ini", StringComparison.Ordinal));
            var missingInclude = await lint.RunAsync(pin, source, true);
            Require(missingInclude, ToolRunStatus.CompletedUnqualified, "missing outside include lint");
            static string[] Signatures(VeribleLintResult result) => result.Findings!.Select(f =>
                $"{f.DiagnosticId}|{f.Severity}|{f.Location?.Line}|{f.Location?.Column}").ToArray();
            if (!Signatures(realInclude).SequenceEqual(Signatures(missingInclude)))
                throw new Exception("Existing and missing outside includes produced different lint observations.");
            Console.WriteLine("PASS Verible lint observed identical diagnostic signatures for existing and missing absolute include (not a filesystem access proof)");
            await File.WriteAllTextAsync(source, "module Clean;\nendmodule\n");
            await File.AppendAllTextAsync(source, "// changed after lint\n");
            try
            {
                await VeribleLint.RequireCurrentAsync(source, clean.SourceSha256!, CancellationToken.None);
                throw new Exception("Changed source passed lint revalidation.");
            }
            catch (InvalidDataException) { }

            Require(await lint.RunAsync(pin, source, false), ToolRunStatus.Blocked, "consent refused");
            Require(await lint.RunAsync(pin with { Path = Path.Combine(root.FullName,
                "verible-verilog-lint.exe") }, source, true), ToolRunStatus.Blocked, "missing binary");
            Require(await lint.RunAsync(pin with { Path = "relative.exe" }, source, true),
                ToolRunStatus.Blocked, "noncanonical path");
            Require(await lint.RunAsync(pin with { Sha256 = new string('0', 64) }, source, true),
                ToolRunStatus.Blocked, "wrong executable digest");
            Require(await lint.RunAsync(pin with { Version = "v0.0-wrong" }, source, true),
                ToolRunStatus.Blocked, "real version mismatch");
            Require(await lint.RunAsync(pin, Path.ChangeExtension(source, ".json"), true),
                ToolRunStatus.Blocked, "invalid extension");
            await File.WriteAllBytesAsync(source, [0xff]);
            Require(await lint.RunAsync(pin, source, true), ToolRunStatus.Blocked, "invalid UTF-8");

            await File.WriteAllTextAsync(source, Broken);
            using var cancel = new CancellationTokenSource();
            var cancellable = new TestRunner(async token =>
            {
                cancel.Cancel();
                await Task.Delay(Timeout.Infinite, token);
            }, pin.Version);
            Require(await new VeribleLint(cancellable).RunAsync(pin, source, true, cancel.Token),
                ToolRunStatus.Cancelled, "in-flight cancellation (scripted runner)");
            var slow = new TestRunner(token => Task.Delay(Timeout.Infinite, token), pin.Version);
            Require(await new VeribleLint(slow).RunAsync(pin, source, true),
                ToolRunStatus.TimedOut, "executor deadline (scripted runner)");
            var changing = new TestRunner(token => File.WriteAllTextAsync(source, Broken + "\n", token),
                pin.Version);
            var stale = await new VeribleLint(changing).RunAsync(pin, source, true);
            Require(stale, ToolRunStatus.Blocked, "source changed during lint (scripted runner)");
            if (!stale.Message.Contains("STALE", StringComparison.Ordinal) || stale.Findings is not null)
                throw new Exception("Expected stale bytes refusal without diagnostics.");
        }
        finally
        {
            File.Delete(source);
            root.Delete();
        }
    }

    private static void Require(VeribleLintResult result, ToolRunStatus status, string name)
    {
        if (result.Status != status)
            throw new Exception($"{name}: expected {status}, got {result.Status}: {result.Message}");
        Console.WriteLine($"PASS {name}: {result.Message}");
    }

    private sealed class TestRunner(Func<CancellationToken, Task> onLint, string version) : IToolProcessRunner
    {
        public async Task<ToolProcessResult> RunAsync(ToolLaunchSpec launch, CancellationToken token)
        {
            if (launch.Arguments.SequenceEqual(["--version"]))
                return new(0, Encoding.UTF8.GetBytes($"Version\t{version}\n"), [], false);
            await onLint(token);
            return new(0, [], [], false);
        }
    }
}
