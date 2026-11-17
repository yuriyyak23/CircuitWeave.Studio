using System.Text.Json;
using CircuitWeave.Studio.WinUI.Components.ImportWizard;

namespace CircuitWeave.Studio.WinUI.Components;

// WinUI-project-local, opt-in, host-side contract checks. Run via --ux12-self-test.
// No GUI, project manifest, hardware evidence or external EDA process is accessed.
internal static class Ux12Smoke
{
    public static int Run(TextWriter output)
    {
        string directory = Path.Combine(Path.GetTempPath(), "circuitweave-ux12-" + Guid.NewGuid().ToString("N"));
        int checkedCount = 0;
        void Assert(bool condition, string label)
        {
            if (!condition) throw new InvalidOperationException("UX12 assertion failed: " + label);
            output.WriteLine("PASS: " + label);
            checkedCount++;
        }
        try
        {
            Directory.CreateDirectory(directory);
            SourceType first = new SourceType("Cpu", "Класс", "Example", Path.Combine(directory, "Cpu.cs"),
                "class Cpu { int A; }", ["поле int A"], ["int"], ["Manual review required"], true);
            SourceType second = first with { File = Path.Combine(directory, "Cpu2.cs") };
            string collision = Path.Combine(directory, "Cpu.cwtemplate.json");
            File.WriteAllText(collision, "ORIGINAL NEVER OVERWRITE");
            SourceType[] types = [first, second];
            ImportPlannedArtifact[] plan = ImportWizardWorkflow.Plan(directory, types).ToArray();
            Assert(plan.Length == 5, "three explicit 8080 sample artifacts and two type templates");
            Assert(plan.Select(p => p.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 5,
                "unique planned destinations across duplicate names");
            Assert(!plan.Any(p => string.Equals(p.Path, collision, StringComparison.OrdinalIgnoreCase)),
                "preexisting template never selected for overwrite");
            Assert(plan.All(p => Path.GetDirectoryName(p.Path) == directory), "exports remain in chosen folder");
            Assert(plan.Where(p => p.SourceKey is not null).All(p => p.JsonPreview is not null),
                "each selected C# type has preview JSON");
            foreach (ImportPlannedArtifact artifact in plan.Where(p => p.SourceKey is not null))
            {
                using JsonDocument json = JsonDocument.Parse(artifact.JsonPreview!);
                JsonElement root = json.RootElement;
                Assert(root.GetProperty("format").GetString() == "CircuitWeave.Template.v1",
                    "template v1 schema preserved");
                Assert(root.GetProperty("manualImplementationRequired").GetBoolean(), "manual review marker");
                Assert(root.GetProperty("origin").GetProperty("file").GetString() is not null,
                    "source origin retained in JSON");
                Assert(!root.TryGetProperty("verified", out _), "no fabricated Verified evidence");
            }
            SourceFile file = new SourceFile(first.File, true);
            List<string> written = new List<string>();
            List<string> failures = new List<string>();
            string target = plan.First(p => p.SourceKey is not null).Path;
            string payload = ImportWizardWorkflow.ContentFor(plan.First(p => p.SourceKey is not null),
                [file], types);
            ImportArtifactWriter.WriteNewFileAsync(target, payload,
                CancellationToken.None, written, failures).GetAwaiter().GetResult();
            Assert(written.Count == 1 && failures.Count == 0, "first CreateNew write succeeds");
            Assert(File.ReadAllText(target) == payload, "written template exactly matches preview");
            ImportArtifactWriter.WriteNewFileAsync(target, "MUST NOT REPLACE",
                CancellationToken.None, written, failures).GetAwaiter().GetResult();
            Assert(written.Count == 1 && failures.Count == 1, "same target skipped, not overwritten");
            Assert(File.ReadAllText(target) == payload, "collision leaves first successful output unchanged");
            Assert(File.ReadAllText(collision) == "ORIGINAL NEVER OVERWRITE", "preexisting file unchanged");
            using CancellationTokenSource cancelled = new CancellationTokenSource();
            cancelled.Cancel();
            string cancelledTarget = Path.Combine(directory, "cancelled.cwtemplate.json");
            try
            {
                ImportArtifactWriter.WriteNewFileAsync(cancelledTarget, payload,
                    cancelled.Token, written, failures).GetAwaiter().GetResult();
                throw new InvalidOperationException("Cancellation was not observed");
            }
            catch (OperationCanceledException) { }
            Assert(!File.Exists(cancelledTarget), "pre-cancelled write creates no target");
            Assert(ImportWizardWorkflow.WarningSummary(types).Sum(x => x.Count) == 2,
                "warning summary observes source warnings without asserting semantic admission");
            // UX12 post-merge: source paths are not sufficient freshness evidence.
            string sourcePath = Path.Combine(directory, "freshness-check.cs");
            File.WriteAllText(sourcePath, "namespace Demo; class C { int A; }");
            (IReadOnlyList<SourceFile> Files, IReadOnlyList<SourceType> Types) analyzed = SourceAnalyzer.AnalyzeAsync([sourcePath], CancellationToken.None)
                .GetAwaiter().GetResult();
            Assert(analyzed.Files.Count == 1 && analyzed.Files[0].TextSha256 is not null,
                "Roslyn intake fingerprints the exact decoded text it analyzed");
            Assert(ImportWizardWorkflow.ValidateAnalyzedSourcesAsync(analyzed.Files, CancellationToken.None)
                .GetAwaiter().GetResult() is null, "unchanged analyzed source is accepted");
            File.WriteAllText(sourcePath, "namespace Demo; class C { long A; }");
            Assert(ImportWizardWorkflow.ValidateAnalyzedSourcesAsync(analyzed.Files, CancellationToken.None)
                .GetAwaiter().GetResult() is not null,
                "same path with changed C# content is stale and must block Create");
            File.Delete(sourcePath);
            Assert(ImportWizardWorkflow.ValidateAnalyzedSourcesAsync(analyzed.Files, CancellationToken.None)
                .GetAwaiter().GetResult() is not null, "disappearing source blocks Create");

            Assert(ImportWizardWorkflow.ValidateAnalyzedSourcesAsync(
                [new SourceFile(sourcePath, true, Error: "access denied")], CancellationToken.None)
                .GetAwaiter().GetResult() is not null,
                "selected failed read cannot become a template input");
            Assert(ImportWizardWorkflow.ValidateAnalyzedSourcesAsync(
                [new SourceFile(sourcePath, true)], CancellationToken.None)
                .GetAwaiter().GetResult() is not null,
                "un-analyzed selected file is rejected");
            Assert(ImportWizardWorkflow.ValidateAnalyzedSourcesAsync(
                [new SourceFile(sourcePath, false)], CancellationToken.None)
                .GetAwaiter().GetResult() is not null,
                "empty source selection cannot pass integrity gate");
            using (CancellationTokenSource cancelledValidation = new CancellationTokenSource())
            {
                cancelledValidation.Cancel();
                try
                {
                    ImportWizardWorkflow.ValidateAnalyzedSourcesAsync(analyzed.Files, cancelledValidation.Token)
                        .GetAwaiter().GetResult();
                    throw new InvalidOperationException("Validation cancellation was not observed");
                }
                catch (OperationCanceledException) { }
                Assert(true, "source revalidation observes cancellation");
            }
            IReadOnlyList<SourceFile> mergedFiles = ImportWizardWorkflow.MergeScannedFiles(
                [new SourceFile(sourcePath, false), new SourceFile("manual.cs", true)],
                [sourcePath, "new.cs", "new.cs"]);
            Assert(mergedFiles.Count == 3, "rescan merges duplicate paths and manual file picks");
            Assert(mergedFiles.Single(f => f.Path == sourcePath).Selected == false,
                "rescan preserves previous unchecked selection");
            Assert(mergedFiles.Single(f => f.Path == "manual.cs").Selected,
                "rescan retains a manually added selected file");
            Assert(mergedFiles.Single(f => f.Path == "new.cs").Selected,
                "rescan selects only newly discovered C# files by default");
            output.WriteLine("UX12: PASS (" + checkedCount + " local assertions; native Windows GUI NotRun)");
            return 0;
        }
        catch (Exception ex)
        {
            output.WriteLine("UX12: FAIL · " + ex);
            return 1;
        }
        finally
        {
            try { if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true); }
            catch (IOException) { output.WriteLine("Cleanup warning: " + directory); }
            catch (UnauthorizedAccessException) { output.WriteLine("Cleanup permission warning: " + directory); }
        }
    }
}
