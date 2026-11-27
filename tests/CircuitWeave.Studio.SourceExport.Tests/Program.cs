using CircuitWeave.Studio.SourceExport;

string root = Path.Combine(Path.GetTempPath(), "cw-export-test-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
try
{
    string source = Directory.CreateDirectory(Path.Combine(root, "input")).FullName;
    string output = Directory.CreateDirectory(Path.Combine(root, "output")).FullName;
    string project = Path.Combine(source, "Sample.csproj");
    string code = Path.Combine(source, "Mixed.cs");
    string sentinel = Path.Combine(source, "must-not-exist");
    File.WriteAllText(project, """
        <Project Sdk="Microsoft.NET.Sdk">
          <Target Name="Hostile" BeforeTargets="Build"><WriteLinesToFile File="must-not-exist" Lines="executed"/></Target>
        </Project>
        """);
    File.WriteAllText(code, "namespace Sample; public partial class Alu { public int F() => Helper.F(); } public class Host { } public static class Helper { public static int F() => 1; }");
    File.WriteAllText(Path.Combine(source, "Partial.cs"), "namespace Sample; public partial class Alu { public int G() => 2; }");
    string slnx = Path.Combine(source, "Sample.slnx");
    File.WriteAllText(slnx, "<Solution><Project Path=\"Sample.csproj\" /></Solution>");
    var scan = PassiveSourceExport.Scan(slnx);
    Check(scan.Types.Length == 3, "Three logical types");
    Check(!File.Exists(sentinel), "No build task execution");
    var alu = scan.Types.Single(t => t.Name.EndsWith(".Alu", StringComparison.Ordinal));
    Check(alu.Locations.Length == 2, "Partial declarations");
    var plan = PassiveSourceExport.Plan(scan, [alu.Id]);
    Check(plan.Preview.Required.Any(t => t.EndsWith(".Helper", StringComparison.Ordinal)), "Helper closure");
    Check(plan.Preview.Files.Length == 2, "Two source files");
    Check(plan.Preview.Files.Any(f => f.Extracted), "Mixed file extraction");
    Check(PassiveSourceExport.Plan(scan, [alu.Id]).Preview.Files.SequenceEqual(plan.Preview.Files), "Deterministic plan");
    Refuse(() => PassiveSourceExport.Plan(scan, []));
    Refuse(() => PassiveSourceExport.WriteDraft(plan, source, null));
    string result = PassiveSourceExport.WriteDraft(plan, output, null);
    Check(File.Exists(Path.Combine(result, "export-manifest.json")), "Manifest committed");
    Check(!Directory.GetFiles(result, "*.cs").Any(f => File.ReadAllText(f).Contains("class Host")), "Host excluded");
    Check(File.ReadAllText(code).Contains("class Host"), "Original unchanged");
    Refuse(() => PassiveSourceExport.WriteDraft(plan, output, null));
    File.AppendAllText(code, " ");
    Refuse(() => PassiveSourceExport.WriteDraft(plan, output, null));
    File.WriteAllText(project, "<!DOCTYPE Project [<!ENTITY x SYSTEM 'file:///never'>]><Project>&x;</Project>");
    Refuse(() => PassiveSourceExport.Scan(project));
    Console.WriteLine("Source export draft smoke passed.");
}
finally { Directory.Delete(root, recursive: true); }

static void Check(bool value, string message)
{
    if (!value) throw new Exception(message);
}
static void Refuse(Action action)
{
    try { action(); }
    catch (Exception ex) when (ex is IOException or System.Xml.XmlException or InvalidDataException) { return; }
    throw new Exception("Expected refusal");
}
