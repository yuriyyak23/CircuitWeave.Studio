using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CircuitWeave.Studio.Integration;

namespace CircuitWeave.Studio.WinUI.Components;

/// <summary>Identity of a previously accepted, read-only snapshot text; not byte-identical export proof.</summary>
internal sealed record CodeArtifact(
    string Key, string Language, string Title, string Path,
    string? Sha256, long? ByteSize, bool HasDeclaredDigest,
    string? DecodedText, string? UnavailableReason, string Origin);

/// <summary>Published *local* source point; it does not authorize a cross-artifact relation.</summary>
internal sealed record CodePublishedPosition(int Line, int Column, string Label);

internal sealed record CodeLine(int Number, int Offset, string Visible, string Eol,
    int OriginalLength, bool EndsAtCaptureLimit = false)
{
    // A capture may end in the middle of a line even if its displayed prefix
    // fits the per-line limit. No complete-line claim in that case.
    public bool IsPartial => OriginalLength > Visible.Length || EndsAtCaptureLimit;
}
internal sealed record CodeSearchHit(int Line, int Column, string Preview);
internal sealed record CodeHeading(int Line, string Name, string Quality);

/// <summary>
/// Pure, bounded UI projection of an already decoded string. No filesystem access,
/// semantic parser, compiler or origin-byte normalization. EOLs remain in the model.
/// </summary>
internal sealed class CodeDocumentModel
{
    public const int CharacterLimit = 65_536;
    public const int LineLimit = 4_096;
    public const int LineCharacterLimit = 2_048;
    public const int SegmentLines = 36;
    public const int SearchLimit = 80;
    public const int HeadingLimit = 64;
    private const int SearchQueryLimit = 128;
    private readonly CodeLine[] _lines;

    private CodeDocumentModel(CodeLine[] lines, int decodedLength,
        int capturedLength, bool truncated, string eolDescription)
    {
        _lines = lines;
        DecodedLength = decodedLength;
        CapturedLength = capturedLength;
        IsPartial = truncated;
        EolDescription = eolDescription;
    }

    public IReadOnlyList<CodeLine> Lines => _lines;
    public int DecodedLength { get; }
    public int CapturedLength { get; }
    public bool IsPartial { get; }
    public string EolDescription { get; }
    public int SegmentCount => Math.Max(1, (_lines.Length + SegmentLines - 1) / SegmentLines);

    public static CodeDocumentModel Create(string? decoded)
    {
        if (decoded is null)
            return new CodeDocumentModel(Array.Empty<CodeLine>(), 0, 0, false, "not available");

        int cap = Math.Min(decoded.Length, CharacterLimit);
        if (cap > 0 && cap < decoded.Length &&
            char.IsHighSurrogate(decoded[cap - 1]) && char.IsLowSurrogate(decoded[cap])) cap--;
        // Do not split CRLF; it is one decoded separator.
        if (cap > 0 && cap < decoded.Length && decoded[cap - 1] == '\r' && decoded[cap] == '\n') cap--;

        List<CodeLine> lines = new List<CodeLine>(Math.Min(LineLimit, 256));
        int crlf = 0, lf = 0, cr = 0, cursor = 0;
        while (cursor <= cap && lines.Count < LineLimit)
        {
            int start = cursor;
            while (cursor < cap && decoded[cursor] != '\r' && decoded[cursor] != '\n') cursor++;
            int length = cursor - start;
            int visibleSize = Math.Min(length, LineCharacterLimit);
            if (visibleSize > 0 && visibleSize < length &&
                char.IsHighSurrogate(decoded[start + visibleSize - 1]) &&
                char.IsLowSurrogate(decoded[start + visibleSize])) visibleSize--;

            string visible = decoded.Substring(start, visibleSize);
            string eol = "";
            if (cursor < cap)
            {
                if (decoded[cursor] == '\r' && cursor + 1 < cap && decoded[cursor + 1] == '\n')
                { eol = "\r\n"; cursor += 2; crlf++; }
                else if (decoded[cursor++] == '\r') { eol = "\r"; cr++; }
                else { eol = "\n"; lf++; }
            }
            lines.Add(new CodeLine(lines.Count + 1, start, visible, eol, length,
                cursor == cap && eol.Length == 0 && cap < decoded.Length));
            // The trailing empty line is a real decoded location.
            if (cursor == cap && eol.Length == 0) break;
            if (cursor == cap && eol.Length != 0 && lines.Count == LineLimit) break;
        }
        // A terminal decoded EOL defines an additional empty line. If the
        // line budget ended immediately after that EOL, the empty line was
        // omitted even though the character cap itself was not reached.
        bool missingFinalLine = lines.Count == LineLimit &&
            (cursor < cap || (cursor == cap && lines[^1].Eol.Length != 0));
        bool partial = cap < decoded.Length || missingFinalLine ||
                       lines.Any(line => line.IsPartial);
        string eolDescription = (crlf > 0 ? "CRLF " + crlf : "") +
            (lf > 0 ? " LF " + lf : "") + (cr > 0 ? " CR " + cr : "");
        if (eolDescription.Length == 0) eolDescription = "no decoded EOL";
        return new CodeDocumentModel(lines.ToArray(), decoded.Length, cap, partial, eolDescription.Trim());
    }

    public IReadOnlyList<CodeLine> Segment(int segment)
    {
        int page = Math.Clamp(segment, 0, SegmentCount - 1);
        return _lines.Skip(page * SegmentLines).Take(SegmentLines).ToArray();
    }

    /// <summary>
    /// Copies a contiguous decoded range. For a shortened line only its visible
    /// prefix is contiguous; its original EOL is beyond omitted content.
    /// Multiple lines including a partial line cannot form an exact range.
    /// </summary>
    public string CopyDisplayedLines(int first, int last)
    {
        if (first < 1 || last < first || last > _lines.Length) return "";
        CodeLine[] selected = _lines.Skip(first - 1).Take(last - first + 1).ToArray();
        if (selected.Length > 1 && selected.Any(line => line.IsPartial)) return "";
        return string.Concat(selected.Select(line =>
            line.Visible + (line.IsPartial ? "" : line.Eol)));
    }

    /// <summary>Does the published local coordinate exist in the displayed projection?</summary>
    public bool ContainsPublishedPosition(CodePublishedPosition position)
    {
        if (position.Line < 1 || position.Line > _lines.Length || position.Column < 1)
            return false;
        CodeLine line = _lines[position.Line - 1];
        // The end-of-line insertion point is visible only for a complete line.
        return position.Column <= line.Visible.Length ||
            (!line.IsPartial && position.Column == line.Visible.Length + 1);
    }

    public bool TryGoToLine(string? input, out int line)
    {
        line = 0;
        return input is not null && int.TryParse(input, NumberStyles.None,
                CultureInfo.InvariantCulture, out line) && line >= 1 && line <= _lines.Length;
    }

    public IReadOnlyList<CodeSearchHit> Search(string? query)
    {
        if (string.IsNullOrEmpty(query) || query.Length > SearchQueryLimit)
            return Array.Empty<CodeSearchHit>();
        List<CodeSearchHit> hits = new List<CodeSearchHit>();
        foreach (CodeLine line in _lines)
        {
            int from = 0;
            while (from < line.Visible.Length && hits.Count < SearchLimit)
            {
                int index = line.Visible.IndexOf(query, from, StringComparison.OrdinalIgnoreCase);
                if (index < 0) break;
                hits.Add(new CodeSearchHit(line.Number, index + 1,
                    line.Visible.Substring(Math.Max(0, index - 20),
                        Math.Min(70, line.Visible.Length - Math.Max(0, index - 20)))));
                from = index + Math.Max(1, query.Length);
            }
            if (hits.Count == SearchLimit) break;
        }
        return hits;
    }

    /// <summary>Lexical labels only: neither semantic definitions nor source-map relations.</summary>
    public IReadOnlyList<CodeHeading> LexicalHeadings(string language)
    {
        List<CodeHeading> result = new List<CodeHeading>();
        foreach (CodeLine line in _lines)
        {
            string trimmed = line.Visible.TrimStart();
            string? kind = null;
            if (language == "SystemVerilog")
            {
                if (StartsWord(trimmed, "module")) kind = "module";
                else if (StartsWord(trimmed, "function")) kind = "function";
                else if (StartsWord(trimmed, "always") || StartsWord(trimmed, "always_ff") ||
                         StartsWord(trimmed, "always_comb")) kind = "always";
            }
            else if (language == "MLIR")
            {
                if (StartsWord(trimmed, "func.func") || StartsWord(trimmed, "hw.module") ||
                    StartsWord(trimmed, "module")) kind = "MLIR textual marker";
            }
            else if (language == "C#")
            {
                if (StartsWord(trimmed, "namespace") || StartsWord(trimmed, "class") ||
                    StartsWord(trimmed, "record") || StartsWord(trimmed, "struct") ||
                    StartsWord(trimmed, "#region")) kind = "C# textual marker";
            }
            if (kind is not null)
                result.Add(new CodeHeading(line.Number, kind + " · " +
                    (trimmed.Length > 90 ? trimmed[..90] + "…" : trimmed),
                    "Lexical only; not a published definition"));
            if (result.Count == HeadingLimit) break;
        }
        return result;
    }

    /// <summary>Best-effort UI-only fold; returns none if the lexical close is not observed.</summary>
    public int? LexicalFoldEnd(int openingLine, string language)
    {
        if (openingLine < 1 || openingLine > _lines.Length || language != "SystemVerilog") return null;
        string start = _lines[openingLine - 1].Visible.TrimStart();
        string? close = StartsWord(start, "module") ? "endmodule" :
            StartsWord(start, "function") ? "endfunction" :
            StartsWord(start, "always") || StartsWord(start, "always_ff") ||
            StartsWord(start, "always_comb") ? "end" : null;
        if (close is null) return null;
        for (int i = openingLine; i < Math.Min(_lines.Length, openingLine + 512); i++)
            if (StartsWord(_lines[i].Visible.TrimStart(), close)) return i + 1;
        return null;
    }

    private static bool StartsWord(string text, string word) =>
        text.StartsWith(word, StringComparison.Ordinal) &&
        (text.Length == word.Length || (!char.IsLetterOrDigit(text[word.Length]) &&
                                        text[word.Length] is not '_' and not '$' and not '.'));
}

internal static class CodeViewerCatalog
{
    public const int ArtifactLimit = 96;
    private static bool IsSha256(string? text) => text is { Length: 64 } &&
        text.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F');
    private static string? DisplaySha256(string? text) => IsSha256(text) ? text!.ToLowerInvariant() : null;

    /// <summary>Captures immutable references only; no path reads or digest recomputation.</summary>
    public static IReadOnlyList<CodeArtifact> From(StudioWorkspaceSession session)
    {
        List<CodeArtifact> files = new List<CodeArtifact>();
        if (session.RtlPreviews is { Count: > 0 })
        {
            foreach (StudioRtlPreview? rtl in session.RtlPreviews.Take(ArtifactLimit))
                files.Add(new CodeArtifact("rtl:" + rtl.ArtifactId + ":" + rtl.Sha256,
                    "SystemVerilog", "RTL · " + rtl.ArtifactId, rtl.AbsolutePath,
                    DisplaySha256(rtl.Sha256), rtl.Size,
                    rtl.HasDeclaredDigest && IsSha256(rtl.Sha256), rtl.Text,
                    rtl.UnavailableReason, "Published RTL inspection"));
        }
        else if (session.RtlArtifactPath is { } path)
        {
            StudioArtifactInspection[] inspected = session.Artifacts.Where(a =>
                string.Equals(a.AbsolutePath, path, StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
            StudioArtifactInspection? exact = inspected.Length == 1 ? inspected[0] : null;
            files.Add(new CodeArtifact("rtl:legacy:" + path,
                "SystemVerilog", "RTL · current candidate", path,
                DisplaySha256(exact?.ActualSha256), exact?.ActualSize,
                exact?.HasDeclaredDigest == true && IsSha256(exact?.ActualSha256),
                session.RtlText, session.RtlText is null ? "Published RTL text unavailable" : null,
                "Accepted workspace RTL projection; SHA only if uniquely inspected"));
        }
        foreach (StudioMlirPreview mlir in session.MlirPreviews ?? Array.Empty<StudioMlirPreview>())
        {
            if (files.Count >= ArtifactLimit) break;
            files.Add(new CodeArtifact("mlir:" + mlir.ArtifactId + ":" + mlir.Sha256,
                "MLIR", "MLIR · " + mlir.ArtifactId, mlir.AbsolutePath,
                DisplaySha256(mlir.Sha256),
                mlir.Size, mlir.HasDeclaredDigest && IsSha256(mlir.Sha256),
                mlir.Text, mlir.UnavailableReason,
                "Published MLIR inspection"));
        }
        if (session.CapturedSourceTexts is { } captured)
            foreach (KeyValuePair<string, string> pair in captured.OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase))
            {
                if (files.Count >= ArtifactLimit) break;
                StudioCapturedSourceFile[] matches = (session.SourceInventory?.CapturedSourceFiles ??
                    Array.Empty<StudioCapturedSourceFile>())
                    .Where(f => string.Equals(f.Path, pair.Key, StringComparison.OrdinalIgnoreCase))
                    .Take(2).ToArray();
                StudioCapturedSourceFile? source = matches.Length == 1 ? matches[0] : null;
                files.Add(new CodeArtifact("cs:" + pair.Key + ":" + source?.Sha256,
                    "C#", "C# · " + System.IO.Path.GetFileName(pair.Key),
                    pair.Key, DisplaySha256(source?.Sha256), source?.Length, false,
                    pair.Value, null, "Captured source snapshot; producer report is unqualified"));
            }
        return files;
    }

    /// <summary>No guessed source→RTL links; only same-file published declaration points.</summary>
    public static IReadOnlyList<CodePublishedPosition> Positions(
        StudioWorkspaceSession session, CodeArtifact artifact, bool stale = false)
    {
        IReadOnlyDictionary<string, string>? capturedTexts = session.CapturedSourceTexts;
        if (stale || artifact.Language != "C#" || session.SourceInventory is null ||
            capturedTexts is null || !capturedTexts.ContainsKey(artifact.Path) ||
            capturedTexts.Keys.Where(key =>
                string.Equals(key, artifact.Path, StringComparison.OrdinalIgnoreCase))
                .Take(2).Count() != 1 ||
            !IsSha256(artifact.Sha256) || !IsSha256(session.SourceInventory.SourceCaptureSha256))
            return Array.Empty<CodePublishedPosition>();
        // A producer declaration cannot target a file that is absent or ambiguous
        // in this capture inventory, or whose declared digest differs.
        StudioCapturedSourceFile[] matching = (session.SourceInventory.CapturedSourceFiles ??
            Array.Empty<StudioCapturedSourceFile>())
            .Where(f => string.Equals(f.Path, artifact.Path, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(f.Sha256, artifact.Sha256, StringComparison.OrdinalIgnoreCase))
            .Take(2).ToArray();
        if (matching.Length != 1 ||
            (session.BridgeProvenance is { SourceKind: "capturedWorkingTree" } bridge &&
             !string.Equals(bridge.SourceCaptureSha256,
                 session.SourceInventory.SourceCaptureSha256, StringComparison.OrdinalIgnoreCase)))
            return Array.Empty<CodePublishedPosition>();
        return session.SourceInventory.Symbols.SelectMany(symbol => symbol.Declarations.Select(d =>
                (symbol.Symbol, Declaration: d)))
            .Where(p => string.Equals(p.Declaration.File, artifact.Path, StringComparison.OrdinalIgnoreCase) &&
                p.Declaration.Line >= 1 && p.Declaration.Column >= 1)
            .Take(128)
            .Select(p => new CodePublishedPosition(p.Declaration.Line, p.Declaration.Column,
                p.Symbol + " · producer declaration location (local C# only)"))
            .ToArray();
    }
}
