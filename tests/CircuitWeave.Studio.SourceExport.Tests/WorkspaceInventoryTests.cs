using CircuitWeave.Studio.SourceExport;

internal static class WorkspaceInventoryTests
{
    public static void Run()
    {
        string root = Path.Combine(Path.GetTempPath(), "cw-inventory-" + Guid.NewGuid().ToString("N"));
        string inside = Directory.CreateDirectory(Path.Combine(root, "inside")).FullName;
        string first = Directory.CreateDirectory(Path.Combine(root, "first")).FullName;
        string second = Directory.CreateDirectory(Path.Combine(root, "second")).FullName;
        try
        {
            string project = Path.Combine(inside, "Hardware.csproj");
            string firstProject = Path.Combine(first, "First.csproj");
            string secondProject = Path.Combine(second, "Second.csproj");
            string hardware = Path.Combine(inside, "Hardware.cs");
            string host = Path.Combine(inside, "Host.cs");
            string sentinel = Path.Combine(inside, "must-not-exist");
            File.WriteAllText(project, """
                <Project Sdk="Microsoft.NET.Sdk"><ItemGroup>
                  <ProjectReference Include="../first/First.csproj" />
                  <ProjectReference Include="../second/Second.csproj" />
                </ItemGroup><Target Name="Hostile" BeforeTargets="Build">
                  <WriteLinesToFile File="must-not-exist" Lines="executed" />
                </Target></Project>
                """);
            File.WriteAllText(firstProject, "<Project Sdk=\"Microsoft.NET.Sdk\" />");
            File.WriteAllText(secondProject, "<Project Sdk=\"Microsoft.NET.Sdk\" />");
            File.WriteAllText(hardware, "namespace Sample; public class Hardware { public int Run() => Host.Run(); }");
            File.WriteAllText(host, "namespace Sample; public static class Host { public static int Run() => 1; }");

            var partial = WorkspaceInventoryReader.Discover(project, new WorkspaceScope(inside));
            Require(partial.Projects.Length == 1, "The approved project must remain visible.");
            Require(partial.Projects[0].SourceFiles.Length == 2, "Both source files must be listed.");
            Require(partial.Issues.Count(i => i.Code == "CWSE1001") == 2, "Both denied references must be reported in one pass.");
            Require(partial.Issues.Any(i => i.ResolvedPath == firstProject) && partial.Issues.Any(i => i.ResolvedPath == secondProject), "Diagnostics must identify both denied paths.");
            Require(!File.Exists(sentinel), "Passive discovery executed a target.");

            var scope = new WorkspaceScope(root);
            var complete = WorkspaceInventoryReader.Discover(project, scope);
            Require(complete.Projects.Length == 3 && !complete.Issues.Any(i => i.Code == "CWSE1001"), "Explicitly approved sibling projects must be visible together.");
            var snapshot = PassiveSourceExport.Scan(project, scope);
            var selected = SourceSelection.GetTypeIdsForFiles(snapshot, [(project, hardware)]);
            Require(selected.Length == 1 && selected[0].Contains("Hardware", StringComparison.Ordinal), "File selection must choose its own type.");
            Require(!selected.Any(id => id.Contains("Host", StringComparison.Ordinal)), "File selection included an unchecked file.");
            var plan = PassiveSourceExport.Plan(snapshot, selected);
            Require(plan.Preview.Required.Any(id => id.Contains("Host", StringComparison.Ordinal)), "Required dependency of a checked file must not be silently excluded.");
            Require(SourceSelection.GetTypeIdsForFiles(snapshot, [(firstProject, hardware)]).Length == 0, "File identity must include project context.");
            Require(!File.Exists(sentinel), "Passive analysis executed a target.");

            File.WriteAllText(secondProject, "<!DOCTYPE Project [<!ENTITY x SYSTEM 'file:///never'>]><Project>&x;</Project>");
            var invalid = WorkspaceInventoryReader.Discover(project, scope);
            Require(invalid.Projects.Length == 2 && invalid.Issues.Any(i => i.Code == "CWSE2002" && i.ResolvedPath == secondProject), "A prohibited DTD must be reported without hiding other projects.");
            using var cancelled = new CancellationTokenSource();
            cancelled.Cancel();
            try { WorkspaceInventoryReader.Discover(project, scope, cancelled.Token); throw new Exception("Cancellation was ignored."); }
            catch (OperationCanceledException) { }
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }
}
