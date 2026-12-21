using System.Globalization;
using CircuitWeave.Studio.Integration;

namespace CircuitWeave.Studio.UIv2.Rtl;

/// <summary>
/// Pure index into the already admitted, strict-UTF8-decoded RTL preview.
/// This NEVER opens a path or asserts that the preview is a complete RTL file.
/// Source byte integrity was checked by StudioWorkspaceLoader; no proof is inferred.
/// </summary>
public sealed record RtlIndexedTextPage(
    IReadOnlyList<RtlDisplayLine> Lines, string VisibleText,
    int? SelectedWindowStartColumn);

public sealed record RtlIndexedSearchResult(
    IReadOnlyList<RtlTextHit> Hits, bool HitLimitReached, bool CoveragePartial);

public sealed class RtlIndexedTextProjection
{
    public const int MaxCapturedCharacters = 1_000_000;
    public const int MaxIndexedLines = 100_000;
    public const int MaxDisplayLineCharacters = 512;
    public const int LinesPerPage = RtlTextProjection.LinesPerPage;
    public const int MaxSearchHits = 80;
    public const int MaxTextMarkers = 64;

    private readonly record struct LineSpan(int Start, int Length, RtlLexicalContext LexicalContext);
    private readonly string _text;
    private readonly LineSpan[] _lines;
    private readonly RtlTextMarker[] _markers;

    private RtlIndexedTextProjection(
        RtlDocumentIdentity identity, string text, LineSpan[] lines,
        RtlTextMarker[] markers, int capturedCharacters, bool partial)
    {
        Identity = identity;
        _text = text;
        _lines = lines;
        _markers = markers;
        CapturedCharacters = capturedCharacters;
        Partial = partial;
    }

    public RtlDocumentIdentity Identity { get; }
    public int CapturedCharacters { get; }
    public bool Partial { get; }
    public int LineCount => _lines.Length;
    public int Pages => Math.Max(1, (LineCount + LinesPerPage - 1) / LinesPerPage);
    public IReadOnlyList<RtlTextMarker> Markers => Array.AsReadOnly(_markers);

    /// <summary>Whether the next page is available in the displayed capture.</summary>
    public static bool CanAdvance(int currentPage, RtlTextProjection? prefix,
        RtlIndexedTextProjection? indexed)
    {
        if (prefix is null || currentPage < 0) return false;
        int pages = indexed?.Pages ?? prefix.Pages;
        return currentPage < pages - 1;
    }

    public static RtlIndexedTextProjection Build(RtlArtifactDocument artifact,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(artifact);
        if (!artifact.CanDisplay || artifact.Text is null ||
            !artifact.Identity.ReadOnly || artifact.Identity.ViewKind != "Code" ||
            artifact.Identity.Revision < 1 || artifact.Size <= 0 ||
            string.IsNullOrWhiteSpace(artifact.Identity.ProjectId) ||
            string.IsNullOrWhiteSpace(artifact.Identity.ArtifactId) ||
            artifact.Identity.Sha256 is not { Length: 64 } ||
            !artifact.Identity.Sha256.All(c =>
                c is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F') ||
            artifact.Text.Contains('\uFFFD') || artifact.Text.Contains('\0'))
            throw new InvalidDataException("Indexed RTL capture requires exact admitted read-only UTF-8 text.");

        cancellationToken.ThrowIfCancellationRequested();
        string text = artifact.Text; // never recopy or re-read original file
        int cap = Math.Min(text.Length, MaxCapturedCharacters);
        if (cap < text.Length && cap > 0 &&
            char.IsHighSurrogate(text[cap - 1]) && char.IsLowSurrogate(text[cap]))
            cap--;
        if (cap < text.Length && cap > 0 && text[cap - 1] == '\r' && text[cap] == '\n')
            cap--;

        List<LineSpan> lines = new();
        List<RtlTextMarker> markers = new();
        int cursor = 0;
        bool partial = cap < text.Length;
        RtlLexicalContext context = RtlLexicalContext.Code;
        while (cursor < cap && lines.Count < MaxIndexedLines)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int start = cursor;
            while (cursor < cap && text[cursor] is not ('\r' or '\n'))
            {
                // Cancellation must work even on an enormous single line.
                if ((cursor & 0x1FFF) == 0) cancellationToken.ThrowIfCancellationRequested();
                cursor++;
            }
            int lineLength = cursor - start;
            lines.Add(new(start, lineLength, context));
            context = RtlSyntaxColoring.Advance(text.AsSpan(start, lineLength), context);
            if (lines[^1].LexicalContext == RtlLexicalContext.Code &&
                markers.Count < MaxTextMarkers)
            {
                int prefixLength = Math.Min(128, lineLength);
                string prefix = text.Substring(start, prefixLength).TrimStart();
                if (prefix.StartsWith("module ", StringComparison.Ordinal) ||
                    prefix.StartsWith("interface ", StringComparison.Ordinal) ||
                    prefix.StartsWith("package ", StringComparison.Ordinal))
                    markers.Add(new(lines.Count,
                        prefix.Length <= 96 ? prefix : prefix[..96]));
            }
            if (cursor < cap && text[cursor] == '\r') cursor++;
            if (cursor < cap && text[cursor] == '\n') cursor++;
        }

        // A trailing line break always denotes one more (possibly empty) line.
        // If the line-index budget is exhausted this terminal line is hidden,
        // which MUST make the capture partial instead of silently complete.
        if (cursor == cap && cap > 0 && text[cap - 1] is ('\r' or '\n'))
        {
            if (lines.Count < MaxIndexedLines) lines.Add(new(cap, 0, context));
            else partial = true;
        }
        partial |= cursor < cap;
        // A line-budget stop can leave characters below the character cap unindexed.
        return new(artifact.Identity, text, lines.ToArray(), markers.ToArray(),
            cursor, partial);
    }

    public bool TryLine(string? input, out int line) =>
        int.TryParse(input, NumberStyles.None, CultureInfo.InvariantCulture, out line) &&
        line >= 1 && line <= LineCount;

    /// <summary>
    /// Only materializes 36 lines of 512 UTF-16 units each. A long selected
    /// line is shown in a context window around the exact search column,
    /// with explicit horizontal clipping and no false complete-text claim.
    /// </summary>
    public RtlIndexedTextPage Page(int page, int selectedLine = 0, int selectedColumn = 1)
    {
        int first = Math.Clamp(page, 0, Pages - 1) * LinesPerPage;
        List<RtlDisplayLine> display = new(Math.Min(LinesPerPage, LineCount - first));
        int? selectedColumnStart = null;
        for (int i = first; i < Math.Min(first + LinesPerPage, LineCount); i++)
        {
            LineSpan span = _lines[i];
            bool focused = i + 1 == selectedLine;
            int offset = focused
                ? Math.Max(0, Math.Min(Math.Max(0, span.Length - 1),
                    selectedColumn > 1 ? selectedColumn - 1 : 0) - 96)
                : 0;
            // Never start inside a UTF-16 surrogate pair.
            if (offset > 0 && offset < span.Length &&
                char.IsLowSurrogate(_text[span.Start + offset]) &&
                char.IsHighSurrogate(_text[span.Start + offset - 1])) offset--;
            int length = Math.Min(MaxDisplayLineCharacters, span.Length - offset);
            if (length > 0 && offset + length < span.Length &&
                char.IsHighSurrogate(_text[span.Start + offset + length - 1]) &&
                char.IsLowSurrogate(_text[span.Start + offset + length])) length--;
            string visible = _text.Substring(span.Start + offset, length);
            bool clipped = offset != 0 || offset + length < span.Length ||
                (i == LineCount - 1 && Partial);
            display.Add(new(i + 1, visible, clipped) { LexicalContext = span.LexicalContext });
            if (focused) selectedColumnStart = offset + 1;
        }
        return new(display.AsReadOnly(),
            string.Join("\n", display.Select(x => x.Text)), selectedColumnStart);
    }

    /// <summary>
    /// Full admitted-preview search. Call on a worker, never from Render.
    /// A hit is scoped to exact decoded line/column; no symbol inference.
    /// </summary>
    public RtlIndexedSearchResult Search(string? query,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrEmpty(query) || query.Length > 128 ||
            query.Contains('\n') || query.Contains('\r') || query.Contains('\0'))
            return new([], false, Partial);
        List<RtlTextHit> hits = new(MaxSearchHits);
        foreach ((LineSpan span, int i) in _lines.Select((line, index) => (line, index)))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (span.Length < query.Length) continue;
            int offset = 0;
            while (offset <= span.Length - query.Length)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int found = _text.IndexOf(query, span.Start + offset,
                    span.Length - offset, StringComparison.OrdinalIgnoreCase);
                if (found < 0) break;
                int column = found - span.Start + 1;
                string snippet = _text.Substring(found, Math.Min(96, span.Length - (found - span.Start)));
                hits.Add(new(i + 1, column, snippet));
                if (hits.Count == MaxSearchHits)
                    return new(hits.AsReadOnly(), true, Partial);
                offset = found - span.Start + Math.Max(1, query.Length);
            }
        }
        return new(hits.AsReadOnly(), false, Partial);
    }
}

/// <summary>
/// Immutable index lifetime is tied to the accepted session reference, revision
/// AND exact RTL artifact ID/digest/view kind. Not an evidence authority.
/// </summary>
public sealed record RtlIndexedTextCapture(
    StudioWorkspaceSession Session, long Revision, RtlDocumentIdentity Identity,
    RtlIndexedTextProjection Index)
{
    public bool IsCurrent(StudioWorkspaceSession? session, long revision,
        RtlDocumentIdentity? selectedIdentity, bool stale) =>
        !stale && ReferenceEquals(Session, session) && Revision == revision &&
        Identity == selectedIdentity && Index.Identity == Identity;
}
