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
    string Notice = "")
{
    public static SourceEditorUiState Initial(string? projectId, long revision) =>
        new(projectId, revision, Collapsed: new HashSet<string>(StringComparer.Ordinal));

    public bool IsCurrent(string? projectId, long revision) =>
        Revision == revision &&
        string.Equals(ProjectId, projectId, StringComparison.Ordinal);

    public SourceEditorUiState Select(SourceOutlineEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return this with
        {
            SelectedKey = entry.Key, FirstLine = Math.Max(1, entry.Line ?? 1),
            ActiveLine = Math.Max(1, entry.Line ?? 1),
            ActiveColumn = Math.Max(0, entry.Column ?? 0), GoToText = "",
            HitsOpen = false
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

    /// <summary>Do not carry text cursor/selection from one accepted revision to another.</summary>
    public SourceEditorUiState NewAcceptedRevision(string projectId, long revision) =>
        Initial(projectId, revision);
}
