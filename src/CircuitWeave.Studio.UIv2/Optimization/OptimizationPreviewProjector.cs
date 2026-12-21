using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;

namespace CircuitWeave.Studio.UIv2.Optimization;

/// <summary>
/// Copies only facts already admitted by StudioWorkspaceLoader. The source is an
/// inspected MLIR artifact, not a pass execution report or a canonical IR digest.
/// </summary>
public sealed record OptimizationArtifactCapture(
    string ArtifactId, string AbsolutePath, string ActualSha256, long ActualSize,
    bool HasDeclaredDigest, string? DeclaredSha256, long? DeclaredSize);

public sealed record OptimizationPreviewCapture(
    string ArtifactId, string AbsolutePath, string Sha256, long Size,
    bool HasDeclaredDigest, string? Text, string? UnavailableReason);

/// <summary>UI key: never join or restore a document by display name/module name.</summary>
public sealed record OptimizationViewerKey(
    string ProjectId, long AcceptedRevision, string ArtifactId, string Sha256, string ViewKind)
{
    public const string MlirText = "mlir-text";

    public bool IsCurrent(string projectId, long revision, string artifactId,
        string digest, string viewKind = MlirText) =>
        string.Equals(ProjectId, projectId, StringComparison.Ordinal) &&
        AcceptedRevision == revision &&
        string.Equals(ArtifactId, artifactId, StringComparison.Ordinal) &&
        string.Equals(Sha256, digest, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(ViewKind, viewKind, StringComparison.Ordinal);
}

public enum OptimizationPreviewState { Inspected, Unsupported }

public sealed record OptimizationTextLine(int Number, string Text, int Offset = 0,
    int OriginalLength = 0, bool Partial = false);
public sealed record OptimizationLexicalMarker(int Line, string Label);
public sealed record OptimizationTextHit(int Line, int Column, string Snippet);

public sealed record OptimizationPreviewDocument(
    OptimizationViewerKey Key,
    string OriginPath,
    long InspectedSize,
    bool HasDeclaredDigest,
    OptimizationPreviewState State,
    string Detail,
    IReadOnlyList<OptimizationTextLine> Lines,
    IReadOnlyList<OptimizationLexicalMarker> Markers,
    bool Truncated)
{
    public bool HasText => State == OptimizationPreviewState.Inspected;
    // A loader inspection without a complete declared SHA+length remains a
    // legacy read-only observation, never exact manifest provenance.
    public bool ExactDeclaredIdentity { get; init; }
}

public sealed record OptimizationPublicationPreview(
    IReadOnlyList<OptimizationPreviewDocument> Documents, int? TotalMlirArtifacts,
    string? RawManifestSha256, string? Refusal)
{
    public const string Scope = "Publication-wide MLIR · selected-root / pass / schedule relation NotEstablished";
}

/// <summary>
/// Pure, bounded, read-only projection. No file reads, MLIR parsing, tools,
/// planner data, pass timeline, or inferred before/after association.
/// </summary>
public static class OptimizationPreviewProjector
{
    public const int MaxArtifacts = 96;
    public const int MaxInventoryItems = 12_000;
    public const int MaxDecodedPreviews = 8;
    public const int MaxCharacters = 1_000_000;
    public const int MaxLines = 20_000;
    public const int MaxLineCharacters = 384;
    public const int MaxMarkers = 160;
    public const int MaxHits = 40;
    public const int MaxSearchLength = 128;
    public const int PageLines = 42;

    /// <summary>
    /// Projection of an already accepted session, not a loader, hash verifier,
    /// or execution lock. Refuse an incomplete or ambiguous MLIR catalog as a
    /// whole instead of showing an arbitrary prefix or matching by path/name.
    /// </summary>
    public static OptimizationPublicationPreview CapturePublication(
        StudioWorkspaceSession session, long acceptedRevision,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        cancellationToken.ThrowIfCancellationRequested();
        string? manifestSha = IsSha256(session.ProjectManifestSha256)
            ? session.ProjectManifestSha256 : null;
        OptimizationPublicationPreview Refuse(string reason, int? count = null) =>
            new([], count, manifestSha, reason);
        if (acceptedRevision < 0 || string.IsNullOrWhiteSpace(session.Project.ProjectId))
            return Refuse("Invalid accepted publication identity.");
        if (session.Project.Artifacts.Count > MaxInventoryItems ||
            session.Artifacts.Count > MaxInventoryItems ||
            (session.MlirPreviews?.Count ?? 0) > MaxDecodedPreviews)
            return Refuse("OverBudget: publication inventory or decoded preview count exceeds the review limit.");

        Dictionary<string, StudioArtifactReference?> declared = new Dictionary<string, StudioArtifactReference?>(StringComparer.Ordinal);
        Dictionary<string, StudioArtifactInspection?> inspected = new Dictionary<string, StudioArtifactInspection?>(StringComparer.Ordinal);
        HashSet<string> mlirIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (StudioArtifactReference item in session.Project.Artifacts)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(item.Id)) return Refuse("Invalid manifest artifact ID.");
            if (!declared.TryAdd(item.Id, item)) declared[item.Id] = null;
            if (item.Kind == StudioArtifactKind.Mlir) mlirIds.Add(item.Id);
        }
        foreach (StudioArtifactInspection item in session.Artifacts)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(item.Artifact.Id)) return Refuse("Invalid inspection artifact ID.");
            if (!inspected.TryAdd(item.Artifact.Id, item)) inspected[item.Artifact.Id] = null;
            if (item.Artifact.Kind == StudioArtifactKind.Mlir) mlirIds.Add(item.Artifact.Id);
        }
        if (mlirIds.Count > MaxArtifacts)
            return Refuse("OverBudget: MLIR catalog exceeds the review limit; no prefix selected.", mlirIds.Count);

        List<OptimizationArtifactCapture> artifacts = [];
        foreach (string? id in mlirIds.OrderBy(x => x, StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!declared.TryGetValue(id, out StudioArtifactReference? reference) || reference is null ||
                !inspected.TryGetValue(id, out StudioArtifactInspection? inspection) || inspection is null ||
                reference.Kind != StudioArtifactKind.Mlir || inspection.Artifact != reference)
                return Refuse("Ambiguous, missing or mismatched MLIR manifest / inspection identity.", mlirIds.Count);
            artifacts.Add(new(id, inspection.AbsolutePath, inspection.ActualSha256,
                inspection.ActualSize, inspection.HasDeclaredDigest, reference.Sha256, reference.ByteLength));
        }
        List<OptimizationPreviewCapture> previews = [];
        foreach (StudioMlirPreview preview in session.MlirPreviews ?? [])
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!mlirIds.Contains(preview.ArtifactId))
                return Refuse("Decoded MLIR preview does not belong to this publication catalog.", mlirIds.Count);
            previews.Add(new(preview.ArtifactId, preview.AbsolutePath, preview.Sha256,
                preview.Size, preview.HasDeclaredDigest, preview.Text, preview.UnavailableReason));
        }
        return new(Capture(session.Project.ProjectId, acceptedRevision, artifacts, previews,
            cancellationToken), mlirIds.Count, manifestSha, null);
    }

    public static IReadOnlyList<OptimizationPreviewDocument> Capture(
        string projectId, long acceptedRevision,
        IEnumerable<OptimizationArtifactCapture> artifacts,
        IEnumerable<OptimizationPreviewCapture>? previews,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(artifacts);
        cancellationToken.ThrowIfCancellationRequested();
        // Inspect one extra item before accepting a complete bounded catalog.
        // A duplicate outside the former prefix must not become selectable.
        OptimizationArtifactCapture[] source = artifacts.Take(MaxArtifacts + 1).ToArray();
        cancellationToken.ThrowIfCancellationRequested();
        OptimizationPreviewCapture[] captured = (previews ?? []).Take(MaxDecodedPreviews + 1).ToArray();
        cancellationToken.ThrowIfCancellationRequested();
        if (source.Length > MaxArtifacts || captured.Length > MaxDecodedPreviews) return [];
        Dictionary<string, int> counts = source.GroupBy(a => a.ArtifactId ?? "", StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
        List<OptimizationPreviewDocument> result = new List<OptimizationPreviewDocument>(source.Length);

        foreach (OptimizationArtifactCapture? artifact in source)
        {
            cancellationToken.ThrowIfCancellationRequested();
            OptimizationViewerKey key = new OptimizationViewerKey(projectId, acceptedRevision,
                artifact.ArtifactId, artifact.ActualSha256, OptimizationViewerKey.MlirText);
            OptimizationPreviewDocument Refuse(string reason) =>
                new(key, artifact.AbsolutePath, artifact.ActualSize, artifact.HasDeclaredDigest,
                    OptimizationPreviewState.Unsupported, reason, [], [], false);

            if (string.IsNullOrWhiteSpace(projectId) || acceptedRevision < 0 ||
                string.IsNullOrWhiteSpace(artifact.ArtifactId) ||
                string.IsNullOrWhiteSpace(artifact.AbsolutePath) ||
                !IsSha256(artifact.ActualSha256) || artifact.ActualSize < 0)
            {
                result.Add(Refuse("Invalid inspected artifact identity, digest or size."));
                continue;
            }

            if (counts[artifact.ArtifactId ?? ""] != 1)
            {
                result.Add(Refuse("Ambiguous duplicate MLIR artifact ID; selection blocked."));
                continue;
            }

            if (artifact.HasDeclaredDigest != (artifact.DeclaredSha256 is not null) ||
                (artifact.HasDeclaredDigest && !IsSha256(artifact.DeclaredSha256)) ||
                (artifact.DeclaredSha256 is not null &&
                 !SameDigest(artifact.DeclaredSha256, artifact.ActualSha256)) ||
                (artifact.DeclaredSize is { } declaredSize && declaredSize != artifact.ActualSize))
            {
                result.Add(Refuse("Declared and inspected artifact digest/size disagree."));
                continue;
            }

            OptimizationPreviewCapture[] matches = captured.Where(p =>
                string.Equals(p.ArtifactId, artifact.ArtifactId, StringComparison.Ordinal))
                .Take(2).ToArray();
            if (matches.Length != 1)
            {
                result.Add(Refuse(matches.Length == 0
                    ? "Accepted MLIR text preview unavailable (loader captures at most 8)."
                    : "Ambiguous duplicate MLIR text previews; selection blocked."));
                continue;
            }

            OptimizationPreviewCapture preview = matches[0];
            if (!SameDigest(preview.Sha256, artifact.ActualSha256) ||
                preview.Size != artifact.ActualSize ||
                preview.HasDeclaredDigest != artifact.HasDeclaredDigest ||
                !string.Equals(preview.AbsolutePath, artifact.AbsolutePath,
                    OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase :
                        StringComparison.Ordinal))
            {
                result.Add(Refuse("Inspected artifact and MLIR preview identities disagree."));
                continue;
            }

            if (preview.Text is not null && !string.IsNullOrEmpty(preview.UnavailableReason))
            {
                result.Add(Refuse("Contradictory decoded MLIR preview: text and refusal both present."));
                continue;
            }

            if (preview.Text is null)
            {
                result.Add(Refuse(string.IsNullOrWhiteSpace(preview.UnavailableReason)
                    ? "Accepted MLIR decoded text is unavailable."
                    : "Accepted MLIR decoded text unavailable: " + preview.UnavailableReason));
                continue;
            }

            // The admitted loader enforces a 1 MB UTF-8 preview limit.
            // Do not accept an unbounded substitute via another consumer.
            if (preview.Text.Length > MaxCharacters || artifact.ActualSize > MaxCharacters ||
                preview.Text.Contains('\0'))
            {
                result.Add(Refuse("MLIR decoded text or raw bytes exceed the preview limit, or contain binary data."));
                continue;
            }

            result.Add(ProjectText(key, artifact, preview.Text, cancellationToken));
        }

        cancellationToken.ThrowIfCancellationRequested();
        return result.AsReadOnly();
    }

    private static OptimizationPreviewDocument ProjectText(
        OptimizationViewerKey key, OptimizationArtifactCapture artifact, string text,
        CancellationToken cancellationToken)
    {
        int limit = Math.Min(text.Length, MaxCharacters);
        if (limit > 0 && limit < text.Length &&
            char.IsHighSurrogate(text[limit - 1]) && char.IsLowSurrogate(text[limit]))
            limit--;

        List<OptimizationTextLine> lines = new List<OptimizationTextLine>();
        List<OptimizationLexicalMarker> markers = new List<OptimizationLexicalMarker>();
        int cursor = 0;
        bool clippedLine = false;
        while (cursor < limit && lines.Count < MaxLines)
        {
            if ((lines.Count & 255) == 0) cancellationToken.ThrowIfCancellationRequested();
            int first = cursor;
            while (cursor < limit && text[cursor] is not ('\r' or '\n'))
            {
                if ((cursor & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();
                cursor++;
            }
            int fullLength = cursor - first;
            int visibleLength = Math.Min(fullLength, MaxLineCharacters);
            if (visibleLength > 0 && visibleLength < fullLength &&
                char.IsHighSurrogate(text[first + visibleLength - 1]) &&
                char.IsLowSurrogate(text[first + visibleLength])) visibleLength--;
            if (visibleLength < fullLength) clippedLine = true;
            string visible = text.Substring(first, visibleLength);
            int lineNumber = lines.Count + 1;
            lines.Add(new(lineNumber, visible, first, fullLength,
                visibleLength < fullLength || (cursor == limit && limit < text.Length)));
            if (markers.Count < MaxMarkers && IsLexicalMarker(visible))
                markers.Add(new(lineNumber, visible.Trim().Length > 100
                    ? visible.Trim()[..100] + "…" : visible.Trim()));

            if (cursor < limit && text[cursor] == '\r') cursor++;
            if (cursor < limit && text[cursor] == '\n') cursor++;
        }
        if (lines.Count == 0) lines.Add(new(1, ""));
        // An ending EOL contributes one more empty decoded line. If the line
        // cap cut that final position, never describe the visible capture as complete.
        bool omittedFinalLine = lines.Count == MaxLines && cursor == limit &&
            limit > 0 && (text[limit - 1] is '\r' or '\n');
        bool truncated = limit < text.Length || cursor < limit ||
            clippedLine || omittedFinalLine;

        cancellationToken.ThrowIfCancellationRequested();
        bool exact = artifact.HasDeclaredDigest && artifact.DeclaredSize == artifact.ActualSize;
        return new(key, artifact.AbsolutePath, artifact.ActualSize, artifact.HasDeclaredDigest,
            OptimizationPreviewState.Inspected,
            (exact ? "Exact declared MLIR SHA+size" : "Inspected MLIR only · exact declared SHA+size NotEstablished") +
                " · lexical outline only · execution NotRun / no admitted pass journal",
            lines.AsReadOnly(), markers.AsReadOnly(), truncated)
        {
            ExactDeclaredIdentity = exact
        };
    }

    private static bool IsLexicalMarker(string line)
    {
        string trimmed = line.TrimStart();
        return StartsToken(trimmed, "hw.module") || StartsToken(trimmed, "module") ||
               StartsToken(trimmed, "builtin.module") || StartsToken(trimmed, "func.func");
    }

    private static bool StartsToken(string line, string token) =>
        line.StartsWith(token, StringComparison.Ordinal) &&
        (line.Length == token.Length ||
         !char.IsLetterOrDigit(line[token.Length]) &&
         line[token.Length] is not ('_' or '.' or '$'));

    public static int PageCount(OptimizationPreviewDocument document) =>
        Math.Max(1, (document.Lines.Count + PageLines - 1) / PageLines);

    public static IReadOnlyList<OptimizationTextLine> Page(
        OptimizationPreviewDocument document, int page)
    {
        int start = Math.Clamp(page, 0, PageCount(document) - 1) * PageLines;
        List<OptimizationTextLine> result = new List<OptimizationTextLine>(PageLines);
        for (int i = start; i < Math.Min(document.Lines.Count, start + PageLines); i++)
            result.Add(document.Lines[i]);
        return result.AsReadOnly();
    }

    public static IReadOnlyList<OptimizationTextHit> Search(
        OptimizationPreviewDocument document, string? query,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!document.HasText || string.IsNullOrWhiteSpace(query) ||
            query.Length > MaxSearchLength) return [];
        List<OptimizationTextHit> hits = new List<OptimizationTextHit>();
        foreach (OptimizationTextLine line in document.Lines)
        {
            if ((line.Number & 255) == 0) cancellationToken.ThrowIfCancellationRequested();
            int from = 0;
            while (from < line.Text.Length && hits.Count < MaxHits)
            {
                int i = line.Text.IndexOf(query, from, StringComparison.OrdinalIgnoreCase);
                if (i < 0) break;
                int start = Math.Max(0, i - 18);
                hits.Add(new(line.Number, i + 1,
                    line.Text.Substring(start, Math.Min(80, line.Text.Length - start))));
                from = i + Math.Max(1, query.Length);
            }
            if (hits.Count == MaxHits) break;
        }
        return hits.AsReadOnly();
    }

    public static bool IsSha256(string? digest) =>
        digest is { Length: 64 } &&
        digest.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f' or
            >= 'A' and <= 'F');

    private static bool SameDigest(string? left, string? right) =>
        IsSha256(left) && IsSha256(right) &&
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
}

internal enum MlirLexemeKind { Comment, String, Operation, Symbol, Type, Number }
internal readonly record struct MlirLexeme(int Start, int Length, MlirLexemeKind Kind);

/// <summary>Display classification of one bounded decoded line.</summary>
internal static class MlirLexicalHighlight
{
    private static readonly Regex Lexemes = new(
        """
        (?<comment>//[^\r\n]*)
        | (?<quoted>"(?:\\[^\r\n]|[^"\\\r\n])*(?:"|\\?$))
        | (?<symbol>[%@^!#][A-Za-z0-9_.$-]+)
        | (?<type>\b(?:i[0-9]+|f16|f32|f64|f80|f128|bf16|index|tensor|memref|vector|complex|tuple)\b)
        | (?<operation>\b(?:module|return|[A-Za-z_]\w*(?:\.[A-Za-z_]\w*)+)\b)
        | (?<number>\b(?:0[xX][0-9a-fA-F]+|[0-9]+(?:\.[0-9]+)?(?:[eE][+-]?[0-9]+)?)\b)
        """,
        RegexOptions.CultureInvariant | RegexOptions.IgnorePatternWhitespace |
        RegexOptions.NonBacktracking);

    internal static IReadOnlyList<MlirLexeme> Classify(string text)
    {
        if (text.Length > OptimizationPreviewProjector.MaxLineCharacters)
            return [];

        List<MlirLexeme> lexemes = [];
        foreach (Match match in Lexemes.Matches(text))
        {
            MlirLexemeKind kind = match.Groups["comment"].Success ? MlirLexemeKind.Comment :
                match.Groups["quoted"].Success ? MlirLexemeKind.String :
                match.Groups["symbol"].Success ? MlirLexemeKind.Symbol :
                match.Groups["type"].Success ? MlirLexemeKind.Type :
                match.Groups["operation"].Success ? MlirLexemeKind.Operation :
                MlirLexemeKind.Number;
            lexemes.Add(new(match.Index, match.Length, kind));
        }
        return lexemes;
    }
}
