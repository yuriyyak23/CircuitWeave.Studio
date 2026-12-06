using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CircuitWeave.Studio.UIv2.Import;

// Explicit local authoring only. No published source bytes, semantic admission,
// compilation, HWIR, RTL, verification, resolver or tool invocation is involved.
internal enum ImportTemplateStep { Source, Types, Readiness, Preview, Destination, Result }

internal sealed record ImportTemplateType(
    string Name, string Kind, string Namespace, int Start, int Length,
    int Members, IReadOnlyList<string> Warnings);

internal sealed record ImportTemplateScan(
    string Path, string RawSha256, IReadOnlyList<ImportTemplateType> Types,
    IReadOnlyList<string> Diagnostics, string Preview);

internal sealed record ImportTemplatePlan(
    string Directory, string OutputPath, string SourceSha256, string Content);

internal sealed record ImportTemplateWriteResult(string Outcome, string Detail);

internal sealed record ImportTemplateUiState(
    ImportTemplateStep Step, ImportTemplateScan? Scan = null,
    ImportTemplatePlan? Plan = null, bool ManuallyReady = false,
    bool Busy = false, string Notice = "",
    ImportTemplateWriteResult? Result = null)
{
    public static ImportTemplateUiState Initial => new(ImportTemplateStep.Source,
        Notice: "Choose a local .cs file. This is a NEW FILE authoring action, not a publication import.");
}

internal static class ImportTemplateWorkflow
{
    public const int MaxSourceBytes = 512 * 1024;
    public const int MaxTypes = 24;
    public const int MaxDiagnostics = 8;

    // Fingerprint ORIGINAL selected bytes. Never claim this is a captured
    // Studio source SHA: it is solely a local stale-input guard.
    public static async Task<ImportTemplateScan> AnalyzeAsync(
        string path, CancellationToken cancellationToken)
    {
        byte[] bytes = await ReadSourceBytesAsync(path, cancellationToken).ConfigureAwait(false);
        return await Task.Run(() => ScanSyntax(path, bytes, cancellationToken),
            cancellationToken).ConfigureAwait(false);
    }

    private static ImportTemplateScan ScanSyntax(string path, byte[] bytes,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        int bom = bytes.Length >= 3 && bytes[0] == 0xef &&
            bytes[1] == 0xbb && bytes[2] == 0xbf ? 3 : 0;
        string source = new UTF8Encoding(false, true).GetString(bytes, bom, bytes.Length - bom);
        SyntaxTree tree = CSharpSyntaxTree.ParseText(source,
            new CSharpParseOptions(LanguageVersion.Latest), cancellationToken: cancellationToken);
        CompilationUnitSyntax root = (CompilationUnitSyntax)tree.GetRoot(cancellationToken);
        string[] diagnostics = tree.GetDiagnostics(cancellationToken)
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .Take(MaxDiagnostics + 1)
            .Select(d => d.Id + ": " + d.GetMessage(CultureInfo.InvariantCulture))
            .ToArray();
        if (diagnostics.Length > MaxDiagnostics)
            throw new InvalidDataException("Too many C# syntax errors; inspect the source separately.");
        BaseTypeDeclarationSyntax[] declarations = root.DescendantNodes()
            .OfType<BaseTypeDeclarationSyntax>().Take(MaxTypes + 1).ToArray();
        if (declarations.Length == 0 || declarations.Length > MaxTypes)
            throw new InvalidDataException("No types or too many declarations (limit " + MaxTypes + ").");

        List<ImportTemplateType> types = new();
        foreach (BaseTypeDeclarationSyntax declaration in declarations)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string kind = declaration switch
            {
                RecordDeclarationSyntax => "record",
                ClassDeclarationSyntax => "class",
                StructDeclarationSyntax => "struct",
                InterfaceDeclarationSyntax => "interface",
                EnumDeclarationSyntax => "enum",
                _ => "type"
            };
            string ns = string.Join(".", declaration.Ancestors()
                .OfType<BaseNamespaceDeclarationSyntax>().Reverse()
                .Select(n => n.Name.ToString()));
            List<string> warnings = new List<string>();
            if (diagnostics.Length != 0) warnings.Add("Syntax errors: review before editing");
            if (declaration.Modifiers.Any(SyntaxKind.PartialKeyword))
                warnings.Add("Partial: only this declaration is included");
            if (declaration.DescendantNodes().Any(n => n is PointerTypeSyntax or UnsafeStatementSyntax))
                warnings.Add("Unsafe/pointers require manual design");
            if (declaration.DescendantNodes().Any(n => n is InvocationExpressionSyntax or
                AwaitExpressionSyntax or LockStatementSyntax or YieldStatementSyntax))
                warnings.Add("Method calls/async/lock/iterator need manual semantics");
            if (declaration.DescendantNodes().Any(n => n is ArrayTypeSyntax or
                ArrayCreationExpressionSyntax))
                warnings.Add("Arrays/memory require manual architecture");
            int count = declaration switch
            {
                TypeDeclarationSyntax t => t.Members.Count,
                EnumDeclarationSyntax e => e.Members.Count,
                _ => 0
            };
            types.Add(new(declaration.Identifier.ValueText, kind, ns,
                declaration.SpanStart, declaration.Span.Length, count, warnings));
        }

        string sha = Convert.ToHexString(SHA256.HashData(bytes));
        string json = JsonSerializer.Serialize(new
        {
            format = "CircuitWeave.Template.v1",
            status = "Unqualified local authoring template - NOT producer evidence",
            manualImplementationRequired = true,
            source = new { name = Path.GetFileName(path), rawByteSha256 = sha,
                byteLength = bytes.Length, note = "Local selection, NOT captured source identity" },
            syntaxDiagnostics = diagnostics,
            declarations = types.Select(t => new
            {
                t.Name, t.Kind, t.Namespace, spanStart = t.Start, spanLength = t.Length,
                memberCount = t.Members, warnings = t.Warnings
            })
        }, new JsonSerializerOptions { WriteIndented = true });
        return new(path, sha, types, diagnostics, json);
    }

    public static ImportTemplatePlan Plan(ImportTemplateScan scan, string destination,
        string? acceptedProjectPath)
    {
        if (!TryDestination(destination, acceptedProjectPath, out string directory, out string reason))
            throw new InvalidDataException(reason);

        foreach (string candidate in OutputCandidates(scan.Path, directory))
        {
            if (!File.Exists(candidate) && !Directory.Exists(candidate))
                return new(directory, candidate, scan.RawSha256, scan.Preview);
        }
        throw new InvalidDataException("No free collision-safe name among 64 candidates.");
    }

    private static IEnumerable<string> OutputCandidates(string source, string directory)
    {
        string stem = new string(Path.GetFileNameWithoutExtension(source)
            .Take(40).Select(c => char.IsLetterOrDigit(c) && c <= 127 || c is '-' or '_' ? c : '_')
            .ToArray()).Trim('_', '-', '.');
        if (stem.Length == 0) stem = "source";

        string upper = stem.ToUpperInvariant();
        if (upper is "CON" or "PRN" or "AUX" or "NUL" ||
            (upper.Length == 4 && char.IsAsciiDigit(upper[3]) &&
                (upper.StartsWith("COM", StringComparison.Ordinal) ||
                 upper.StartsWith("LPT", StringComparison.Ordinal))))
            stem = "source-" + stem;

        for (int suffix = 1; suffix <= 64; suffix++)
            yield return Path.Combine(directory,
                stem + (suffix == 1 ? "" : "-" + suffix.ToString(System.Globalization.CultureInfo.InvariantCulture))
                + ".cwtemplate.json");
    }

    public static async Task<ImportTemplateWriteResult> CreateAsync(
        ImportTemplateScan scan, ImportTemplatePlan plan, string? acceptedProjectPath,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string reason = "Plan does not match the inspected local source.";
        if (!string.Equals(plan.SourceSha256, scan.RawSha256, StringComparison.Ordinal) ||
            !string.Equals(plan.Content, scan.Preview, StringComparison.Ordinal) ||
            !TryDestination(plan.Directory, acceptedProjectPath, out string directory, out reason) ||
            !string.Equals(directory, plan.Directory, StringComparison.OrdinalIgnoreCase) ||
            !OutputCandidates(scan.Path, directory).Contains(plan.OutputPath, StringComparer.Ordinal))
            return new("Blocked", "Output plan or destination is stale/unsafe: " + (reason ?? "plan changed"));

        byte[] current;
        try { current = await ReadSourceBytesAsync(scan.Path, cancellationToken).ConfigureAwait(false); }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
            InvalidDataException or System.Security.SecurityException or ArgumentException)
        { return new("Blocked", "Selected source unavailable: " + ex.GetType().Name); }
        if (!string.Equals(Convert.ToHexString(SHA256.HashData(current)),
            scan.RawSha256, StringComparison.Ordinal))
            return new("Blocked", "Selected C# bytes changed after syntax scan; scan again.");
        cancellationToken.ThrowIfCancellationRequested();
        if (!TryDestination(plan.Directory, acceptedProjectPath, out string recheckedDirectory, out reason) ||
            !string.Equals(recheckedDirectory, directory, StringComparison.OrdinalIgnoreCase))
            return new("Blocked", "Destination changed after source validation: " + reason);
        if (File.Exists(plan.OutputPath) || Directory.Exists(plan.OutputPath))
            return new("Blocked", "Output name became occupied since preview; nothing written.");

        bool created = false;
        bool committed = false;
        try
        {
            await using (FileStream output = new FileStream(plan.OutputPath, FileMode.CreateNew,
                FileAccess.Write, FileShare.None, 4096, FileOptions.Asynchronous))
            {
                created = true;
                await output.WriteAsync(Encoding.UTF8.GetBytes(plan.Content), cancellationToken)
                    .ConfigureAwait(false);
                await output.FlushAsync(cancellationToken).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
            }
            cancellationToken.ThrowIfCancellationRequested();
            committed = true;
            return new("Written", plan.OutputPath);
        }
        catch (OperationCanceledException) { throw; }
        catch (IOException) { return new("Blocked", "CreateNew refused occupied/denied output; no overwrite."); }
        catch (UnauthorizedAccessException) { return new("Blocked", "Access denied; no overwrite."); }
        finally
        {
            if (created && !committed)
            {
                try { File.Delete(plan.OutputPath); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                { throw new CircuitWeave.Studio.ToolProviders.ToolCleanupUnconfirmedException(
                    "Template partial output cleanup unconfirmed; inspect explicit output path.", ex); }
            }
        }
    }

    public static bool TryDestination(string? path, string? acceptedProjectPath,
        out string directory, out string reason)
    {
        directory = "";
        reason = "Choose an existing folder on a local fixed drive.";
        try
        {
            if (string.IsNullOrWhiteSpace(path)) return false;
            directory = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
            string? root = Path.GetPathRoot(directory);
            if (root is null || !Directory.Exists(directory) ||
                new DriveInfo(root).DriveType != DriveType.Fixed ||
                ContainsReparsePoint(directory))
                return false;

            if (!string.IsNullOrWhiteSpace(acceptedProjectPath))
            {
                string publicationDirectory = Path.GetDirectoryName(
                    Path.GetFullPath(acceptedProjectPath))!;
                string a = directory.TrimEnd(Path.DirectorySeparatorChar) +
                    Path.DirectorySeparatorChar;
                string b = publicationDirectory.TrimEnd(Path.DirectorySeparatorChar) +
                    Path.DirectorySeparatorChar;
                if (a.StartsWith(b, StringComparison.OrdinalIgnoreCase) ||
                    b.StartsWith(a, StringComparison.OrdinalIgnoreCase))
                {
                    reason = "Destination overlaps the accepted publication tree.";
                    return false;
                }
            }
            reason = "";
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
            ArgumentException or NotSupportedException or System.Security.SecurityException)
        {
            reason = "Destination rejected: " + ex.GetType().Name;
            return false;
        }
    }

    private static bool ContainsReparsePoint(string path)
    {
        for (DirectoryInfo? item = new DirectoryInfo(path); item is not null; item = item.Parent)
            if ((item.Attributes & FileAttributes.ReparsePoint) != 0) return true;
        return false;
    }

    private static async Task<byte[]> ReadSourceBytesAsync(string path,
        CancellationToken cancellationToken)
    {
        if (!string.Equals(Path.GetExtension(path), ".cs", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Only explicit .cs selection is supported.");
        string full = Path.GetFullPath(path);
        if (ContainsReparsePoint(Path.GetDirectoryName(full)!) ||
            (File.GetAttributes(full) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Linked source path refused.");
        await using FileStream input = new FileStream(full, FileMode.Open, FileAccess.Read,
            FileShare.Read, 4096, FileOptions.Asynchronous | FileOptions.SequentialScan);
        if (input.Length > MaxSourceBytes) throw new InvalidDataException("Source exceeds 512 KiB scan limit.");
        byte[] bytes = new byte[(int)input.Length];
        int offset = 0;
        while (offset < bytes.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int read = await input.ReadAsync(bytes.AsMemory(offset), cancellationToken)
                .ConfigureAwait(false);
            if (read == 0) throw new IOException("Source changed during bounded read.");
            offset += read;
        }
        if (input.ReadByte() >= 0) throw new IOException("Source changed during bounded read.");
        return bytes;
    }
}
