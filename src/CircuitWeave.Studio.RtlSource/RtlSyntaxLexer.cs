using System.Diagnostics;

namespace CircuitWeave.Studio.RtlSource;

internal sealed record RtlLexicalResult(
    RtlSourceToken[] Tokens, RtlModuleBoundary[] Modules, bool IsTruncated);

/// <summary>
/// Conservative lexical coloring. No preprocessing, expression evaluation, elaboration,
/// SystemVerilog grammar validation, module instance inference or source mapping.
/// </summary>
internal static class RtlSyntaxLexer
{
    private static readonly HashSet<string> Keywords = new(StringComparer.Ordinal)
    {
        "module", "macromodule", "endmodule", "input", "output", "inout",
        "wire", "logic", "reg", "bit", "integer", "signed", "unsigned",
        "parameter", "localparam", "assign", "always", "always_ff",
        "always_comb", "always_latch", "initial", "final", "begin", "end",
        "if", "else", "case", "casex", "casez", "endcase", "default",
        "for", "foreach", "while", "generate", "endgenerate", "genvar",
        "posedge", "negedge", "or", "and", "not", "typedef", "struct",
        "enum", "function", "endfunction", "task", "endtask",
        "automatic", "static", "interface", "endinterface", "package",
        "endpackage", "class", "endclass", "program", "endprogram",
        "checker", "endchecker", "primitive", "endprimitive",
        "bind", "import", "export", "virtual", "config", "endconfig"
    };

    private static readonly HashSet<string> Uninterpreted = new(StringComparer.Ordinal)
    {
        "interface", "package", "class", "program", "checker",
        "primitive", "bind", "config", "generate", "endgenerate",
        "import", "export", "virtual"
    };

    public static RtlLexicalResult Scan(string source, RtlSourceLine[] lines,
        List<RtlSourceDiagnostic> diagnostics, Stopwatch started,
        TimeSpan budget, CancellationToken cancellationToken)
    {
        List<RtlSourceToken> tokens = new List<RtlSourceToken>();
        int index = 0;
        int steps = 0;
        bool shortened = false;
        while (index < source.Length)
        {
            if ((steps++ & 1023) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (started.Elapsed >= budget)
                    throw new TimeoutException("RTL lexical preview timed out.");
            }
            if (tokens.Count >= RtlSourcePreview.MaxTokens)
            {
                shortened = true;
                AddDiagnostic(diagnostics, "RTL_TOKENS_TRUNCATED",
                    "Lexical coloring stopped at 100,000 tokens; remaining text is raw.",
                    LineOf(lines, index));
                break;
            }

            int start = index;
            char current = source[index];
            if (char.IsWhiteSpace(current))
            {
                index++;
                continue;
            }

            RtlTokenKind? kind = null;
            if (current == '/' && index + 1 < source.Length && source[index + 1] == '/')
            {
                index += 2;
                while (index < source.Length && source[index] is not ('\r' or '\n'))
                    index++;
                kind = RtlTokenKind.LineComment;
            }
            else if (current == '/' && index + 1 < source.Length &&
                     source[index + 1] == '*')
            {
                int end = source.IndexOf("*/", index + 2, StringComparison.Ordinal);
                index = end < 0 ? source.Length : end + 2;
                kind = RtlTokenKind.BlockComment;
                if (end < 0)
                    AddDiagnostic(diagnostics, "RTL_BLOCK_COMMENT_UNTERMINATED",
                        "Unterminated block comment; do not interpret following text.",
                        LineOf(lines, start));
            }
            else if (current == '"')
            {
                index++;
                bool closed = false;
                while (index < source.Length)
                {
                    if (source[index] is '\r' or '\n') break;
                    if (source[index] == '\\')
                    {
                        if (index + 1 < source.Length && source[index + 1] is not ('\r' or '\n'))
                        {
                            index += 2;
                            continue;
                        }
                        index++;
                        break;
                    }
                    if (source[index++] == '"')
                    {
                        closed = true;
                        break;
                    }
                }
                kind = RtlTokenKind.String;
                if (!closed)
                    AddDiagnostic(diagnostics, "RTL_STRING_UNTERMINATED",
                        "Unterminated string; no syntax is inferred from it.",
                        LineOf(lines, start));
            }
            else if (current == '\\')
            {
                index++;
                while (index < source.Length && !char.IsWhiteSpace(source[index]))
                    index++;
                kind = RtlTokenKind.EscapedIdentifier;
                if (index == start + 1 || index == source.Length)
                    AddDiagnostic(diagnostics, "RTL_ESCAPED_ID_TERMINATOR",
                        "Escaped identifier lacks a separating whitespace terminator.",
                        LineOf(lines, start));
            }
            else if (current == (char)0x60) // SystemVerilog preprocessor, never execute.
            {
                // A directive or macro invocation may contain keywords in its operands.
                // Treat the whole logical line (including backslash continuations) as
                // uninterpreted. Indexing those words as real modules is unsafe.
                index = ConsumeDirectiveLine(source, index + 1, started, budget,
                    cancellationToken);
                kind = RtlTokenKind.Directive;
                AddDiagnostic(diagnostics, "RTL_DIRECTIVE_UNINTERPRETED",
                    "Preprocessor input is opaque; macros/includes are not evaluated.",
                    LineOf(lines, start));
            }
            else if (char.IsAsciiDigit(current) ||
                     current == '\'' && index + 1 < source.Length &&
                     "sSbBoOdDhH".Contains(source[index + 1]))
            {
                index++;
                while (index < source.Length &&
                    (char.IsAsciiLetterOrDigit(source[index]) ||
                     source[index] is '_' or '\'' or '?'))
                    index++;
                kind = RtlTokenKind.Number; // Never converted to Int64/UInt64.
            }
            else if (IsIdentifierStart(current))
            {
                index++;
                while (index < source.Length && IsIdentifierPart(source[index]))
                    index++;
                string identifier = source[start..index];
                if (Keywords.Contains(identifier))
                {
                    kind = RtlTokenKind.Keyword;
                    if (Uninterpreted.Contains(identifier))
                        AddDiagnostic(diagnostics, "RTL_CONSTRUCT_UNINTERPRETED",
                            "Unsupported construction '" + identifier +
                            "' remains raw text; no semantic analysis performed.",
                            LineOf(lines, start));
                }
                else kind = RtlTokenKind.Identifier;
            }
            else index++; // Any other syntax stays exactly as it appeared.
            if (kind is not null)
                tokens.Add(new RtlSourceToken(kind.Value, start, index - start));
        }

        List<RtlModuleBoundary> modules = new List<RtlModuleBoundary>();
        List<RtlSourceToken> visibleTokens = new List<RtlSourceToken>(tokens.Count);
        Stack<(string Name, int StartLine)> stack = new Stack<(string Name, int StartLine)>();
        // Without running the producer's preprocessor, neither branch of an
        // ifdef/ifndef is known to be active. Do not invent boundaries from it.
        int conditionalDepth = 0;
        for (int i = 0; i < tokens.Count; i++)
        {
            if ((i & 1023) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (started.Elapsed >= budget)
                    throw new TimeoutException("RTL module indexing timed out.");
            }
            RtlSourceToken current = tokens[i];
            if (current.Kind == RtlTokenKind.Directive)
            {
                visibleTokens.Add(current); // The opaque directive itself can be highlighted.
                ReadOnlySpan<char> name = DirectiveName(source, current);
                if (name.SequenceEqual("ifdef") || name.SequenceEqual("ifndef"))
                {
                    conditionalDepth++;
                    AddDiagnostic(diagnostics, "RTL_CONDITIONAL_UNINTERPRETED",
                        "Conditional compilation cannot be resolved; module navigation within it is suppressed.",
                        LineOf(lines, current.Offset));
                }
                else if (name.SequenceEqual("endif"))
                {
                    if (conditionalDepth > 0) conditionalDepth--;
                    else AddDiagnostic(diagnostics, "RTL_PREPROCESSOR_UNBALANCED",
                        "Unmatched preprocessor endif.", LineOf(lines, current.Offset));
                }
                else if ((name.SequenceEqual("else") || name.SequenceEqual("elsif")) &&
                         conditionalDepth == 0)
                {
                    AddDiagnostic(diagnostics, "RTL_PREPROCESSOR_UNBALANCED",
                        "Conditional branch directive without a matching ifdef/ifndef.",
                        LineOf(lines, current.Offset));
                }
                continue;
            }
            // The conditional region is not preprocessed. Leave all its
            // source characters raw rather than coloring an inactive branch.
            if (conditionalDepth > 0 && current.Kind != RtlTokenKind.Keyword)
                continue;
            if (current.Kind != RtlTokenKind.Keyword)
            {
                visibleTokens.Add(current);
                continue;
            }
            ReadOnlySpan<char> word = source.AsSpan(current.Offset, current.Length);
            if (conditionalDepth > 0)
            {
                if (word.SequenceEqual("module") || word.SequenceEqual("macromodule") ||
                    word.SequenceEqual("endmodule"))
                    AddDiagnostic(diagnostics, "RTL_CONDITIONAL_MODULE_SKIPPED",
                        "Module-like tokens under unresolved conditional compilation are not indexed.",
                        LineOf(lines, current.Offset));
                continue;
            }
            visibleTokens.Add(current);
            if (word.SequenceEqual("module") || word.SequenceEqual("macromodule"))
            {
                int next = i + 1;
                while (next < tokens.Count && tokens[next].Kind is
                    RtlTokenKind.LineComment or RtlTokenKind.BlockComment)
                    next++;
                if (next < tokens.Count && tokens[next].Kind == RtlTokenKind.Keyword &&
                    (source.AsSpan(tokens[next].Offset, tokens[next].Length).SequenceEqual("automatic") ||
                     source.AsSpan(tokens[next].Offset, tokens[next].Length).SequenceEqual("static")))
                    next++;
                if (next < tokens.Count && tokens[next].Kind is
                    RtlTokenKind.Identifier or RtlTokenKind.EscapedIdentifier)
                {
                    if (stack.Count > 0)
                        AddDiagnostic(diagnostics, "RTL_NESTED_MODULE",
                            "Nested module-like tokens encountered; boundaries are lexical only.",
                            LineOf(lines, current.Offset));
                    RtlSourceToken nameToken = tokens[next];
                    stack.Push((source.Substring(nameToken.Offset, nameToken.Length),
                        LineOf(lines, current.Offset)));
                }
                else
                    AddDiagnostic(diagnostics, "RTL_MODULE_NAME_UNKNOWN",
                        "Module declaration lacks a lexically recognizable name.",
                        LineOf(lines, current.Offset));
            }
            else if (word.SequenceEqual("endmodule"))
            {
                if (stack.Count == 0)
                    AddDiagnostic(diagnostics, "RTL_ENDMODULE_UNMATCHED",
                        "Unmatched endmodule keyword.", LineOf(lines, current.Offset));
                else
                {
                    (string Name, int StartLine) opening = stack.Pop();
                    modules.Add(new RtlModuleBoundary(opening.Name, opening.StartLine,
                        LineOf(lines, current.Offset)));
                }
            }
        }
        if (conditionalDepth > 0)
            AddDiagnostic(diagnostics, "RTL_PREPROCESSOR_UNBALANCED",
                "Unclosed conditional compilation region; omitted module boundaries remain unqualified.",
                lines.Length);
        while (stack.Count > 0)
        {
            (string Name, int StartLine) opening = stack.Pop();
            modules.Add(new RtlModuleBoundary(opening.Name, opening.StartLine, null));
            AddDiagnostic(diagnostics, "RTL_MODULE_INCOMPLETE",
                "Module has no visible endmodule (possibly truncated preview).",
                opening.StartLine);
        }

        return new(visibleTokens.ToArray(),
            modules.OrderBy(m => m.StartLine).ToArray(), shortened);
    }

    private static ReadOnlySpan<char> DirectiveName(string source, RtlSourceToken token)
    {
        int start = token.Offset + 1;
        int end = start;
        int boundary = token.Offset + token.Length;
        while (end < boundary && IsIdentifierPart(source[end])) end++;
        return source.AsSpan(start, end - start);
    }

    private static int ConsumeDirectiveLine(string source, int cursor,
        Stopwatch started, TimeSpan budget, CancellationToken cancellationToken)
    {
        while (true)
        {
            int end = cursor;
            while (end < source.Length && source[end] is not ('\r' or '\n'))
            {
                if ((end & 4095) == 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (started.Elapsed >= budget)
                        throw new TimeoutException("RTL preprocessor preview timed out.");
                }
                end++;
            }
            if (end == source.Length) return end;
            if (end == cursor || source[end - 1] != '\\') return end;
            // This source line has a preprocessor continuation, not an
            // independent SystemVerilog declaration on the next physical line.
            cursor = end + (source[end] == '\r' && end + 1 < source.Length &&
                source[end + 1] == '\n' ? 2 : 1);
        }
    }

    private static bool IsIdentifierStart(char c) =>
        char.IsAsciiLetter(c) || c is '_' or '$';

    private static bool IsIdentifierPart(char c) =>
        char.IsAsciiLetterOrDigit(c) || c is '_' or '$';

    private static int LineOf(RtlSourceLine[] lines, int offset)
    {
        int low = 0;
        int high = lines.Length - 1;
        while (low <= high)
        {
            int middle = low + (high - low) / 2;
            if (lines[middle].Offset <= offset) low = middle + 1;
            else high = middle - 1;
        }
        return Math.Max(1, high + 1);
    }

    private static void AddDiagnostic(List<RtlSourceDiagnostic> diagnostics,
        string code, string message, int line)
    {
        if (diagnostics.Count < 128)
            diagnostics.Add(new RtlSourceDiagnostic(code, message, line));
    }
}
