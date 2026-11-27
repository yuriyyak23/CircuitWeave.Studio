using CircuitWeave.Studio.SourceExport;

internal static class AdvisoryExportTests
{
    public static void Run()
    {
        string root = Path.Combine(Path.GetTempPath(), "cw-advisory-" + Guid.NewGuid().ToString("N"));
        string source = Directory.CreateDirectory(Path.Combine(root, "source")).FullName;
        string output = Directory.CreateDirectory(Path.Combine(root, "output")).FullName;
        try
        {
            string project = Path.Combine(source, "Sample.csproj");
            File.WriteAllText(project, "<Project Sdk=\"Microsoft.NET.Sdk\" />");
            File.WriteAllText(Path.Combine(source, "Device.cs"), "using Microsoft.Extensions.Logging; namespace Sample; public class Device { public ILogger<Device>? Logger; }");
            var snapshot = PassiveSourceExport.Scan(project);
            if (!snapshot.Diagnostics.Any(d => d.Contains("CS0234", StringComparison.Ordinal) || d.Contains("CS0246", StringComparison.Ordinal)))
                throw new Exception("Expected advisory missing-reference diagnostics.");
            var plan = PassiveSourceExport.Plan(snapshot, [snapshot.Types.Single().Id]);
            string result = PassiveSourceExport.WriteDraft(plan, output, null);
            if (!File.Exists(Path.Combine(result, "export-manifest.json")) || Directory.GetFiles(result, "*.cs").Length != 1)
                throw new Exception("Advisory diagnostics must not prevent an explicitly unqualified draft export.");
            if (Directory.GetFiles(result, "*.csproj").Length != 0)
                throw new Exception("Draft export must not masquerade as a complete project import.");
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}
