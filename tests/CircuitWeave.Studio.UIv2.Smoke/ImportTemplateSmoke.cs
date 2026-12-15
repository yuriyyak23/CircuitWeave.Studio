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
            // TEST-ONLY authoring draft. No MSBuild evaluation or producer execution.
            string projectPath = Path.Combine(directory, "src", "Device.csproj");
            byte[] contextBytes = System.Text.Encoding.UTF8.GetBytes(
                """{"schemaVersion":"circuitweave.csharp-hls-semantic-context/v1","configuration":"Release"}""");
            var expectedContext = contextBytes.ToArray();
            var captureDraft = CSharpHlsProjectCaptureDraft.Create(directory, projectPath, contextBytes);
            Check(captureDraft.ReadRoot == Path.GetFullPath(directory) &&
                captureDraft.ProjectPath == Path.GetFullPath(projectPath) &&
                captureDraft.RelativeProject == "src/Device.csproj" && captureDraft.Configuration == "Release",
                "project capture draft preserves exact lexical selection and explicit configuration");
            contextBytes[0] = 0;
            byte[] copy = captureDraft.CopySemanticContext();
            copy[0] = 0;
            Check(captureDraft.CopySemanticContext().SequenceEqual(expectedContext),
                "caller and returned byte arrays cannot mutate frozen draft");
            Check(captureDraft.RequireTargetHint("net10.0") == "net10.0" &&
                captureDraft.RequireTargetHint("net11.0") == "net11.0" &&
                !CSharpHlsProjectCaptureDraft.IsSupportedTargetHint(null),
                "manual TFM choices preserve current host-supported hints without a default");
            bool Refuses(Action action)
            {
                try { action(); return false; }
                catch (InvalidDataException) { return true; }
            }
            Check(Refuses(() => captureDraft.RequireTargetHint(null)) &&
                Refuses(() => captureDraft.RequireTargetHint("net8.0")) &&
                Refuses(() => captureDraft.RequireTargetHint(" net11.0")),
                "missing or unsupported target hint refused");
            Check(Refuses(() => CSharpHlsProjectCaptureDraft.Create(directory,
                    Path.Combine(directory + "-outside", "Other.csproj"), expectedContext)) &&
                Refuses(() => CSharpHlsProjectCaptureDraft.Create(directory, "relative.csproj", expectedContext)) &&
                Refuses(() => CSharpHlsProjectCaptureDraft.Create(directory, Path.Combine(directory, "Other.sln"), expectedContext)),
                "outside, relative and unsupported solution inputs refused before capture");
            Check(Refuses(() => CSharpHlsProjectCaptureDraft.Create(directory, projectPath, ReadOnlyMemory<byte>.Empty)) &&
                Refuses(() => CSharpHlsProjectCaptureDraft.Create(directory, projectPath,
                    System.Text.Encoding.UTF8.GetBytes("{}"))) &&
                Refuses(() => CSharpHlsProjectCaptureDraft.Create(directory, projectPath,
                    System.Text.Encoding.UTF8.GetBytes("{"))),
                "empty, missing configuration and malformed context refused");
            Check(Refuses(() => CSharpHlsProjectCaptureDraft.Create(directory, projectPath,
                    System.Text.Encoding.UTF8.GetBytes("""{"schemaVersion":"circuitweave.csharp-hls-semantic-context/v1","configuration":"AnyCPU"}"""))) &&
                Refuses(() => CSharpHlsProjectCaptureDraft.Create(directory, projectPath,
                    System.Text.Encoding.UTF8.GetBytes("""{"schemaVersion":"circuitweave.csharp-hls-semantic-context/v2","configuration":"Debug"}"""))),
                "unknown configuration and schema refused");
            string contextFile = Path.Combine(directory, "semantic-context.json");
            File.WriteAllBytes(contextFile, expectedContext);
            Check(CSharpHlsProjectCaptureDraft.ReadSemanticContextAsync(contextFile, CancellationToken.None)
                    .GetAwaiter().GetResult().SequenceEqual(expectedContext),
                "bounded read preserves exact context bytes");
            File.WriteAllBytes(contextFile, Array.Empty<byte>());
            Check(Refuses(() => CSharpHlsProjectCaptureDraft.ReadSemanticContextAsync(contextFile, CancellationToken.None)
                    .GetAwaiter().GetResult()), "empty file refused before allocation");
            using (var oversized = new FileStream(contextFile, FileMode.Open, FileAccess.Write))
                oversized.SetLength(12L * 1024 * 1024 + 1);
            Check(Refuses(() => CSharpHlsProjectCaptureDraft.ReadSemanticContextAsync(contextFile, CancellationToken.None)
                    .GetAwaiter().GetResult()), "oversized file refused before allocation");
            using (var stoppedRead = new CancellationTokenSource())
            {
                stoppedRead.Cancel();
                bool cancelledRead = false;
                try { _ = CSharpHlsProjectCaptureDraft.ReadSemanticContextAsync(contextFile, stoppedRead.Token).GetAwaiter().GetResult(); }
                catch (OperationCanceledException) { cancelledRead = true; }
                Check(cancelledRead, "cancelled context read does not open or admit input");
            }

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
