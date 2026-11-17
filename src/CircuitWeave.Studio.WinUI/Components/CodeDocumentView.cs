using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using CircuitWeave.Studio.WinUI.DesignSystem;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.WinUI.Components;

internal sealed record CodeDocumentViewProps(
    CodeArtifact Artifact, IReadOnlyList<CodePublishedPosition> PublishedPositions,
    CodeArtifact? Comparison, long Revision, bool Stale, bool HighContrast,
    string CodeFont = StudioDesignTokens.CodeFont, int CodeSize = 13, int InitialLine = 0);

/// <summary>One bounded row, including a separately displayed (not copied) line number.</summary>
internal static class CodeLineView
{
    // A single-line lexer with a timeout. It cannot establish SV, C# or MLIR semantics.
    private static readonly Regex Lexemes = new(
        """(?<comment>//[^\r\n]*)|(?<literal>"(?:\\.|[^"\\])*")|(?<keyword>\b(?:module|endmodule|function|endfunction|always|always_ff|always_comb|input|output|wire|logic|assign|begin|end|if|else|class|namespace|record|struct|using|public|private|return|func|hw|firrtl|sv)\b)|(?<number>\b\d+(?:'[bBoOdDhH][\da-fA-F_xXzZ?]+)?\b)""",
        RegexOptions.Compiled | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(50));

    public static Element Render(CodeLine line, string query, bool syntaxColors,
        int fontSize, bool active, bool different, Action<int> onLine, string? fontFamily = null)
    {
        string value = line.Visible;
        Element body = syntaxColors || !string.IsNullOrEmpty(query)
            ? ColoredText(value, query, syntaxColors, fontSize, line.Number, fontFamily)
            : TextBlock(value.Length == 0 ? " " : value)
                .FontFamily(fontFamily ?? StudioDesignTokens.CodeFont).FontSize(fontSize)
                .IsTextSelectionEnabled().AutomationName("Decoded code line " + line.Number);
        return Border(HStack(4,
            Button(line.Number.ToString(), () => onLine(line.Number))
                .AutomationName("Select decoded text line " + line.Number)
                .ToolTip("Local decoded-text coordinate, not Go to Definition"),
            TextBlock(active ? "▶" : different ? "≠" : " ")
                .Foreground(active || different ? Theme.AccentText : Theme.SecondaryText),
            body,
            line.IsPartial ? TextBlock("PARTIAL line · " + line.Visible.Length +
                " visible of " + line.OriginalLength + " captured UTF-16 units" +
                (line.EndsAtCaptureLimit ? "; global capture limit reached" : ""))
                .Foreground(Theme.SecondaryText) : TextBlock("")
        )).Padding(1).Background(active ? Theme.LayerFill : Theme.CardBackground)
            .WithKey(line.Number.ToString());
    }

    private static Element ColoredText(string value, string query, bool syntaxColors,
        int fontSize, int lineNumber, string? fontFamily)
    {
        if (value.Length == 0) value = " ";
        byte[] kind = new byte[value.Length];
        if (syntaxColors)
        {
            try
            {
                foreach (Match match in Lexemes.Matches(value))
                {
                    byte color = match.Groups["comment"].Success ? (byte)1 :
                        match.Groups["keyword"].Success || match.Groups["number"].Success ? (byte)2 : (byte)0;
                    for (int i = match.Index; i < match.Index + match.Length; i++) kind[i] = color;
                }
            }
            catch (RegexMatchTimeoutException) { Array.Clear(kind); }
        }
        if (!string.IsNullOrEmpty(query) && query.Length <= 128)
        {
            int search = 0;
            while (search < value.Length)
            {
                int pos = value.IndexOf(query, search, StringComparison.OrdinalIgnoreCase);
                if (pos < 0) break;
                for (int i = pos; i < pos + query.Length; i++) kind[i] = 3;
                search = pos + Math.Max(1, query.Length);
            }
        }
        List<RichTextInline> inlines = new List<RichTextInline>();
        for (int start = 0; start < value.Length;)
        {
            byte current = kind[start];
            int end = start + 1;
            while (end < value.Length && kind[end] == current) end++;
            string segment = value[start..end];
            inlines.Add(current is 2 or 3
                ? Run(segment).FontWeight(Microsoft.UI.Text.FontWeights.Bold)
                : Run(segment));
            start = end;
        }
        return RichTextBlock([Paragraph(inlines.ToArray()).Margin(0)])
            .FontFamily(fontFamily ?? StudioDesignTokens.CodeFont).FontSize(fontSize)
            .Set(block => block.IsTextSelectionEnabled = true)
            .AutomationName("Decoded code line " + lineNumber +
                (query.Length > 0 ? " · search matches shown in accent color" : ""));
    }
}

/// <summary>
/// Read-only, snapshot-keyed, segment-based native WinUI surface.
/// Actions are local UI state/clipboard only. There is no I/O, compiler or LSP.
/// </summary>
internal sealed class CodeDocumentView : Component<CodeDocumentViewProps>
{
    public override Element Render()
    {
        // A caller may provide an admitted source line; the host keys this view by
        // snapshot, artifact digest and line so state cannot survive source replacement.
        (int segment, Action<int> setSegment) = UseState(
            Props.InitialLine > 0 ? (Props.InitialLine - 1) / CodeDocumentModel.SegmentLines : 0);
        (int activeLine, Action<int> setActiveLine) = UseState(Props.InitialLine > 0 ?
            Props.InitialLine : 0);
        (string goText, Action<string> setGoText) = UseState("");
        (string search, Action<string> setSearch) = UseState("");
        (int hitPage, Action<int> setHitPage) = UseState(0);
        (int headingPage, Action<int> setHeadingPage) = UseState(0);
        (string copyStart, Action<string> setCopyStart) = UseState("1");
        (string copyEnd, Action<string> setCopyEnd) = UseState("1");
        (int foldStart, Action<int> setFoldStart) = UseState(0);
        (int size, Action<int> setSize) = UseState(Math.Clamp(Props.CodeSize, 12, 24));
        // Preserve the shell's existing font-size reconciliation behavior.
        UseEffect(() => setSize(Math.Clamp(Props.CodeSize, 12, 24)), Props.CodeSize);
        (int fontOverride, Action<int> setFontOverride) = UseState(0);
        string codeFont = fontOverride switch
        {
            1 => "Cascadia Mono",
            2 => "Consolas",
            3 => "Courier New",
            _ => Props.CodeFont
        };
        (int spacing, Action<int> setSpacing) = UseState(2);
        (bool lexerEnabled, Action<bool> setLexerEnabled) = UseState(true);
        (string status, Action<string> setStatus) = UseState("");

        CodeDocumentModel model = UseMemo(
            () => CodeDocumentModel.Create(Props.Artifact.DecodedText),
            new object[] { Props.Artifact.Key, Props.Artifact.DecodedText ?? "" });
        CodeDocumentModel? peer = UseMemo(
            () => Props.Comparison is null ? null :
                CodeDocumentModel.Create(Props.Comparison.DecodedText),
            new object[] { Props.Comparison?.Key ?? "", Props.Comparison?.DecodedText ?? "" });
        IReadOnlyList<CodeSearchHit> hits = UseMemo(
            () => model.Search(search), new object[] { model, search });
        IReadOnlyList<CodeHeading> headings = UseMemo(
            () => model.LexicalHeadings(Props.Artifact.Language),
            new object[] { model, Props.Artifact.Language });
        int page = Math.Clamp(segment, 0, model.SegmentCount - 1);
        int hitsPage = Math.Clamp(hitPage, 0, Math.Max(0, (hits.Count - 1) / 10));
        int headingsPage = Math.Clamp(headingPage, 0, Math.Max(0, (headings.Count - 1) / 8));
        int? foldEnd = foldStart > 0 ? model.LexicalFoldEnd(foldStart, Props.Artifact.Language) : null;
        IReadOnlyList<CodeLine> visible = model.Segment(page)
            .Where(line => foldEnd is null || line.Number <= foldStart || line.Number >= foldEnd.Value)
            .ToArray();
        int first = page * CodeDocumentModel.SegmentLines + 1;
        int last = Math.Min((page + 1) * CodeDocumentModel.SegmentLines, model.Lines.Count);
        bool syntax = lexerEnabled && !Props.HighContrast;

        void Navigate(int line)
        {
            if (line < 1 || line > model.Lines.Count)
            {
                setStatus("Unavailable: line is not in the captured preview (possibly Truncated).");
                return;
            }
            setSegment((line - 1) / CodeDocumentModel.SegmentLines);
            setActiveLine(line);
            setCopyStart(line.ToString()); setCopyEnd(line.ToString());
            setStatus("Local decoded-text line " + line + "; no cross-artifact relation is inferred.");
        }

        void Go()
        {
            if (model.TryGoToLine(goText, out int target)) Navigate(target);
            else setStatus("Invalid or unavailable line. Enter 1–" + model.Lines.Count +
                "; a truncated preview cannot navigate beyond its bound.");
        }

        void Copy(int start, int end)
        {
            if (start < 1 || end < start || end > model.Lines.Count || end - start >= 256)
            {
                setStatus("Copy blocked: select a displayed range of at most 256 lines.");
                return;
            }
            bool partial = model.Lines.Skip(start - 1).Take(end - start + 1)
                .Any(line => line.IsPartial);
            if (partial && end > start)
            {
                setStatus("Copy blocked: a partial line has hidden text before its original EOL. " +
                    "A multi-line contiguous decoded range cannot be claimed; select one displayed prefix.");
                return;
            }
            string selected = model.CopyDisplayedLines(start, end);
            try
            {
                DataPackage package = new DataPackage();
                package.SetText(selected);
                Clipboard.SetContent(package);
                setStatus("Copied displayed decoded lines " + start + "–" + end +
                    (partial ? " · PARTIAL prefix ONLY; hidden tail and distant EOL omitted" :
                        " · original decoded EOLs retained") +
                    ". Not original bytes/encoding/BOM.");
            }
            catch (Exception)
            {
                setStatus("Clipboard unavailable. No source artifact was modified.");
            }
        }

        void CopyRange()
        {
            if (model.TryGoToLine(copyStart, out int start) &&
                model.TryGoToLine(copyEnd, out int end)) Copy(start, end);
            else setStatus("Copy blocked: range must be within captured preview.");
        }

        Element Header() => VStack(4,
            HStack(8,
                TextBlock(Props.Artifact.Title).Bold(),
                TextBlock(Props.Artifact.Language).Foreground(Theme.SecondaryText),
                TextBlock(Props.Stale ? "STALE accepted snapshot" : "UNQUALIFIED preview")
                    .Foreground(Theme.AccentText)),
            TextBlock(Props.Artifact.Path).IsTextSelectionEnabled()
                .AutomationName("Artifact path"),
            TextBlock("SHA-256: " + (Props.Artifact.Sha256 ?? "unavailable") +
                " · size: " + (Props.Artifact.ByteSize?.ToString() ?? "unknown") + " bytes · " +
                (Props.Artifact.HasDeclaredDigest ? "declared digest matched; integrity only" :
                    "not manifest-anchored; unqualified") + " · " + Props.Artifact.Origin)
                .IsTextSelectionEnabled(),
            TextBlock("Decoded string (not original bytes/BOM/encoding) · " +
                model.EolDescription + " · " + model.CapturedLength + " of " +
                model.DecodedLength + " UTF-16 units accepted into this local projection" +
                (model.IsPartial ? " · TRUNCATED/PARTIAL: at most " +
                    CodeDocumentModel.CharacterLimit + " units, " +
                    CodeDocumentModel.LineLimit + " lines, " +
                    CodeDocumentModel.LineCharacterLimit + " units/line" :
                    " · no local truncation; upstream file completeness unqualified"))
                .Foreground(model.IsPartial ? Theme.AccentText : Theme.SecondaryText),
            TextBlock(Props.Stale
                ? "Stale: last accepted publication shown; live-file identity is not rechecked."
                : "Display-only candidate; never hardware verification or semantic admission.")
        );

        if (Props.Artifact.DecodedText is null)
            return VStack(8,
                Header(),
                TextBlock("UNAVAILABLE / PARTIAL: " +
                    (Props.Artifact.UnavailableReason ?? "No decoded text in published snapshot.")),
                Button("Go to Definition · unavailable", () => { }).IsEnabled(false)
                    .ToolTip("No validated exact source↔RTL span in the current public contracts."))
                .Padding(8);

        return VStack(8,
            Header(),
            HStack(6,
                TextBox(search, value => { setSearch(value); setHitPage(0); },
                    placeholderText: "Find in captured preview (≤128 chars)")
                    .Width(290).AutomationName("Find in displayed decoded code"),
                TextBlock("Matches: " + hits.Count + " / max " + CodeDocumentModel.SearchLimit +
                    (search.Length > 128 ? " · query too long" : "")),
                TextBox(goText, setGoText, placeholderText: "Line").Width(75)
                    .AutomationName("Go to line number"),
                Button("Go to line", Go).AutomationName("Go to decoded line")),
            HStack(6,
                Button("◀ Segment", () => setSegment(Math.Max(0, page - 1)))
                    .IsEnabled(page > 0).AutomationName("Previous code segment"),
                TextBlock("Lines " + first + "–" + last + " of captured " + model.Lines.Count +
                    " · segment " + (page + 1) + "/" + model.SegmentCount),
                Button("Segment ▶", () => setSegment(Math.Min(model.SegmentCount - 1, page + 1)))
                    .IsEnabled(page < model.SegmentCount - 1)
                    .AutomationName("Next code segment"),
                Button("− font", () => setSize(Math.Max(12, size - 1))).IsEnabled(size > 12),
                TextBlock(size + " DIP · " + codeFont),
                ComboBox(new[] { "Workspace font", "Cascadia Mono", "Consolas", "Courier New" },
                    fontOverride, setFontOverride)
                    .AutomationName("Select read-only code font"),
                Button("+ font", () => setSize(Math.Min(24, size + 1))).IsEnabled(size < 24),
                Button("Spacing " + spacing, () => setSpacing((spacing + 2) % 6)),
                Button(lexerEnabled ? "Adaptive lexer: on" : "Adaptive lexer: off",
                    () => setLexerEnabled(!lexerEnabled))
                    .IsEnabled(!Props.HighContrast)
                    .ToolTip(Props.HighContrast ? "High Contrast: use system colors" :
                        "Lexical color only; not a parser")),
            HStack(4,
                TextBlock("Overview (captured segments):"),
                ForEach(Enumerable.Range(0, Math.Min(12, model.SegmentCount))
                    .Select(i => i * model.SegmentCount / Math.Min(12, model.SegmentCount)).Distinct(),
                    i => Button((i == page ? "● " : "") + (i * CodeDocumentModel.SegmentLines + 1),
                            () => setSegment(i))
                        .AutomationName("Overview jump to captured line " +
                            (i * CodeDocumentModel.SegmentLines + 1))
                        .WithKey("overview:" + i))),
            TextBlock("Line numbers are separate from copied text. Horizontal scroll and original spaces are retained; folding is lexical only."),
            Border(ScrollView(VStack(spacing,
                ForEach(visible, line => CodeLineView.Render(line, search, syntax,
                    size, activeLine == line.Number,
                    peer is not null && (line.Number > peer.Lines.Count ||
                        !string.Equals(line.Visible, peer.Lines[line.Number - 1].Visible, StringComparison.Ordinal)),
                    Navigate, codeFont))
            ).Padding(6))
                .Height(420)
                .Set(s =>
                {
                    s.ContentOrientation = ScrollingContentOrientation.Both;
                    s.HorizontalScrollMode = ScrollingScrollMode.Enabled;
                    s.HorizontalScrollBarVisibility = ScrollingScrollBarVisibility.Visible;
                })
            ).Background(Theme.LayerFill),
            foldEnd is null ? TextBlock("No active lexical fold") :
                TextBlock("LEXICAL FOLD ONLY: lines " + (foldStart + 1) + "–" + (foldEnd.Value - 1) +
                    " hidden locally. No claim about HDL structure."),
            HStack(6,
                Button("Unfold", () => setFoldStart(0)).IsEnabled(foldEnd is not null),
                TextBlock("Detected markers (local jump, NOT Go to Definition):"),
                Button("Previous markers", () => setHeadingPage(Math.Max(0, headingsPage - 1)))
                    .IsEnabled(headingsPage > 0),
                TextBlock((headingsPage + 1) + "/" + Math.Max(1, (headings.Count + 7) / 8)),
                Button("Next markers", () => setHeadingPage(Math.Min((headings.Count - 1) / 8, headingsPage + 1)))
                    .IsEnabled((headingsPage + 1) * 8 < headings.Count)),
            ForEach(headings.Skip(headingsPage * 8).Take(8), h =>
                HStack(6,
                    Button("Line " + h.Line, () => Navigate(h.Line))
                        .AutomationName("Jump to lexical marker at decoded line " + h.Line),
                    Button("Fold", () => setFoldStart(h.Line))
                        .IsEnabled(model.LexicalFoldEnd(h.Line, Props.Artifact.Language) is not null)
                        .ToolTip("UI-only lexical fold; not a parsed scope"),
                    TextBlock(h.Name + " · " + h.Quality).FontSize(12))
                    .WithKey("head:" + h.Line)),
            headings.Count == CodeDocumentModel.HeadingLimit ?
                TextBlock("PARTIAL markers: first " + CodeDocumentModel.HeadingLimit + " only.") :
                TextBlock("Marker inventory is not a semantic symbol table."),
            HStack(6,
                TextBlock("Search results (bounded):"),
                Button("Previous results", () => setHitPage(Math.Max(0, hitsPage - 1)))
                    .IsEnabled(hitsPage > 0),
                TextBlock((hitsPage + 1) + "/" + Math.Max(1, (hits.Count + 9) / 10)),
                Button("Next results", () => setHitPage(Math.Min((hits.Count - 1) / 10, hitsPage + 1)))
                    .IsEnabled((hitsPage + 1) * 10 < hits.Count),
                ForEach(hits.Skip(hitsPage * 10).Take(10), hit =>
                    Button(hit.Line + ":" + hit.Column, () => Navigate(hit.Line))
                        .AutomationName("Search hit at line " + hit.Line + " column " + hit.Column)
                        .WithKey("hit:" + hit.Line + ":" + hit.Column))),
            hits.Count == CodeDocumentModel.SearchLimit ?
                TextBlock("PARTIAL search: first " + CodeDocumentModel.SearchLimit +
                    " matches are reachable by page. More matches may exist.") :
                TextBlock("Search matches are paged; underlying text is unchanged."),
            HStack(6,
                TextBox(copyStart, setCopyStart, placeholderText: "From line")
                    .Width(95).AutomationName("Copy from decoded line"),
                TextBox(copyEnd, setCopyEnd, placeholderText: "To line")
                    .Width(95).AutomationName("Copy to decoded line"),
                Button("Copy displayed decoded range", CopyRange)
                    .AutomationName("Copy selected displayed decoded line range"),
                Button("Copy visible segment", () => Copy(first, last)),
                TextBlock("≤256 lines; EOLs retained, no byte-identical promise")),
            Props.Stale || Props.PublishedPositions.Count == 0
                ? TextBlock(Props.Stale
                    ? "STALE: published coordinate links disabled for retained previous snapshot."
                    : "Published local source points: unavailable. Semantic navigation disabled.")
                : VStack(3,
                    TextBlock("Producer-reported C# declaration points · local file only (UNQUALIFIED):"),
                    ForEach(Props.PublishedPositions.Take(8), pos =>
                        Button(pos.Line + ":" + pos.Column + " · " + pos.Label,
                            () =>
                            {
                                Navigate(pos.Line);
                                setStatus("Producer-reported local source point " + pos.Line + ":" +
                                    pos.Column + "; exact span and cross-artifact target unavailable.");
                            })
                            .IsEnabled(!Props.Stale && model.ContainsPublishedPosition(pos))
                            .ToolTip("Published line/column in this captured source, no RTL mapping")
                            .WithKey("position:" + pos.Line + ":" + pos.Column + ":" + pos.Label))),
            Button("Source ↔ HWIR ↔ RTL / Go to Definition: BLOCKED", () => { })
                .IsEnabled(false)
                .ToolTip("No exact digest-scoped RTL location span in public StudioImportedSourceMapping. Names and signal strings are insufficient."),
            peer is null ? TextBlock("") :
                TextBlock("VISUAL LINE-ALIGNED DIFF ONLY against " + Props.Comparison!.Title +
                    " · SHA " + (Props.Comparison.Sha256 ?? "unavailable") +
                    " · ≠ marks displayed line-number differences; not equivalence, not an exact source map." +
                    (peer.IsPartial ? " · COMPARED PREVIEW PARTIAL" : "")),
            TextBlock(status).AutomationName("Code viewer status")
        ).Padding(8);
    }
}
