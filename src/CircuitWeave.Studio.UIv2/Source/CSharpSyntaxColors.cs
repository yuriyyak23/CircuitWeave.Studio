using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

namespace CircuitWeave.Studio.UIv2.Source;

internal enum SourceSyntaxKind { Keyword, Comment, Literal, Number, Directive }

internal readonly record struct SourceSyntaxSpan(TextSpan Span, SourceSyntaxKind Kind);

internal sealed class CSharpSyntaxColors
{
    private readonly SourceSyntaxSpan[] _spans;

    private CSharpSyntaxColors(SourceSyntaxSpan[] spans) => _spans = spans;

    public static CSharpSyntaxColors Create(SourceDocumentModel document, CancellationToken token)
    {
        SyntaxNode root = CSharpSyntaxTree.ParseText(document.SyntaxText,
            cancellationToken: token).GetRoot(token);
        List<SourceSyntaxSpan> spans = [];

        void AddTrivia(SyntaxTriviaList trivia)
        {
            foreach (SyntaxTrivia item in trivia)
            {
                SyntaxKind kind = item.Kind();
                if (kind is SyntaxKind.SingleLineCommentTrivia or SyntaxKind.MultiLineCommentTrivia
                    or SyntaxKind.SingleLineDocumentationCommentTrivia or SyntaxKind.MultiLineDocumentationCommentTrivia)
                    spans.Add(new(item.FullSpan, SourceSyntaxKind.Comment));
                else if (item.IsDirective)
                    spans.Add(new(item.FullSpan, SourceSyntaxKind.Directive));
            }
        }

        foreach (SyntaxToken item in root.DescendantTokens())
        {
            token.ThrowIfCancellationRequested();
            AddTrivia(item.LeadingTrivia);
            SyntaxKind kind = item.Kind();
            if (item.Span.Length > 0)
            {
                if (SyntaxFacts.IsKeywordKind(kind))
                    spans.Add(new(item.Span, SourceSyntaxKind.Keyword));
                else if (kind == SyntaxKind.NumericLiteralToken)
                    spans.Add(new(item.Span, SourceSyntaxKind.Number));
                else if (kind is SyntaxKind.StringLiteralToken or SyntaxKind.CharacterLiteralToken
                    or SyntaxKind.Utf8StringLiteralToken or SyntaxKind.SingleLineRawStringLiteralToken
                    or SyntaxKind.MultiLineRawStringLiteralToken or SyntaxKind.Utf8SingleLineRawStringLiteralToken
                    or SyntaxKind.Utf8MultiLineRawStringLiteralToken or SyntaxKind.InterpolatedStringTextToken)
                    spans.Add(new(item.Span, SourceSyntaxKind.Literal));
            }
            AddTrivia(item.TrailingTrivia);
        }
        return new(spans.ToArray());
    }

    public IReadOnlyList<SourceSyntaxSpan> ForLine(SourceCodeLine line)
    {
        int first = 0, end = _spans.Length;
        while (first < end)
        {
            int middle = first + (end - first) / 2;
            if (_spans[middle].Span.End <= line.Offset) first = middle + 1;
            else end = middle;
        }

        int lineEnd = line.Offset + line.Text.Length;
        List<SourceSyntaxSpan> visible = [];
        for (int i = first; i < _spans.Length && _spans[i].Span.Start < lineEnd; i++)
        {
            if (visible.Count == 128) return [];
            SourceSyntaxSpan span = _spans[i];
            int start = Math.Max(line.Offset, span.Span.Start);
            int stop = Math.Min(lineEnd, span.Span.End);
            if (start < stop)
                visible.Add(span with { Span = TextSpan.FromBounds(start - line.Offset, stop - line.Offset) });
        }
        return visible;
    }
}
