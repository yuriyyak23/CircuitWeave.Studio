using CircuitWeave.Studio.SourceExport;

internal static class DestinationValidationTests
{
    public static void Run()
    {
        string root = Path.Combine(Path.GetTempPath(), "cw-destination-" + Guid.NewGuid().ToString("N"));
        string source = Directory.CreateDirectory(Path.Combine(root, "source")).FullName;
        string nested = Directory.CreateDirectory(Path.Combine(source, "out")).FullName;
        string otherSource = Directory.CreateDirectory(Path.Combine(root, "other-source")).FullName;
        string output = Directory.CreateDirectory(Path.Combine(root, "output")).FullName;
        string publication = Directory.CreateDirectory(Path.Combine(root, "publication")).FullName;
        string publicationChild = Directory.CreateDirectory(Path.Combine(publication, "child")).FullName;
        try
        {
            var scope = new WorkspaceScope(source, [otherSource]);
            PassiveSourceExport.ValidateDestination(scope, output, null);
            string project = Path.Combine(source, "Hardware.csproj");
            File.WriteAllText(project, "<Project Sdk=\"Microsoft.NET.Sdk\" />");
            File.WriteAllText(Path.Combine(source, "Hardware.cs"), "namespace Example; public class Hardware { }");
            var snapshot = PassiveSourceExport.Scan(project, scope);
            var plan = PassiveSourceExport.Plan(snapshot, [snapshot.Types.Single().Id]);
            string result = PassiveSourceExport.WriteDraft(plan, output, null);
            if (!File.Exists(Path.Combine(result, "export-manifest.json")) || !Directory.GetFiles(result, "*.cs").Any())
                throw new Exception("Successful validation must allow a real draft export.");
            try { PassiveSourceExport.WriteDraft(plan, output, null); throw new Exception("Occupied output was overwritten."); }
            catch (IOException ex) when (ex.Message.Contains("already exists", StringComparison.OrdinalIgnoreCase)
                && ex.Message.Contains(result, StringComparison.Ordinal)) { }
            Refuse(() => PassiveSourceExport.ValidateDestination(scope, source, null), "read root");
            Refuse(() => PassiveSourceExport.ValidateDestination(scope, nested, null), "read root");
            Refuse(() => PassiveSourceExport.ValidateDestination(scope, root, null), "read root");
            Refuse(() => PassiveSourceExport.ValidateDestination(scope, otherSource, null), "read root");
            Refuse(() => PassiveSourceExport.ValidateDestination(scope, Path.Combine(root, "missing"), null), "does not exist");
            Refuse(() => PassiveSourceExport.ValidateDestination(scope, publicationChild, Path.Combine(publication, "studio.project.json")), "publication");
            File.WriteAllText(Path.Combine(publication, "studio.project.json"), "{}");
            Refuse(() => PassiveSourceExport.ValidateDestination(scope, publicationChild, null), "publication");
            string link = Path.Combine(root, "link");
            try { Directory.CreateSymbolicLink(link, output); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException) { return; }
            try { PassiveSourceExport.ValidateDestination(scope, link, null); throw new Exception("A linked export directory was accepted."); }
            catch (InvalidDataException) { }
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private static void Refuse(Action action, string expected)
    {
        try { action(); }
        catch (InvalidDataException ex) when (ex.Message.Contains(expected, StringComparison.OrdinalIgnoreCase)) { return; }
        throw new Exception("Expected an actionable destination validation failure containing: " + expected);
    }
}
