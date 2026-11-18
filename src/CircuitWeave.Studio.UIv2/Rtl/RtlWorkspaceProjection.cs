using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Safety;
using System.Globalization;

namespace CircuitWeave.Studio.UIv2.Rtl;

/// <summary>
/// UI-only projection of decoded bytes already accepted by StudioWorkspaceLoader.
/// Never reopens a path, trusts an RTL name, or upgrades candidate evidence.
/// </summary>
public sealed record RtlArtifactDocument(
    RtlDocumentIdentity Identity, long Size, string? Text, string? UnavailableReason)
{
    public bool CanDisplay => Text is not null && UnavailableReason is null;
}

public static class RtlWorkspaceProjection
{
    public const int MaxDocuments = 64;

    public static IReadOnlyList<RtlArtifactDocument> From(
        StudioWorkspaceSession? session, long acceptedRevision)
    {
        if (session is null || acceptedRevision < 1) return [];
        StudioArtifactInspection[] inspected = session.Artifacts
            .Where(x => x.Artifact.Kind == StudioArtifactKind.SystemVerilog)
            .Take(MaxDocuments + 1).ToArray();
        if (inspected.Length > MaxDocuments)
            return []; // Do not choose an arbitrary prefix when the inventory is over budget.

        List<RtlArtifactDocument> result = new List<RtlArtifactDocument>(inspected.Length);
        foreach (StudioArtifactInspection? item in inspected)
        {
            string id = item.Artifact.Id;
            string digest = item.ActualSha256 ?? "";
            RtlDocumentIdentity identity = new RtlDocumentIdentity(
                session.Project.ProjectId, acceptedRevision, id, digest);

            string? failure = null;
            if (inspected.Count(x => string.Equals(x.Artifact.Id, id, StringComparison.Ordinal)) != 1)
                failure = "Ambiguous artifact ID in accepted inspection.";
            else if (session.Project.Artifacts.Count(a => a == item.Artifact) != 1)
                failure = "Inspected artifact is not uniquely declared by this project manifest.";
            else if (!IsSha256(digest) || !item.HasDeclaredDigest ||
                     !string.Equals(item.Artifact.Sha256, digest, StringComparison.OrdinalIgnoreCase))
                failure = "Missing or mismatched declared SHA-256.";
            else if (item.ActualSize <= 0 || item.Artifact.ByteLength != item.ActualSize)
                failure = "Empty, missing, or mismatched declared artifact size.";

            StudioRtlPreview[] previews = session.RtlPreviews?
                .Where(x => string.Equals(x.ArtifactId, id, StringComparison.Ordinal))
                .Take(2).ToArray() ?? [];
            if (failure is null && previews.Length != 1)
                failure = previews.Length == 0 ? "No decoded RTL preview admitted." :
                    "Ambiguous decoded RTL previews.";
            StudioRtlPreview? preview = previews.Length == 1 ? previews[0] : null;
            if (failure is null && preview is not null &&
                (!preview.HasDeclaredDigest ||
                 !string.Equals(preview.Sha256, digest, StringComparison.OrdinalIgnoreCase) ||
                 preview.Size != item.ActualSize ||
                 !string.Equals(preview.AbsolutePath, item.AbsolutePath,
                     OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase :
                         StringComparison.Ordinal)))
                failure = "RTL preview does not match the inspected artifact identity.";
            if (failure is null && preview is not null)
                failure = preview.UnavailableReason ??
                    (string.IsNullOrEmpty(preview.Text) ? "Empty decoded RTL preview." :
                     preview.Text.Contains('\uFFFD') || preview.Text.Contains('\0')
                         ? "Invalid or binary decoded RTL preview." : null);

            result.Add(new(identity, item.ActualSize,
                failure is null ? preview?.Text : null, failure));
        }
        return result;
    }

    private static bool IsSha256(string? value) =>
        value is { Length: 64 } &&
        value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f' or
            >= 'A' and <= 'F');
}

/// <summary>Bounded line-level display, not an HDL parser or original-byte exporter.</summary>
public sealed record RtlDisplayLine(int Number, string Text, bool Partial)
{
    internal RtlLexicalContext LexicalContext { get; init; }
}

internal enum RtlLexicalContext { Code, BlockComment, DirectiveContinuation, StringContinuation }
internal enum RtlSyntaxKind { Plain, Keyword, Number, String, Comment, Directive }

internal sealed record RtlSyntaxRun(string Text, RtlSyntaxKind Kind);

// Native display coloring only. The admitted decoded text and its coordinates stay unchanged.
internal static class RtlSyntaxColoring
{
    private static readonly HashSet<string> Keywords = new(StringComparer.Ordinal)
    {
        "module", "macromodule", "endmodule", "input", "output", "inout",
        "wire", "logic", "reg", "bit", "integer", "signed", "unsigned",
        "parameter", "localparam", "assign", "always", "always_ff", "always_comb",
        "always_latch", "initial", "final", "begin", "end", "if", "else",
        "case", "casex", "casez", "endcase", "default", "for", "foreach", "while",
        "generate", "endgenerate", "genvar", "posedge", "negedge", "typedef",
        "struct", "enum", "function", "endfunction", "task", "endtask", "automatic",
        "static", "interface", "endinterface", "package", "endpackage", "class",
        "endclass", "import", "export", "bind"
    };

    internal static RtlLexicalContext Advance(ReadOnlySpan<char> line, RtlLexicalContext context) =>
        Scan(line, context, null);

    internal static IReadOnlyList<RtlSyntaxRun> Runs(RtlDisplayLine line)
    {
        if (line.Partial || line.Text.Length is 0 or > RtlTextProjection.MaxLineCharacters)
            return [new(line.Text, RtlSyntaxKind.Plain)];
        List<RtlSyntaxRun> runs = [];
        Scan(line.Text.AsSpan(), line.LexicalContext, runs);
        return runs.Count <= 64 ? runs : [new(line.Text, RtlSyntaxKind.Plain)];
    }

    private static RtlLexicalContext Scan(ReadOnlySpan<char> line, RtlLexicalContext context,
        List<RtlSyntaxRun>? runs)
    {
        if (context == RtlLexicalContext.DirectiveContinuation)
        {
            runs?.Add(new(line.ToString(), RtlSyntaxKind.Directive));
            return DirectiveEnd(line);
        }

        int cursor = 0;
        int plainStart = 0;
        while (cursor < line.Length)
        {
            int start = cursor;
            RtlSyntaxKind kind = RtlSyntaxKind.Plain;
            char current = line[cursor];
            if (context == RtlLexicalContext.BlockComment ||
                (context == RtlLexicalContext.Code && current == '/' &&
                 cursor + 1 < line.Length && line[cursor + 1] == '*'))
            {
                int content = context == RtlLexicalContext.BlockComment ? cursor : cursor + 2;
                int close = line[content..].IndexOf("*/".AsSpan(), StringComparison.Ordinal);
                context = close < 0 ? RtlLexicalContext.BlockComment : RtlLexicalContext.Code;
                cursor = close < 0 ? line.Length : content + close + 2;
                kind = RtlSyntaxKind.Comment;
            }
            else if (context == RtlLexicalContext.Code && current == '/' &&
                     cursor + 1 < line.Length && line[cursor + 1] == '/')
            {
                cursor = line.Length;
                kind = RtlSyntaxKind.Comment;
            }
            else if (context == RtlLexicalContext.Code && current == '`')
            {
                cursor = line.Length;
                context = DirectiveEnd(line);
                kind = RtlSyntaxKind.Directive;
            }
            else if (context == RtlLexicalContext.StringContinuation || current == '"')
            {
                if (context != RtlLexicalContext.StringContinuation) cursor++;
                context = RtlLexicalContext.Code;
                while (cursor < line.Length)
                {
                    char next = line[cursor++];
                    if (next == '"') break;
                    if (next != '\\') continue;
                    if (cursor < line.Length) cursor++;
                    else context = RtlLexicalContext.StringContinuation;
                }
                kind = RtlSyntaxKind.String;
            }
            else if (current == '\\')
            {
                // Escaped identifiers end at whitespace. Their content is opaque.
                while (++cursor < line.Length && !char.IsWhiteSpace(line[cursor])) { }
            }
            else if (char.IsAsciiDigit(current) ||
                     (current == '\'' && cursor + 1 < line.Length &&
                      "01xXzZsSbBoOdDhH".Contains(line[cursor + 1])))
            {
                while (++cursor < line.Length &&
                    (char.IsAsciiLetterOrDigit(line[cursor]) || line[cursor] is '_' or '\'' or '?')) { }
                kind = RtlSyntaxKind.Number;
            }
            else if (char.IsAsciiLetter(current) || current is '_' or '
public sealed record RtlTextHit(int Line, int Column, string Text);
public sealed record RtlTextMarker(int Line, string Preview);


public sealed class RtlTextProjection
{
    public const int MaxCharacters = 65_536;
    public const int MaxLines = 4_096;
    public const int MaxLineCharacters = 512;
    public const int LinesPerPage = 36;
    public const int MaxSearchHits = 80;
    private readonly RtlDisplayLine[] _lines;
    private RtlTextProjection(RtlDisplayLine[] lines, bool partial, int length)
    {
        _lines = lines;
        Partial = partial;
        CapturedLength = length;
    }

    public IReadOnlyList<RtlDisplayLine> Lines => _lines;
    public int CapturedLength { get; }
    public bool Partial { get; }
    public int Pages => Math.Max(1, (_lines.Length + LinesPerPage - 1) / LinesPerPage);

    public static RtlTextProjection Create(string? text)
    {
        if (string.IsNullOrEmpty(text)) return new([], false, 0);
        int cap = Math.Min(text.Length, MaxCharacters);
        if (cap < text.Length && cap > 0 && char.IsHighSurrogate(text[cap - 1]) &&
            char.IsLowSurrogate(text[cap])) cap--;
        if (cap < text.Length && cap > 0 && text[cap - 1] == '\r' && text[cap] == '\n') cap--;

        List<RtlDisplayLine> lines = new List<RtlDisplayLine>();
        int cursor = 0;
        bool partial = cap < text.Length;
        RtlLexicalContext context = RtlLexicalContext.Code;
        while (cursor < cap && lines.Count < MaxLines)
        {
            int start = cursor;
            while (cursor < cap && text[cursor] is not ('\r' or '\n')) cursor++;
            int length = cursor - start;
            int displayLength = Math.Min(length, MaxLineCharacters);
            if (displayLength > 0 && displayLength < length &&
                char.IsHighSurrogate(text[start + displayLength - 1]) &&
                char.IsLowSurrogate(text[start + displayLength])) displayLength--;
            bool shortened = length != displayLength || cursor == cap && cap < text.Length;
            lines.Add(new(lines.Count + 1, text.Substring(start, displayLength), shortened)
                { LexicalContext = context });
            context = RtlSyntaxColoring.Advance(text.AsSpan(start, length), context);
            partial |= shortened;
            if (cursor < cap && text[cursor] == '\r') cursor++;
            if (cursor < cap && text[cursor] == '\n') cursor++;
        }
        if (cursor >= cap && cap > 0 && text[cap - 1] is '\r' or '\n' &&
            lines.Count < MaxLines)
            lines.Add(new(lines.Count + 1, "", false));
        partial |= cursor < cap;
        return new(lines.ToArray(), partial, cap);
    }

    public IReadOnlyList<RtlDisplayLine> Page(int index) =>
        _lines.Skip(Math.Clamp(index, 0, Pages - 1) * LinesPerPage)
            .Take(LinesPerPage).ToArray();

    public bool TryLine(string? input, out int line) =>
        int.TryParse(input, NumberStyles.None, CultureInfo.InvariantCulture, out line) &&
        line >= 1 && line <= _lines.Length;

    public IReadOnlyList<RtlTextHit> Search(string? query)
    {
        if (string.IsNullOrEmpty(query) || query.Length > 128 ||
            query.Contains('\n') || query.Contains('\r')) return [];
        List<RtlTextHit> results = new List<RtlTextHit>();
        foreach (RtlDisplayLine line in _lines)
        {
            int offset = 0;
            while (offset < line.Text.Length)
            {
                int found = line.Text.IndexOf(query, offset, StringComparison.OrdinalIgnoreCase);
                if (found < 0) break;
                results.Add(new(line.Number, found + 1, line.Text));
                if (results.Count == MaxSearchHits) return results;
                offset = found + Math.Max(1, query.Length);
            }
        }
        return results;
    }

    /// <summary>
    /// An intentionally naive TEXT marker list, not an SV declaration model.
    /// It cannot authorize symbols, HDL instances, Go to Definition, or HWIR links.
    /// </summary>
    public IReadOnlyList<RtlTextMarker> TextMarkers()
    {
        List<RtlTextMarker> marks = new List<RtlTextMarker>(64);
        foreach (RtlDisplayLine line in _lines)
        {
            string t = line.Text.TrimStart();
            if (t.StartsWith("module ", StringComparison.Ordinal) ||
                t.StartsWith("interface ", StringComparison.Ordinal) ||
                t.StartsWith("package ", StringComparison.Ordinal))
            {
                marks.Add(new(line.Number, t.Length <= 96 ? t : t[..96]));
                if (marks.Count == 64) break;
            }
        }
        return marks;
    }

    public string CopyDisplayedPage(int page) =>
        string.Join("\n", Page(page).Select(x => x.Text));
}

public sealed record RtlProblemRow(int Index, string Message);

public sealed record RtlProblemsPage(IReadOnlyList<RtlProblemRow> Rows,
    int Index, int PageCount, int Matches, bool Truncated);

/// <summary>Searches only displayed previews of accepted project-level diagnostic messages.</summary>
public static class RtlProblems
{
    public const int MaxQueryLength = 128;
    public const int MaxMessages = 4096;
    public const int PageSize = 10;
    private const int MaxPreviewInput = 512;

    public static RtlProblemsPage Query(StudioWorkspaceSession? session, bool stale,
        string search, int page)
    {
        if (session is null || stale || search.Length > MaxQueryLength)
            return new([], 0, 0, 0, false);

        int count = Math.Min(session.Diagnostics.Count, MaxMessages);
        var matches = new List<RtlProblemRow>();
        for (int i = 0; i < count; i++)
        {
            string? message = session.Diagnostics[i];
            if (message is { Length: > MaxPreviewInput })
                message = message[..MaxPreviewInput] + "…";
            string preview = UiSafetyPolicy.Preview(message, 280);
            if (preview.Contains(search, StringComparison.OrdinalIgnoreCase))
                matches.Add(new(i, preview));
        }

        int pageCount = (matches.Count + PageSize - 1) / PageSize;
        int current = Math.Clamp(page, 0, Math.Max(0, pageCount - 1));
        return new(matches.Skip(current * PageSize).Take(PageSize).ToArray(),
            current, pageCount, matches.Count, session.Diagnostics.Count > count);
    }
}
)
            {
                while (++cursor < line.Length &&
                    (char.IsAsciiLetterOrDigit(line[cursor]) || line[cursor] is '_' or '
public sealed record RtlTextHit(int Line, int Column, string Text);
public sealed record RtlTextMarker(int Line, string Preview);


public sealed class RtlTextProjection
{
    public const int MaxCharacters = 65_536;
    public const int MaxLines = 4_096;
    public const int MaxLineCharacters = 512;
    public const int LinesPerPage = 36;
    public const int MaxSearchHits = 80;
    private readonly RtlDisplayLine[] _lines;
    private RtlTextProjection(RtlDisplayLine[] lines, bool partial, int length)
    {
        _lines = lines;
        Partial = partial;
        CapturedLength = length;
    }

    public IReadOnlyList<RtlDisplayLine> Lines => _lines;
    public int CapturedLength { get; }
    public bool Partial { get; }
    public int Pages => Math.Max(1, (_lines.Length + LinesPerPage - 1) / LinesPerPage);

    public static RtlTextProjection Create(string? text)
    {
        if (string.IsNullOrEmpty(text)) return new([], false, 0);
        int cap = Math.Min(text.Length, MaxCharacters);
        if (cap < text.Length && cap > 0 && char.IsHighSurrogate(text[cap - 1]) &&
            char.IsLowSurrogate(text[cap])) cap--;
        if (cap < text.Length && cap > 0 && text[cap - 1] == '\r' && text[cap] == '\n') cap--;

        List<RtlDisplayLine> lines = new List<RtlDisplayLine>();
        int cursor = 0;
        bool partial = cap < text.Length;
        while (cursor < cap && lines.Count < MaxLines)
        {
            int start = cursor;
            while (cursor < cap && text[cursor] is not ('\r' or '\n')) cursor++;
            int length = cursor - start;
            int displayLength = Math.Min(length, MaxLineCharacters);
            if (displayLength > 0 && displayLength < length &&
                char.IsHighSurrogate(text[start + displayLength - 1]) &&
                char.IsLowSurrogate(text[start + displayLength])) displayLength--;
            bool shortened = length != displayLength || cursor == cap && cap < text.Length;
            lines.Add(new(lines.Count + 1, text.Substring(start, displayLength), shortened));
            partial |= shortened;
            if (cursor < cap && text[cursor] == '\r') cursor++;
            if (cursor < cap && text[cursor] == '\n') cursor++;
        }
        if (cursor >= cap && cap > 0 && text[cap - 1] is '\r' or '\n' &&
            lines.Count < MaxLines)
            lines.Add(new(lines.Count + 1, "", false));
        partial |= cursor < cap;
        return new(lines.ToArray(), partial, cap);
    }

    public IReadOnlyList<RtlDisplayLine> Page(int index) =>
        _lines.Skip(Math.Clamp(index, 0, Pages - 1) * LinesPerPage)
            .Take(LinesPerPage).ToArray();

    public bool TryLine(string? input, out int line) =>
        int.TryParse(input, NumberStyles.None, CultureInfo.InvariantCulture, out line) &&
        line >= 1 && line <= _lines.Length;

    public IReadOnlyList<RtlTextHit> Search(string? query)
    {
        if (string.IsNullOrEmpty(query) || query.Length > 128 ||
            query.Contains('\n') || query.Contains('\r')) return [];
        List<RtlTextHit> results = new List<RtlTextHit>();
        foreach (RtlDisplayLine line in _lines)
        {
            int offset = 0;
            while (offset < line.Text.Length)
            {
                int found = line.Text.IndexOf(query, offset, StringComparison.OrdinalIgnoreCase);
                if (found < 0) break;
                results.Add(new(line.Number, found + 1, line.Text));
                if (results.Count == MaxSearchHits) return results;
                offset = found + Math.Max(1, query.Length);
            }
        }
        return results;
    }

    /// <summary>
    /// An intentionally naive TEXT marker list, not an SV declaration model.
    /// It cannot authorize symbols, HDL instances, Go to Definition, or HWIR links.
    /// </summary>
    public IReadOnlyList<RtlTextMarker> TextMarkers()
    {
        List<RtlTextMarker> marks = new List<RtlTextMarker>(64);
        foreach (RtlDisplayLine line in _lines)
        {
            string t = line.Text.TrimStart();
            if (t.StartsWith("module ", StringComparison.Ordinal) ||
                t.StartsWith("interface ", StringComparison.Ordinal) ||
                t.StartsWith("package ", StringComparison.Ordinal))
            {
                marks.Add(new(line.Number, t.Length <= 96 ? t : t[..96]));
                if (marks.Count == 64) break;
            }
        }
        return marks;
    }

    public string CopyDisplayedPage(int page) =>
        string.Join("\n", Page(page).Select(x => x.Text));
}

public sealed record RtlProblemRow(int Index, string Message);

public sealed record RtlProblemsPage(IReadOnlyList<RtlProblemRow> Rows,
    int Index, int PageCount, int Matches, bool Truncated);

/// <summary>Searches only displayed previews of accepted project-level diagnostic messages.</summary>
public static class RtlProblems
{
    public const int MaxQueryLength = 128;
    public const int MaxMessages = 4096;
    public const int PageSize = 10;
    private const int MaxPreviewInput = 512;

    public static RtlProblemsPage Query(StudioWorkspaceSession? session, bool stale,
        string search, int page)
    {
        if (session is null || stale || search.Length > MaxQueryLength)
            return new([], 0, 0, 0, false);

        int count = Math.Min(session.Diagnostics.Count, MaxMessages);
        var matches = new List<RtlProblemRow>();
        for (int i = 0; i < count; i++)
        {
            string? message = session.Diagnostics[i];
            if (message is { Length: > MaxPreviewInput })
                message = message[..MaxPreviewInput] + "…";
            string preview = UiSafetyPolicy.Preview(message, 280);
            if (preview.Contains(search, StringComparison.OrdinalIgnoreCase))
                matches.Add(new(i, preview));
        }

        int pageCount = (matches.Count + PageSize - 1) / PageSize;
        int current = Math.Clamp(page, 0, Math.Max(0, pageCount - 1));
        return new(matches.Skip(current * PageSize).Take(PageSize).ToArray(),
            current, pageCount, matches.Count, session.Diagnostics.Count > count);
    }
}
)) { }
                if (runs is not null && Keywords.Contains(line[start..cursor].ToString()))
                    kind = RtlSyntaxKind.Keyword;
            }
            else cursor++;

            if (runs is null || kind == RtlSyntaxKind.Plain) continue;
            if (start > plainStart) runs.Add(new(line[plainStart..start].ToString(), RtlSyntaxKind.Plain));
            runs.Add(new(line[start..cursor].ToString(), kind));
            plainStart = cursor;
        }

        if (runs is not null && plainStart < line.Length)
            runs.Add(new(line[plainStart..].ToString(), RtlSyntaxKind.Plain));
        return context;
    }

    private static RtlLexicalContext DirectiveEnd(ReadOnlySpan<char> line) =>
        line.TrimEnd().EndsWith("\\".AsSpan(), StringComparison.Ordinal)
            ? RtlLexicalContext.DirectiveContinuation : RtlLexicalContext.Code;
}
public sealed record RtlTextHit(int Line, int Column, string Text);
public sealed record RtlTextMarker(int Line, string Preview);


public sealed class RtlTextProjection
{
    public const int MaxCharacters = 65_536;
    public const int MaxLines = 4_096;
    public const int MaxLineCharacters = 512;
    public const int LinesPerPage = 36;
    public const int MaxSearchHits = 80;
    private readonly RtlDisplayLine[] _lines;
    private RtlTextProjection(RtlDisplayLine[] lines, bool partial, int length)
    {
        _lines = lines;
        Partial = partial;
        CapturedLength = length;
    }

    public IReadOnlyList<RtlDisplayLine> Lines => _lines;
    public int CapturedLength { get; }
    public bool Partial { get; }
    public int Pages => Math.Max(1, (_lines.Length + LinesPerPage - 1) / LinesPerPage);

    public static RtlTextProjection Create(string? text)
    {
        if (string.IsNullOrEmpty(text)) return new([], false, 0);
        int cap = Math.Min(text.Length, MaxCharacters);
        if (cap < text.Length && cap > 0 && char.IsHighSurrogate(text[cap - 1]) &&
            char.IsLowSurrogate(text[cap])) cap--;
        if (cap < text.Length && cap > 0 && text[cap - 1] == '\r' && text[cap] == '\n') cap--;

        List<RtlDisplayLine> lines = new List<RtlDisplayLine>();
        int cursor = 0;
        bool partial = cap < text.Length;
        while (cursor < cap && lines.Count < MaxLines)
        {
            int start = cursor;
            while (cursor < cap && text[cursor] is not ('\r' or '\n')) cursor++;
            int length = cursor - start;
            int displayLength = Math.Min(length, MaxLineCharacters);
            if (displayLength > 0 && displayLength < length &&
                char.IsHighSurrogate(text[start + displayLength - 1]) &&
                char.IsLowSurrogate(text[start + displayLength])) displayLength--;
            bool shortened = length != displayLength || cursor == cap && cap < text.Length;
            lines.Add(new(lines.Count + 1, text.Substring(start, displayLength), shortened));
            partial |= shortened;
            if (cursor < cap && text[cursor] == '\r') cursor++;
            if (cursor < cap && text[cursor] == '\n') cursor++;
        }
        if (cursor >= cap && cap > 0 && text[cap - 1] is '\r' or '\n' &&
            lines.Count < MaxLines)
            lines.Add(new(lines.Count + 1, "", false));
        partial |= cursor < cap;
        return new(lines.ToArray(), partial, cap);
    }

    public IReadOnlyList<RtlDisplayLine> Page(int index) =>
        _lines.Skip(Math.Clamp(index, 0, Pages - 1) * LinesPerPage)
            .Take(LinesPerPage).ToArray();

    public bool TryLine(string? input, out int line) =>
        int.TryParse(input, NumberStyles.None, CultureInfo.InvariantCulture, out line) &&
        line >= 1 && line <= _lines.Length;

    public IReadOnlyList<RtlTextHit> Search(string? query)
    {
        if (string.IsNullOrEmpty(query) || query.Length > 128 ||
            query.Contains('\n') || query.Contains('\r')) return [];
        List<RtlTextHit> results = new List<RtlTextHit>();
        foreach (RtlDisplayLine line in _lines)
        {
            int offset = 0;
            while (offset < line.Text.Length)
            {
                int found = line.Text.IndexOf(query, offset, StringComparison.OrdinalIgnoreCase);
                if (found < 0) break;
                results.Add(new(line.Number, found + 1, line.Text));
                if (results.Count == MaxSearchHits) return results;
                offset = found + Math.Max(1, query.Length);
            }
        }
        return results;
    }

    /// <summary>
    /// An intentionally naive TEXT marker list, not an SV declaration model.
    /// It cannot authorize symbols, HDL instances, Go to Definition, or HWIR links.
    /// </summary>
    public IReadOnlyList<RtlTextMarker> TextMarkers()
    {
        List<RtlTextMarker> marks = new List<RtlTextMarker>(64);
        foreach (RtlDisplayLine line in _lines)
        {
            string t = line.Text.TrimStart();
            if (t.StartsWith("module ", StringComparison.Ordinal) ||
                t.StartsWith("interface ", StringComparison.Ordinal) ||
                t.StartsWith("package ", StringComparison.Ordinal))
            {
                marks.Add(new(line.Number, t.Length <= 96 ? t : t[..96]));
                if (marks.Count == 64) break;
            }
        }
        return marks;
    }

    public string CopyDisplayedPage(int page) =>
        string.Join("\n", Page(page).Select(x => x.Text));
}

public sealed record RtlProblemRow(int Index, string Message);

public sealed record RtlProblemsPage(IReadOnlyList<RtlProblemRow> Rows,
    int Index, int PageCount, int Matches, bool Truncated);

/// <summary>Searches only displayed previews of accepted project-level diagnostic messages.</summary>
public static class RtlProblems
{
    public const int MaxQueryLength = 128;
    public const int MaxMessages = 4096;
    public const int PageSize = 10;
    private const int MaxPreviewInput = 512;

    public static RtlProblemsPage Query(StudioWorkspaceSession? session, bool stale,
        string search, int page)
    {
        if (session is null || stale || search.Length > MaxQueryLength)
            return new([], 0, 0, 0, false);

        int count = Math.Min(session.Diagnostics.Count, MaxMessages);
        var matches = new List<RtlProblemRow>();
        for (int i = 0; i < count; i++)
        {
            string? message = session.Diagnostics[i];
            if (message is { Length: > MaxPreviewInput })
                message = message[..MaxPreviewInput] + "…";
            string preview = UiSafetyPolicy.Preview(message, 280);
            if (preview.Contains(search, StringComparison.OrdinalIgnoreCase))
                matches.Add(new(i, preview));
        }

        int pageCount = (matches.Count + PageSize - 1) / PageSize;
        int current = Math.Clamp(page, 0, Math.Max(0, pageCount - 1));
        return new(matches.Skip(current * PageSize).Take(PageSize).ToArray(),
            current, pageCount, matches.Count, session.Diagnostics.Count > count);
    }
}
