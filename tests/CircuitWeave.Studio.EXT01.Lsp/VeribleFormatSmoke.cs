using System.Text;
using CircuitWeave.Studio.ToolProviders;
using CircuitWeave.Studio.ToolProviders.External;

internal static class VeribleFormatSmoke
{
    public static async Task RunAsync(string executable, string version, string sha)
    {
        var root = Directory.CreateTempSubdirectory("cw-format-smoke-");
        var source = Path.Combine(root.FullName, "input.sv");
        var pin = new VeriblePin(executable, version, sha);
        try
        {
            var siblingLint = Path.Combine(Path.GetDirectoryName(executable)!, "verible-verilog-lint.exe");
            var discovered = await VeribleFormatterDiscovery.InspectSiblingAsync(siblingLint);
            if (!string.Equals(discovered.Path, executable, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(discovered.Sha256, sha, StringComparison.OrdinalIgnoreCase) || !discovered.WindowsX64Pe)
                throw new Exception("Read-only sibling discovery did not match the selected formatter.");
            try { await VeribleFormatterDiscovery.InspectSiblingAsync("relative.exe"); throw new Exception("Relative discovery accepted."); }
            catch (ArgumentException) { }
            var orphanLint = Path.Combine(root.FullName, "verible-verilog-lint.exe");
            await File.WriteAllTextAsync(orphanLint, "not an executable");
            try { await VeribleFormatterDiscovery.InspectSiblingAsync(orphanLint); throw new Exception("Missing sibling accepted."); }
            catch (FileNotFoundException) { }
            finally { File.Delete(orphanLint); }
            const string original = "module top(input a,output y);assign y=~a;endmodule\n";
            await File.WriteAllTextAsync(source, original);
            var service = new VeribleFormat();
            var result = await service.RunAsync(pin, source, true);
            if (result.Status != ToolRunStatus.CompletedUnqualified || result.Preview is null ||
                result.Preview == original || result.OutputMatchesSource != false || await File.ReadAllTextAsync(source) != original)
                throw new Exception("Real formatter preview failed: " + result.Status + " " + result.Message);
            await File.WriteAllTextAsync(source, result.Preview);
            var stable = await service.RunAsync(pin, source, true);
            if (stable.Status != ToolRunStatus.CompletedUnqualified || stable.OutputMatchesSource != true)
                throw new Exception("Formatted source was not identified as unchanged: " + stable.Message);
            const string includeSource = "`include \"C:/Windows/win.ini\"\nmodule top; endmodule\n";
            await File.WriteAllTextAsync(source, includeSource);
            var realInclude = await service.RunAsync(pin, source, true);
            await File.WriteAllTextAsync(source, includeSource.Replace("win.ini", "zzz.ini", StringComparison.Ordinal));
            var missingInclude = await service.RunAsync(pin, source, true);
            if (realInclude.Status != ToolRunStatus.CompletedUnqualified || missingInclude.Status != ToolRunStatus.CompletedUnqualified ||
                realInclude.Preview is null || missingInclude.Preview is null ||
                realInclude.Preview.Replace("win.ini", "zzz.ini", StringComparison.Ordinal) != missingInclude.Preview)
                throw new Exception("Existing and missing outside includes produced different formatter observations.");
            Console.WriteLine("PASS Verible formatter observed equivalent output for existing and missing absolute include (not a filesystem access proof)");
            await File.WriteAllTextAsync(source, original);
            await VeribleFormat.RequireCurrentAsync(source, result.SourceSha256!, CancellationToken.None);
            await File.AppendAllTextAsync(source, "// changed after preview\n");
            try
            {
                await VeribleFormat.RequireCurrentAsync(source, result.SourceSha256!, CancellationToken.None);
                throw new Exception("Changed source passed preview revalidation.");
            }
            catch (InvalidDataException) { }
            await File.WriteAllTextAsync(source, original);
            if ((await service.RunAsync(pin, source, false)).Status != ToolRunStatus.Blocked ||
                (await service.RunAsync(pin with { Sha256 = new string('0', 64) }, source, true)).Status != ToolRunStatus.Blocked ||
                (await service.RunAsync(pin with { Version = "wrong" }, source, true)).Status != ToolRunStatus.Blocked ||
                (await service.RunAsync(pin with { Path = Path.Combine(root.FullName, "verible-verilog-format.exe") }, source, true)).Status != ToolRunStatus.Blocked)
                throw new Exception("Formatter failed to block invalid consent, pin, version or path.");
            await File.WriteAllTextAsync(source, "module top( ; endmodule\n");
            if ((await service.RunAsync(pin, source, true)).Status == ToolRunStatus.CompletedUnqualified)
                throw new Exception("Invalid input was reported as a successful preview.");
            await File.WriteAllBytesAsync(source, [0xff]);
            if ((await service.RunAsync(pin, source, true)).Status != ToolRunStatus.Blocked)
                throw new Exception("Invalid UTF-8 was accepted.");
            await File.WriteAllTextAsync(source, original);
            var fake = new ChangingRunner(source, version);
            var stale = await new VeribleFormat(fake).RunAsync(pin, source, true);
            if (stale.Status != ToolRunStatus.Blocked || stale.Preview is not null || !stale.Message.Contains("STALE"))
                throw new Exception("Changed source did not invalidate formatting output.");
            using var cancel = new CancellationTokenSource();
            cancel.Cancel();
            if ((await service.RunAsync(pin, source, true, cancel.Token)).Status != ToolRunStatus.Cancelled)
                throw new Exception("Cancelled formatting was not reported as cancelled.");
            await File.WriteAllTextAsync(source, original);
            using var cancelDuringRun = new CancellationTokenSource();
            var cancelled = await new VeribleFormat(new WaitingRunner(version, cancelDuringRun))
                .RunAsync(pin, source, true, cancelDuringRun.Token);
            if (cancelled.Status != ToolRunStatus.Cancelled || cancelled.Preview is not null)
                throw new Exception("In-flight cancellation failed.");
            var timed = await new VeribleFormat(new WaitingRunner(version, null)).RunAsync(pin, source, true);
            if (timed.Status != ToolRunStatus.TimedOut || timed.Preview is not null)
                throw new Exception("Formatting deadline failed: " + timed.Status);
            Console.WriteLine("PASS real Verible format preview, no source rewrite, blocked inputs, cancellation, deadline and stale source");
        }
        finally { File.Delete(source); root.Delete(); }
    }

    private sealed class WaitingRunner(string version, CancellationTokenSource? cancel) : IToolProcessRunner
    {
        public async Task<ToolProcessResult> RunAsync(ToolLaunchSpec launch, CancellationToken token)
        {
            if (launch.Arguments.Contains("--version"))
                return new(0, Encoding.UTF8.GetBytes("Version\t" + version + "\n"), [], false);
            cancel?.Cancel();
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            throw new InvalidOperationException("Infinite delay unexpectedly ended.");
        }
    }

    private sealed class ChangingRunner(string source, string version) : IToolProcessRunner
    {
        public async Task<ToolProcessResult> RunAsync(ToolLaunchSpec launch, CancellationToken token)
        {
            if (launch.Arguments.Contains("--version"))
                return new(0, Encoding.UTF8.GetBytes("Version\t" + version + "\n"), [], false);
            await File.AppendAllTextAsync(source, "// stale\n", token);
            return new(0, Encoding.UTF8.GetBytes("module top; endmodule\n"), [], false);
        }
    }
}
