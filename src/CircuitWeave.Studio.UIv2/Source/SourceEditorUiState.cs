using CircuitWeave.Studio.Integration;

namespace CircuitWeave.Studio.UIv2.Source;

/// <summary>
/// Pure, UI-only state for one accepted C# workspace revision. The stage TabView
/// currently destroys inactive pages; hoisting this small record preserves a user's
/// source query, exact member selection, scroll anchor and compare mode across tabs.
/// This is NEVER a trust/acceptance identity or a filesystem reference.
/// </summary>
public sealed record SourceEditorUiState(
    string? ProjectId, long Revision,
    string? SelectedKey = null,
    string SymbolQuery = "",
    IReadOnlySet<string>? Collapsed = null,
    string CodeQuery = "",
    string GoToText = "",
    int FirstLine = 1,
    int ActiveLine = 1,
    int ActiveColumn = 0,
    double FontSize = 13,
    bool GroupFiles = false,
    bool BlockingOnly = false,
    bool CompareOpen = false,
    bool HitsOpen = false,
    bool OutlineVisible = true,
    bool FactsVisible = false,
    string Notice = "",
    IReadOnlyList<SourceOpenDocument>? OpenDocuments = null,
    string? ActiveDocumentKey = null)
{
    // UI-only preferred width; the rendered width is bounded by the current viewport.
    public double OutlineWidthDip { get; init; } = SourceWorkspaceLayoutProjection.DefaultOutlineWidthDip;

    // In-memory navigation hints, scoped to this accepted revision, never trust identities.
    public IReadOnlyList<string> RecentDocumentKeys { get; init; } = [];
    public IReadOnlyList<SourceOpenDocument> ClosedDocuments { get; init; } = [];

    private static IReadOnlyList<string> TouchRecent(IReadOnlyList<string> recent, string key) =>
        new[] { key }.Concat(recent.Where(x => x != key))
            .Take(SourceOpenDocument.MaximumOpenDocuments).ToArray();

    // Operator-selected paths are UI hints scoped to this accepted revision.
    public IReadOnlyList<string> LocalCSharpInputs { get; init; } = [];

    public static SourceEditorUiState Initial(string? projectId, long revision) =>
        new(projectId, revision, Collapsed: new HashSet<string>(StringComparer.Ordinal));

    public bool IsCurrent(string? projectId, long revision) =>
        Revision == revision &&
        string.Equals(ProjectId, projectId, StringComparison.Ordinal);

    public SourceEditorUiState Select(SourceOutlineEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return RememberActiveDocument() with
        {
            SelectedKey = entry.Key, FirstLine = Math.Max(1, entry.Line ?? 1),
            ActiveLine = Math.Max(1, entry.Line ?? 1),
            ActiveColumn = Math.Max(0, entry.Column ?? 0), GoToText = "",
            HitsOpen = false, ActiveDocumentKey = null
        };
    }

    public SourceEditorUiState GoTo(int line, int column) => this with
    {
        FirstLine = Math.Max(1, line - 3),
        ActiveLine = Math.Max(1, line),
        ActiveColumn = Math.Max(0, column)
    };

    public SourceEditorUiState ForQuery(string text) => this with
    {
        CodeQuery = text.Length > 128 ? text[..128] : text,
        ActiveColumn = 0,
        HitsOpen = false
    };

    public IReadOnlyList<SourceOpenDocument> Documents => OpenDocuments ?? [];

    /// <summary>Remember independent search/line context of the active published file.</summary>
    public SourceEditorUiState RememberActiveDocument()
    {
        if (ActiveDocumentKey is null) return this;
        SourceOpenDocument[] updated = Documents.Select(d =>
            d.Key == ActiveDocumentKey ? d.Remember(this) : d).ToArray();
        return this with { OpenDocuments = updated };
    }

    /// <summary>
    /// Open the exact captured file in a local stage tab, or navigate to another
    /// published overload in the same file. Refuse overflow instead of silently
    /// evicting a user's document. No title/path-only identity join.
    /// </summary>
    public SourceEditorUiState OpenDocument(SourceDocumentIdentity identity,
        SourceOutlineEntry entry)
    {
        ArgumentNullException.ThrowIfNull(identity);
        ArgumentNullException.ThrowIfNull(entry);
        if (!IsCurrent(identity.ProjectId, identity.Revision) ||
            identity.Schema != SourceDocumentIdentity.CurrentSchema ||
            identity.EntryKey != entry.Key || entry.TextState != SourceTextState.Available ||
            identity.Assembly != entry.Assembly || identity.TypeSymbol != entry.TypeSymbol ||
            identity.MemberId != entry.MemberId || identity.FilePath != entry.File ||
            !string.Equals(identity.RawCapturedFileSha256, entry.FileSha256,
                StringComparison.OrdinalIgnoreCase))
            return this with { Notice = "Source tab refused: stale or non-matching accepted identity." };

        SourceEditorUiState saved = RememberActiveDocument();
        string key = SourceOpenDocument.KeyFor(identity);
        List<SourceOpenDocument> list = saved.Documents.ToList();
        int position = list.FindIndex(d => d.Key == key);
        if (position < 0 && list.Count >= SourceOpenDocument.MaximumOpenDocuments)
            return this with { Notice = "Four source files are open. Close a file tab before opening another." };

        SourceOpenDocument next = SourceOpenDocument.Create(identity, entry);
        if (position >= 0)
        {
            SourceOpenDocument old = list[position];
            next = next with
            {
                CodeQuery = old.CodeQuery, CompareOpen = old.CompareOpen
            };
            list[position] = next;
        }
        else list.Add(next);

        return saved with
        {
            OpenDocuments = list.ToArray(),
            RecentDocumentKeys = TouchRecent(saved.RecentDocumentKeys, key),
            ClosedDocuments = saved.ClosedDocuments.Where(d => d.Key != key).ToArray(),
            ActiveDocumentKey = key, SelectedKey = entry.Key,
            FirstLine = next.FirstLine, ActiveLine = next.ActiveLine,
            ActiveColumn = next.ActiveColumn, CodeQuery = next.CodeQuery,
            GoToText = next.GoToText, HitsOpen = false,
            CompareOpen = next.CompareOpen,
            Notice = "Opened exact captured source file · read-only / accepted snapshot."
        };
    }

    /// <summary>Switch to the saved independent position of an already-open exact file.</summary>
    public SourceEditorUiState ActivateDocument(string key)
    {
        if (string.IsNullOrEmpty(key)) return this;
        SourceEditorUiState saved = RememberActiveDocument();
        SourceOpenDocument? next = saved.Documents.FirstOrDefault(d => d.Key == key);
        if (next is null || !IsCurrent(next.Identity.ProjectId, next.Identity.Revision))
            return this with { Notice = "Source tab unavailable for this accepted revision." };
        return saved with
        {
            RecentDocumentKeys = TouchRecent(saved.RecentDocumentKeys, next.Key),
            ActiveDocumentKey = next.Key, SelectedKey = next.SelectedEntryKey,
            FirstLine = next.FirstLine, ActiveLine = next.ActiveLine,
            ActiveColumn = next.ActiveColumn, CodeQuery = next.CodeQuery,
            GoToText = next.GoToText, HitsOpen = next.HitsOpen,
            CompareOpen = next.CompareOpen,
            Notice = "Restored exact captured source file and local cursor."
        };
    }

    public SourceEditorUiState CycleDocument(bool backwards)
    {
        if (Documents.Count < 2) return this;
        int index = -1;
        for (int i = 0; i < Documents.Count; i++)
            if (Documents[i].Key == ActiveDocumentKey) { index = i; break; }
        int next = (index + (backwards ? Documents.Count - 1 : 1)) % Documents.Count;
        return ActivateDocument(Documents[next].Key);
    }

    public SourceEditorUiState CloseDocument(string key)
    {
        SourceEditorUiState saved = RememberActiveDocument();
        SourceOpenDocument? closed = saved.Documents.FirstOrDefault(d => d.Key == key);
        if (closed is null) return this;
        SourceOpenDocument[] remaining = saved.Documents.Where(d => d.Key != key).ToArray();
        saved = saved with
        {
            RecentDocumentKeys = saved.RecentDocumentKeys.Where(k => k != key).ToArray(),
            ClosedDocuments = new[] { closed }.Concat(saved.ClosedDocuments.Where(d => d.Key != key))
                .Take(SourceOpenDocument.MaximumOpenDocuments).ToArray()
        };
        if (key != ActiveDocumentKey)
            return saved with { OpenDocuments = remaining, Notice = "Closed inactive source file tab." };
        if (remaining.Length == 0)
            return saved with
            {
                OpenDocuments = remaining, ActiveDocumentKey = null,
                SelectedKey = null, CodeQuery = "", GoToText = "",
                FirstLine = 1, ActiveLine = 1, ActiveColumn = 0,
                CompareOpen = false, HitsOpen = false,
                Notice = "All source file tabs closed · source inventory preview only."
            };
        return (saved with { OpenDocuments = remaining, ActiveDocumentKey = null })
            .ActivateDocument(saved.RecentDocumentKeys.FirstOrDefault(k => remaining.Any(d => d.Key == k))
                ?? remaining[^1].Key);
    }

    /// <summary>Switch to the last active open document. Use repeated gestures to toggle.</summary>
    public SourceEditorUiState ActivateMostRecentDocument()
    {
        string? key = RecentDocumentKeys.FirstOrDefault(k => k != ActiveDocumentKey &&
            Documents.Any(d => d.Key == k));
        return key is null ? this : ActivateDocument(key);
    }

    /// <summary>
    /// Reopen the most recently closed document only after validating its complete
    /// accepted identity against the current session and index. No filesystem IO.
    /// </summary>
    public SourceEditorUiState ReopenClosedDocument(StudioWorkspaceSession? session,
        long revision, SourceWorkspaceIndex index)
    {
        ArgumentNullException.ThrowIfNull(index);
        if (Documents.Count >= SourceOpenDocument.MaximumOpenDocuments)
            return this with { Notice = "Four source files are open. Close a file tab before reopening another." };
        SourceOpenDocument? candidate = ClosedDocuments.FirstOrDefault();
        if (candidate is null) return this;
        if (!IsCurrent(session?.Project.ProjectId, revision) || !candidate.IsCurrent(session, revision, index))
            return this with
            {
                ClosedDocuments = ClosedDocuments.Skip(1).ToArray(),
                Notice = "Closed source tab is stale or unavailable for this accepted revision."
            };
        SourceEditorUiState saved = RememberActiveDocument();
        if (saved.Documents.Any(d => d.Key == candidate.Key))
            return (saved with { ClosedDocuments = saved.ClosedDocuments.Skip(1).ToArray() })
                .ActivateDocument(candidate.Key);
        return (saved with
        {
            OpenDocuments = saved.Documents.Append(candidate).ToArray(),
            ClosedDocuments = saved.ClosedDocuments.Skip(1).ToArray()
        }).ActivateDocument(candidate.Key);
    }

    /// <summary>Do not carry text cursor/selection from one accepted revision to another.</summary>
    public SourceEditorUiState NewAcceptedRevision(string projectId, long revision) =>
        Initial(projectId, revision);
}

