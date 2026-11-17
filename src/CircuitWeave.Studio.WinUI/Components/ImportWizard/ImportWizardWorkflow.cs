using System.Text.Json;
using CircuitWeave.Studio.WinUI.Components.ImportWizard;

namespace CircuitWeave.Studio.WinUI.Components;

// UI-local export plan. A plan is prepared on a user action, NEVER during Render.
// The existing 8080 sample names and CircuitWeave.Template.v1 payloads are retained.
internal sealed record ImportPlannedArtifact(string Path, string Description, string? SourceKey, string? JsonPreview);
internal sealed record ImportWriteResult(string Path, string Outcome, string Detail);

internal static class ImportWizardWorkflow
{
    public static string SourceKey(SourceType type) => type.File + "|" + type.Namespace + "|" + type.Name + "|" + type.StartOffset;

    // Re-scanning a folder adds its discoveries without discarding manually
    // picked paths or resetting an existing checkbox selection.
    public static IReadOnlyList<SourceFile> MergeScannedFiles(
        IReadOnlyList<SourceFile> existing, IReadOnlyList<string> discovered)
    {
        Dictionary<string, SourceFile> merged = new Dictionary<string, SourceFile>(StringComparer.OrdinalIgnoreCase);
        foreach (SourceFile file in existing) merged.TryAdd(file.Path, file);
        foreach (string path in discovered) merged.TryAdd(path, new SourceFile(path, true));
        return merged.Values.OrderBy(f => f.Path, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    // Compare the same decoded C# text that Roslyn analyzed; paths alone are NOT
    // a sufficient freshness check. This does not claim exact original-byte
    // provenance. Runs asynchronously on actions, never in Reactor Render().
    public static async Task<string?> ValidateAnalyzedSourcesAsync(
        IReadOnlyList<SourceFile> files, CancellationToken cancellationToken)
    {
        SourceFile[] selected = files.Where(f => f.Selected).ToArray();
        if (selected.Length == 0) return "Нет выбранных исходников.";
        foreach (SourceFile file in selected)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (file.Error is not null)
                return "Выбранный файл не был прочитан: " + file.Path + ". Исключите его и повторите анализ.";
            if (string.IsNullOrWhiteSpace(file.TextSha256))
                return "Для файла нет подтверждённого снимка синтаксического анализа: " + file.Path + ". Повторите анализ.";
            try
            {
                string current = await File.ReadAllTextAsync(file.Path, cancellationToken).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                if (!string.Equals(SourceAnalyzer.HashDecodedText(current), file.TextSha256, StringComparison.Ordinal))
                    return "Исходный C# изменился после анализа: " + file.Path + ". Повторите анализ до Create.";
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
                or System.Security.SecurityException or NotSupportedException)
            {
                return "Исходный C# больше нельзя прочитать: " + file.Path + " (" + ex.GetType().Name +
                    "). Повторите анализ.";
            }
        }
        return null;
    }

    public static bool TryValidateDestination(string? path, out string directory, out string reason)
    {
        directory = "";
        reason = "Выберите существующую папку на локальном fixed drive.";
        try
        {
            if (string.IsNullOrWhiteSpace(path)) return false;
            directory = Path.GetFullPath(path);
            string? root = Path.GetPathRoot(directory);
            if (root is null || !Directory.Exists(directory) || new DriveInfo(root).DriveType != DriveType.Fixed)
                return false;
            for (DirectoryInfo? part = new(directory); part is not null; part = part.Parent)
            {
                if (part.Exists && (part.Attributes & FileAttributes.ReparsePoint) != 0)
                {
                    reason = "Путь содержит reparse point: " + part.FullName;
                    return false;
                }
            }
            reason = "";
            return true;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            reason = "Невозможно проверить папку: " + ex.Message;
            return false;
        }
    }

    public static IReadOnlyList<ImportPlannedArtifact> Plan(string directory, IReadOnlyList<SourceType> selected)
    {
        // Allocate all paths together so duplicate type names and pre-existing files
        // never silently change the preview. A new collision after preview is SKIPPED.
        HashSet<string> reserved = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, int> nextSuffix = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        string Allocate(string name)
        {
            string extension = name.EndsWith(".cwtemplate.json", StringComparison.OrdinalIgnoreCase)
                ? ".cwtemplate.json" : Path.GetExtension(name);
            string stem = extension.Length == 0 ? name : name[..^extension.Length];
            int first = nextSuffix.TryGetValue(name, out int suffix) ? suffix : 1;
            for (int index = first; ; index++)
            {
                string candidate = Path.Combine(directory, index == 1 ? name : stem + "-" + index + extension);
                if (!File.Exists(candidate) && !Directory.Exists(candidate) && reserved.Add(candidate))
                {
                    nextSuffix[name] = index + 1;
                    return candidate;
                }
            }
        }

        List<ImportPlannedArtifact> result = new List<ImportPlannedArtifact>
        {
            new(Allocate("analysis-8080-import.md"), "Legacy 8080 analysis report (sample-specific)", null, null),
            new(Allocate("hardware-model-8080-agreed.cwtemplate.json"),
                "Legacy 8080 partial hardware model (not verified)", null,
                JsonSerializer.Serialize(SourceAnalyzer.BuildHardwareModel(selected),
                    new JsonSerializerOptions { WriteIndented = true })),
            new(Allocate("interface-decisions-agreed.md"), "Legacy 8080 interface decisions (sample-specific)", null, null)
        };
        DateTimeOffset generated = DateTimeOffset.UtcNow;
        foreach (SourceType type in selected)
        {
            string name = string.Concat(type.Name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
            var payload = new
            {
                format = "CircuitWeave.Template.v1", generatedAtUtc = generated,
                origin = new { file = type.File, @namespace = type.Namespace, type = type.Name },
                kind = type.Kind, members = type.Members, dependencies = type.Dependencies,
                warnings = type.Warnings, manualImplementationRequired = true,
                sourceDeclaration = type.Declaration
            };
            result.Add(new(Allocate(name + ".cwtemplate.json"),
                type.Kind + " " + type.Namespace + "." + type.Name + " · C# syntax only",
                SourceKey(type), JsonSerializer.Serialize(payload,
                    new JsonSerializerOptions { WriteIndented = true })));
        }
        return result;
    }

    public static string ContentFor(ImportPlannedArtifact artifact, IReadOnlyList<SourceFile> files,
        IReadOnlyList<SourceType> selected)
    {
        if (artifact.JsonPreview is not null) return artifact.JsonPreview;
        if (string.Equals(Path.GetFileName(artifact.Path), "interface-decisions-agreed.md", StringComparison.OrdinalIgnoreCase)
            || artifact.Description.StartsWith("Legacy 8080 interface", StringComparison.Ordinal))
            return InterfaceDecisionDocument.Text;
        return SourceAnalyzer.BuildReport(files.Where(f => f.Selected).ToArray(), selected);
    }

    public static IReadOnlyList<(string Kind, int Count)> WarningSummary(IReadOnlyList<SourceType> types)
    {
        return types.SelectMany(t => t.Warnings)
            .GroupBy(w => w.StartsWith("Ошибка синтаксиса:", StringComparison.Ordinal)
                ? "C# syntax errors" : "Manual implementation / source review")
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => (Kind: g.Key, Count: g.Count())).ToArray();
    }
}
