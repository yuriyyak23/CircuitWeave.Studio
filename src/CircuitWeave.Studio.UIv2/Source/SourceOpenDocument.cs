using CircuitWeave.Studio.Integration;

namespace CircuitWeave.Studio.UIv2.Source;

/// <summary>
/// One bounded, read-only source FILE view within an accepted UI revision.
/// A display file name is never a tab key. A file tab may be re-anchored to a
/// different overload in the same assembly and published raw captured file.
/// </summary>
public sealed record SourceOpenDocument(
    string Key, SourceDocumentIdentity Identity, string SelectedEntryKey,
    int FirstLine, int ActiveLine, int ActiveColumn, string CodeQuery,
    string GoToText, bool HitsOpen, bool CompareOpen)
{
    public const int MaximumOpenDocuments = 4;

    public static string KeyFor(SourceDocumentIdentity identity)
    {
        ArgumentNullException.ThrowIfNull(identity);
        // Length-prefix producer-supplied strings: neither delimiters nor same-name
        // files from different assemblies/publications can alias another document.
        string[] fields =
        [
            "cwstudio.uiv2.source-file-tab/v1", identity.Schema, identity.ProjectId,
            identity.Revision.ToString(System.Globalization.CultureInfo.InvariantCulture),
            identity.InventoryArtifactId, identity.InventoryArtifactSha256,
            identity.CapturedArtifactId, identity.CapturedArtifactSha256,
            identity.Assembly, identity.FilePath, identity.RawCapturedFileSha256,
            identity.RawByteLength.ToString(System.Globalization.CultureInfo.InvariantCulture)
        ];
        return string.Concat(fields.Select(s => s.Length.ToString(
            System.Globalization.CultureInfo.InvariantCulture) + ":" + s));
    }

    public bool IsCurrent(StudioWorkspaceSession? session, long revision, SourceWorkspaceIndex index)
    {
        if (session is null || Identity.Schema != SourceDocumentIdentity.CurrentSchema ||
            Identity.Revision != revision || Identity.ProjectId != session.Project.ProjectId ||
            !string.Equals(Key, KeyFor(Identity), StringComparison.Ordinal))
            return false;
        SourceOutlineEntry[] entries = index.Entries.Where(e =>
            string.Equals(e.Key, SelectedEntryKey, StringComparison.Ordinal))
            .Take(2).ToArray();
        return entries.Length == 1 && !index.IsAmbiguous(entries[0]) &&
            object.Equals(Identity, SourceDocumentIdentity.Capture(session, revision, entries[0]));
    }

    public static SourceOpenDocument Create(SourceDocumentIdentity identity, SourceOutlineEntry entry) =>
        new(KeyFor(identity), identity, entry.Key,
            Math.Max(1, entry.Line ?? 1), Math.Max(1, entry.Line ?? 1),
            Math.Max(0, entry.Column ?? 0), "", "", false, false);

    public SourceOpenDocument Remember(SourceEditorUiState editor) => this with
    {
        SelectedEntryKey = editor.SelectedKey ?? SelectedEntryKey,
        FirstLine = editor.FirstLine,
        ActiveLine = editor.ActiveLine,
        ActiveColumn = editor.ActiveColumn,
        CodeQuery = editor.CodeQuery,
        GoToText = editor.GoToText,
        HitsOpen = editor.HitsOpen,
        CompareOpen = editor.CompareOpen
    };
}
