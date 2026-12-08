using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;

namespace CircuitWeave.Studio.UIv2.Source;

/// <summary>
/// A versioned, immutable UI identity for a document accepted by StudioWorkspaceLoader.
/// Container digests, original raw source bytes, and decoded display hashes are DIFFERENT
/// scopes. No direct file access, Roslyn admission, or hardware proof is authorized.
/// </summary>
public sealed record SourceDocumentIdentity(
    string Schema, string ProjectId, long Revision,
    string InventoryArtifactId, string InventoryArtifactSha256,
    string CapturedArtifactId, string CapturedArtifactSha256,
    string FilePath, string RawCapturedFileSha256, long RawByteLength,
    string Assembly, string TypeSymbol, string? MemberId, string EntryKey)
{
    public const string CurrentSchema = "cwstudio.uiv2.source-document/v1";

    public static SourceDocumentIdentity? Capture(
        StudioWorkspaceSession? session, long revision, SourceOutlineEntry? entry)
    {
        if (session?.SourceInventory?.CapturedSourceFiles is not { } sourceFiles ||
            session.CapturedSourceTexts is null || entry is null ||
            entry.TextState != SourceTextState.Available ||
            entry.File is null || entry.FileSha256 is null ||
            entry.Line is not > 0 || entry.Column is not > 0 || revision < 0) return null;

        // Resolve the complete entry against this session's bounded index. A
        // valid coordinate and member ID must not borrow another overload's key.
        if (SourceWorkspaceIndex.ForAcceptedSession(session).FindUniqueByKey(entry.Key) != entry)
            return null;

        static bool Digest(string? d) => d is { Length: 64 } && d.All(char.IsAsciiHexDigit);
        StudioArtifactInspection[] inventoryArtifacts = session.Artifacts.Where(a =>
            a.Artifact.Kind == StudioArtifactKind.SourceInventory).Take(2).ToArray();
        StudioArtifactInspection[] captureArtifacts = session.Artifacts.Where(a =>
            a.Artifact.Kind == StudioArtifactKind.CapturedSources).Take(2).ToArray();
        if (inventoryArtifacts.Length != 1 || captureArtifacts.Length != 1) return null;
        StudioArtifactInspection inventory = inventoryArtifacts[0]; StudioArtifactInspection capture = captureArtifacts[0];
        if (!Valid(inventory) || !Valid(capture) ||
            !ManifestMember(inventory) || !ManifestMember(capture)) return null;

        // A dictionary with an ignore-case comparer must not silently bridge two
        // differently spelled paths; require one EXACT producer-declared key.
        StudioCapturedSourceFile[] matches = sourceFiles.Where(f => string.Equals(f.Path, entry.File,
            StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
        if (matches.Length != 1 || matches[0].Path != entry.File ||
            !Digest(matches[0].Sha256) || matches[0].Length is < 0 or > 2 * 1024 * 1024 ||
            !string.Equals(matches[0].Sha256, entry.FileSha256, StringComparison.OrdinalIgnoreCase) ||
            session.CapturedSourceTexts.Keys.Count(k =>
                string.Equals(k, entry.File, StringComparison.OrdinalIgnoreCase)) != 1 ||
            !session.CapturedSourceTexts.Keys.Any(k =>
                string.Equals(k, entry.File, StringComparison.Ordinal)))
            return null;

        // Verify that the typed entry is really declared by the present inventory.
        StudioSourceInventorySymbol[] types = session.SourceInventory.Symbols.Where(s =>
            s.Assembly == entry.Assembly && s.Symbol == entry.TypeSymbol).Take(2).ToArray();
        if (types.Length != 1) return null;
        bool declared = entry.MemberId is null
            ? types[0].Declarations.Count(d => d.File == entry.File &&
                d.Line == entry.Line && d.Column == entry.Column) == 1
            : types[0].Members?.Where(m => m.Id == entry.MemberId).Take(2).ToArray() is
                [{ } member] && member.Locations.Count(l => l.File == entry.File &&
                    l.Line == entry.Line && l.Column == entry.Column) == 1;
        if (!declared) return null;

        return new(CurrentSchema, session.Project.ProjectId, revision,
            inventory.Artifact.Id, inventory.ActualSha256.ToLowerInvariant(),
            capture.Artifact.Id, capture.ActualSha256.ToLowerInvariant(),
            entry.File, matches[0].Sha256.ToLowerInvariant(), matches[0].Length,
            entry.Assembly, entry.TypeSymbol, entry.MemberId, entry.Key);

        // Check the ID across all artifact roles, not just the expected kind.
        // An orphaned inspection or a duplicate ID cannot authorize a tab.
        bool ManifestMember(StudioArtifactInspection a) =>
            session.Project.Artifacts.Count(x => x.Id == a.Artifact.Id) == 1 &&
            session.Project.Artifacts.Contains(a.Artifact) &&
            session.Artifacts.Count(x => x.Artifact.Id == a.Artifact.Id) == 1;

        static bool Valid(StudioArtifactInspection a) =>
            a.HasDeclaredDigest && a.Artifact.ByteLength is >= 0 &&
            a.ActualSize == a.Artifact.ByteLength &&
            Digest(a.ActualSha256) &&
            string.Equals(a.ActualSha256, a.Artifact.Sha256, StringComparison.OrdinalIgnoreCase);
    }

    public bool IsCurrent(StudioWorkspaceSession? session, long revision,
        SourceOutlineEntry entry) =>
        Schema == CurrentSchema && Revision == revision &&
        Equals(Capture(session, revision, entry));
}
