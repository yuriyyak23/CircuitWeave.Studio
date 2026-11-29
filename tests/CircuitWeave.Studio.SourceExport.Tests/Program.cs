using CircuitWeave.Studio.SourceExport;
using CircuitWeave.Studio.Integration;
using System.Text.Json;

string root = Path.Combine(Path.GetTempPath(), "cw export test-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
try
{
    Check(root.Contains(' '), "Workspace fixture path contains spaces");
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
    string sln = Path.Combine(source, "Sample.sln");
    File.WriteAllText(sln, "Project(\"{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}\") = \"Sample\", \"Sample.csproj\", \"{11111111-1111-1111-1111-111111111111}\"\nEndProject\n");
    Check(PassiveSourceExport.Scan(sln).Types.Length == 3, "SLN discovery");
    Check(PassiveSourceExport.Scan(project).Types.Length == 3, "CSPROJ discovery");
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
    Refuse(() => PassiveSourceExport.WriteDraft(plan, output, Path.Combine(output, "studio.project.json")));
    string expected = PassiveSourceExport.DestinationPath(plan, output);
    string result = PassiveSourceExport.WriteDraft(plan, output, null);
    Check(result == expected, "Exact output path");
    Check(File.Exists(Path.Combine(result, "export-manifest.json")), "Manifest committed");
    using (JsonDocument draftManifest = JsonDocument.Parse(await File.ReadAllBytesAsync(Path.Combine(result, "export-manifest.json"))))
    {
        JsonElement draft = draftManifest.RootElement;
        Check(draft.GetProperty("coverage").GetString() == "ExplicitFilesOnly" &&
            draft.GetProperty("compiler").GetString() == "CompilerNotRun" &&
            draft.GetProperty("handoff").GetString() == "CompilerHandoffBlocked",
            "Draft manifest identifies ExplicitFilesOnly coverage and blocked compiler handoff");
    }
    var loaded = await new StudioWorkspaceLoader().OpenAsync(Path.Combine(result, "studio.project.json"));
    Console.WriteLine("Draft loader: " + loaded.Success + " " + loaded.Error + " inventory=" + (loaded.Value?.SourceInventory is not null) + " texts=" + loaded.Value?.CapturedSourceTexts?.Count);
    Check(loaded.Success && loaded.Value?.SourceInventory is { IsLocalDraft: true, ProducerCheckedFiles: null } &&
        loaded.Value.CapturedSourceTexts?.Count == plan.Preview.Files.Length &&
        loaded.Value.SourceInventory.Symbols.Any(s => s.Symbol.EndsWith(".Alu", StringComparison.Ordinal)),
        "Local draft is accepted with checked bytes and no producer capture claim");
    File.AppendAllText(Path.Combine(result, "captured-sources.json"), " ");
    var damaged = await new StudioWorkspaceLoader().OpenAsync(Path.Combine(result, "studio.project.json"));
    Check(!damaged.Success || damaged.Value?.CapturedSourceTexts is null,
        "Changed captured bytes cannot be admitted");
    Check(!Directory.GetFiles(result, "*.cs").Any(f => File.ReadAllText(f).Contains("class Host")), "Host excluded");
    Check(File.ReadAllText(code).Contains("class Host"), "Original unchanged");
    Refuse(() => PassiveSourceExport.WriteDraft(plan, output, null));
    File.AppendAllText(code, " ");
    Refuse(() => PassiveSourceExport.WriteDraft(plan, output, null));
    File.WriteAllText(project, "<!DOCTYPE Project [<!ENTITY x SYSTEM 'file:///never'>]><Project>&x;</Project>");
    Refuse(() => PassiveSourceExport.Scan(project));
    string multi = Directory.CreateDirectory(Path.Combine(root, "multi")).FullName;
    string hw = Directory.CreateDirectory(Path.Combine(multi, "Hardware")).FullName;
    string contract = Directory.CreateDirectory(Path.Combine(multi, "Contracts")).FullName;
    File.WriteAllText(Path.Combine(hw, "Hardware.csproj"), "<Project Sdk=\"Microsoft.NET.Sdk\"><ItemGroup><ProjectReference Include=\"../Contracts/Contracts.csproj\" /></ItemGroup></Project>");
    File.WriteAllText(Path.Combine(contract, "Contracts.csproj"), "<Project Sdk=\"Microsoft.NET.Sdk\" />");
    File.WriteAllText(Path.Combine(hw, "Alu.cs"), "namespace H; public class Alu { public int F() => C.Helper.F(); }");
    File.WriteAllText(Path.Combine(contract, "Helper.cs"), "namespace C; public static class Helper { public static int F() => 1; }");
    string multiSolution = Path.Combine(multi, "Multi.slnx");
    File.WriteAllText(multiSolution, "<Solution><Project Path=\"Hardware/Hardware.csproj\" /><Project Path=\"Contracts/Contracts.csproj\" /></Solution>");
    var multiScan = PassiveSourceExport.Scan(multiSolution);
    var multiPlan = PassiveSourceExport.Plan(multiScan, [multiScan.Types.Single(x => x.Project.StartsWith("Hardware/")).Id]);
    Check(multiPlan.Preview.Required.Any(x => x.StartsWith("Contracts::", StringComparison.Ordinal)), "Cross-project dependency");
    Check(multiPlan.Preview.Files.Select(x => x.Project).Distinct().Count() == 2, "Distinct project origin");
    SourceEncodingRegression.Run(root);
    WorkspaceScopeTests.Run();
    WorkspaceInventoryTests.Run();
    DestinationValidationTests.Run();
    SourceExportRetryTests.Run();
    AdvisoryExportTests.Run();
    SevenFileExportTests.Run();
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
