using CircuitWeave.Studio.SourceExport;

internal static class SourceExportRetryTests
{
    public static void Run()
    {
        string root = Path.Combine(Path.GetTempPath(), "cw-export-retry-" + Guid.NewGuid().ToString("N"));
        string input = Directory.CreateDirectory(Path.Combine(root, "input")).FullName;
        string output = Directory.CreateDirectory(Path.Combine(root, "output")).FullName;
        try
        {
            string project = Path.Combine(input, "Hardware.csproj");
            string source = Path.Combine(input, "Hardware.cs");
            File.WriteAllText(project, "<Project Sdk=\"Microsoft.NET.Sdk\" />");
            File.WriteAllText(source, "namespace Example; public class Hardware { public int Run() => 1; }");
            var snapshot = PassiveSourceExport.Scan(project);
            var plan = PassiveSourceExport.Plan(snapshot, [snapshot.Types.Single().Id]);
            string final = PassiveSourceExport.DestinationPath(plan, output);
            using var cancelled = new CancellationTokenSource();
            cancelled.Cancel();
            try { PassiveSourceExport.WriteDraft(plan, output, null, cancelled.Token); throw new Exception("Cancellation was ignored."); }
            catch (OperationCanceledException) { }
            if (Directory.Exists(final) || Directory.EnumerateFileSystemEntries(output).Any())
                throw new Exception("Pre-cancelled export must not create output or staging files.");

            File.AppendAllText(source, " // changed");
            try { PassiveSourceExport.WriteDraft(plan, output, null); throw new Exception("Stale plan was accepted."); }
            catch (InvalidDataException ex) when (ex.Message.Contains("Hardware.cs", StringComparison.OrdinalIgnoreCase)) { }
            if (Directory.Exists(final) || Directory.EnumerateFileSystemEntries(output).Any())
                throw new Exception("A stale plan must not create output or staging files.");

            var fresh = PassiveSourceExport.Scan(project);
            var freshPlan = PassiveSourceExport.Plan(fresh, [fresh.Types.Single().Id]);
            string result = PassiveSourceExport.WriteDraft(freshPlan, output, null);
            if (!File.Exists(Path.Combine(result, "export-manifest.json")) || !Directory.EnumerateFiles(result, "*.cs").Any())
                throw new Exception("A fresh plan should export after cancellation and stale input refusal.");
            if (!File.ReadAllText(source).Contains("// changed", StringComparison.Ordinal))
                throw new Exception("Export changed the original source.");
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}
