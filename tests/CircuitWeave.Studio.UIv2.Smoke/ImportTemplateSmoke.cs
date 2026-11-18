using CircuitWeave.Studio.UIv2.Import;

// Focused scenarios in the existing UIv2 Smoke job.
// These fixtures are LOCAL AUTHORING inputs, never accepted hardware evidence.
internal static class ImportTemplateSmoke
{
    public static int Run()
    {
        int checks = 0;
        void Check(bool ok, string description)
        {
            checks++;
            if (!ok) throw new InvalidOperationException("Import wizard smoke: " + description);
        }

        string directory = Path.Combine(Path.GetTempPath(), "cw-uiv2-import-" +
            Guid.NewGuid().ToString("N"));
        string pubRoot = Path.Combine(directory, "immutable");
        string outputRoot = Path.Combine(directory, "local-templates");
        string source = Path.Combine(directory, "Demo.cs");
        string publication = Path.Combine(pubRoot, "studio.project.json");
        const string originalSource = "namespace Example; public class Demo { public int N => 2; }";
        const string originalPublication = "{\"testOnlyAcceptedBytes\":true}";
        Directory.CreateDirectory(pubRoot);
        Directory.CreateDirectory(outputRoot);
        try
        {
            File.WriteAllText(publication, originalPublication);
            File.WriteAllText(source, originalSource);
            ImportTemplateScan analyzed = ImportTemplateWorkflow.AnalyzeAsync(
                source, CancellationToken.None).GetAwaiter().GetResult();
            ImportTemplatePlan plan = ImportTemplateWorkflow.Plan(
                analyzed, outputRoot, publication);
            File.WriteAllText(source, originalSource.Replace("=> 2", "=> 3",
                StringComparison.Ordinal));
            ImportTemplateWriteResult changed = ImportTemplateWorkflow.CreateAsync(
                analyzed, plan, publication, CancellationToken.None).GetAwaiter().GetResult();
            Check(changed.Outcome == "Blocked" && !File.Exists(plan.OutputPath) &&
                File.ReadAllText(publication) == originalPublication,
                "source changed after syntax scan => Blocked, no template or publication write");

            File.WriteAllText(source, originalSource);
            analyzed = ImportTemplateWorkflow.AnalyzeAsync(
                source, CancellationToken.None).GetAwaiter().GetResult();
            plan = ImportTemplateWorkflow.Plan(analyzed, outputRoot, publication);
            File.WriteAllText(plan.OutputPath, "occupied");
            ImportTemplateWriteResult collision = ImportTemplateWorkflow.CreateAsync(
                analyzed, plan, publication, CancellationToken.None).GetAwaiter().GetResult();
            ImportTemplatePlan other = ImportTemplateWorkflow.Plan(
                analyzed, outputRoot, publication);
            using CancellationTokenSource canceled = new();
            canceled.Cancel();
            bool cancelled = false;
            try
            {
                _ = ImportTemplateWorkflow.CreateAsync(analyzed, other, publication,
                    canceled.Token).GetAwaiter().GetResult();
            }
            catch (OperationCanceledException) { cancelled = true; }
            Check(collision.Outcome == "Blocked" && cancelled &&
                File.ReadAllText(plan.OutputPath) == "occupied" &&
                !File.Exists(other.OutputPath) &&
                File.ReadAllText(publication) == originalPublication,
                "occupied output and cancel leave immutable publication unchanged");

            var forged = other with
            {
                OutputPath = Path.Combine(outputRoot, "different.cwtemplate.json")
            };
            ImportTemplateWriteResult wrongName = ImportTemplateWorkflow.CreateAsync(
                analyzed, forged, publication, CancellationToken.None).GetAwaiter().GetResult();
            ImportTemplateWriteResult nowInsidePublication = ImportTemplateWorkflow.CreateAsync(
                analyzed, other, Path.Combine(outputRoot, "studio.project.json"),
                CancellationToken.None).GetAwaiter().GetResult();
            Check(wrongName.Outcome == "Blocked" && nowInsidePublication.Outcome == "Blocked" &&
                !File.Exists(forged.OutputPath) && !File.Exists(other.OutputPath),
                "forged name and destination newly overlapping publication block all writes");
            ImportTemplatePlan normalized = ImportTemplateWorkflow.Plan(
                analyzed, outputRoot + Path.DirectorySeparatorChar, publication);
            ImportTemplateWriteResult written = ImportTemplateWorkflow.CreateAsync(
                analyzed, normalized, publication, CancellationToken.None).GetAwaiter().GetResult();
            Check(written.Outcome == "Written" && File.ReadAllText(other.OutputPath) == analyzed.Preview &&
                File.ReadAllText(plan.OutputPath) == "occupied" &&
                File.ReadAllText(publication) == originalPublication,
                "normalized destination writes only the next planned free output");
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
        return checks;
    }
}
