using CircuitWeave.Studio.SourceExport;

internal static class SevenFileExportTests
{
    public static void Run()
    {
        string root = Path.Combine(Path.GetTempPath(), "cw-seven-file-" + Guid.NewGuid().ToString("N"));
        string source = Directory.CreateDirectory(Path.Combine(root, "Emulator.Core")).FullName;
        string output = Directory.CreateDirectory(Path.Combine(root, "out")).FullName;
        try
        {
            string project = Path.Combine(source, "emu8080.Core.csproj");
            File.WriteAllText(project, "<Project Sdk=\"Microsoft.NET.Sdk\" />");
            string[] files = ["Bus", "Cpu", "Flags", "Memory", "Ops", "Registers"];
            foreach (string name in files)
            {
                string member = name == "Cpu"
                    ? "public int Step() => Utils.Value(); public Microsoft.Extensions.Logging.ILogger<Cpu>? Logger;"
                    : "public int Value => 1;";
                File.WriteAllText(Path.Combine(source, name + ".cs"), $"namespace Emulator; public class {name} {{ {member} }}");
            }
            File.WriteAllText(Path.Combine(source, "Utils.cs"), "namespace Emulator; public static class Utils { public static int Value() => 1; }");

            var snapshot = PassiveSourceExport.Scan(project);
            var selection = SourceSelection.GetTypeIdsForFiles(snapshot,
                files.Select(name => (project, Path.Combine(source, name + ".cs"))));
            var plan = PassiveSourceExport.Plan(snapshot, selection);
            var preflight = PassiveSourceExport.InspectIntel8080Add(plan);
            if (preflight.Eligible || !preflight.Reason.Contains("reviewed", StringComparison.Ordinal))
                throw new Exception("Unreviewed seven-file project cannot become an Intel 8080 ADD candidate.");
            if (plan.Preview.Roots.Length != 6 || plan.Preview.Required.Length != 1 || plan.Preview.Files.Length != 7)
                throw new Exception("Expected six selected roots and their seventh helper source.");
            if (!plan.Preview.Required.Any(id => id.EndsWith(".Utils", StringComparison.Ordinal)))
                throw new Exception("The dependency was not retained.");
            if (!snapshot.Diagnostics.Any(d => d.Contains("CS0234", StringComparison.Ordinal) || d.Contains("CS0246", StringComparison.Ordinal)))
                throw new Exception("Expected unresolved logger reference to remain visible.");
            string expected = PassiveSourceExport.DestinationPath(plan, output);
            string result = PassiveSourceExport.WriteDraft(plan, output, null);
            if (!string.Equals(expected, result, StringComparison.Ordinal))
                throw new Exception("The returned destination must match the reviewed plan.");
            if (!Directory.Exists(result) || !File.Exists(Path.Combine(result, "export-manifest.json")))
                throw new Exception("Draft output and its manifest must exist at the returned destination.");
            if (Directory.EnumerateFiles(result, "*.cs", SearchOption.AllDirectories).Count() != 7)
                throw new Exception("Draft must physically write every planned source file.");
            if (!File.ReadAllText(Path.Combine(source, "Cpu.cs")).Contains("ILogger<Cpu>", StringComparison.Ordinal))
                throw new Exception("Export must not change the original source.");
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}
