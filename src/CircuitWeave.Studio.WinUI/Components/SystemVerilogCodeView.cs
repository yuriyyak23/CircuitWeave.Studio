using System.Text.RegularExpressions;
using Microsoft.UI.Reactor;
using CircuitWeave.Studio.WinUI.DesignSystem;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.WinUI.Components;

internal static partial class SystemVerilogCodeView
{
    public static (string Text, string Status) SelectModule(string? source, CircuitWeave.Studio.Contracts.StudioGraphSnapshot graph, string? selectedId)
    {
        if (source is null) return ("Preview unavailable.", "RTL preview unavailable.");
        StudioGraphNode? node = graph.Nodes.FirstOrDefault(n => n.Id == selectedId);
        StudioGraphNode? module = node?.Kind == CircuitWeave.Studio.Contracts.StudioGraphNodeKind.Module ? node :
            graph.Nodes.FirstOrDefault(n => n.Kind == CircuitWeave.Studio.Contracts.StudioGraphNodeKind.Module && n.Id == node?.ModuleId);
        if (module is null) return (source, "Containing module is not identified; showing the published RTL file.");
        Match[] tokens = Regex.Matches(source, @"//[^\r\n]*|/\*[\s\S]*?\*/|""(?:\\.|[^""\\])*""|\b(?:module|endmodule)\b|[a-zA-Z_][a-zA-Z0-9_$]*", RegexOptions.CultureInvariant).Cast<Match>().ToArray();
        List<(int Start, int End)> matches = new List<(int Start, int End)>();
        for (int i = 0; i + 1 < tokens.Length; i++)
        {
            if (tokens[i].Value != "module" || tokens[i + 1].Value != module.DisplayName) continue;
            int end = i + 2;
            while (end < tokens.Length && tokens[end].Value != "endmodule") end++;
            if (end < tokens.Length) matches.Add((tokens[i].Index, tokens[end].Index + tokens[end].Length));
        }
        if (matches.Count != 1) return (source, "Module " + module.DisplayName + " was not uniquely found; showing the published RTL file.");
        (int Start, int End) span = matches[0];
        return (source[span.Start..span.End], "Selected module: " + module.DisplayName + " · matched by name; mapping is unqualified.");
    }
    private static readonly Regex Tokens = new(
        """(?<comment>//[^\r\n]*|/\*[\s\S]*?\*/)|(?<string>"(?:\\.|[^"\\])*")|(?<keyword>\b(?:module|endmodule|input|output|inout|wire|logic|reg|assign|always_comb|always_ff|always|parameter|localparam|generate|endgenerate|if|else|begin|end|case|endcase|function|endfunction|task|endtask|posedge|negedge|signed|unsigned|typedef|struct|package|endpackage|interface|endinterface|connect|firrtl\.UInt|hw\.module|hw\.output|sv\.module|sv\.assign)\b)|(?<number>\b(?:\d+'[sS]?[bBoOdDhH][0-9a-fA-F_xXzZ?]+|\d+)\b)""",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static Element Render(string? source, string automationName,
        string? codeFont = null, int codeSize = 13)
    {
        string text = source ?? "Preview unavailable.";
        List<RichTextInline> inlines = new List<RichTextInline>();
        int position = 0;
        foreach (Match match in Tokens.Matches(text))
        {
            if (match.Index > position) inlines.Add(Run(text[position..match.Index]));
            // Lexical emphasis is presentation-only, never a parser or mapping.
            inlines.Add(match.Groups["keyword"].Success || match.Groups["number"].Success
                ? Run(match.Value).FontWeight(Microsoft.UI.Text.FontWeights.Bold)
                : Run(match.Value));
            position = match.Index + match.Length;
        }
        if (position < text.Length) inlines.Add(Run(text[position..]));
        if (inlines.Count == 0) inlines.Add(Run(" "));

        return RichTextBlock([Paragraph(inlines.ToArray()).Margin(0)])
            .FontFamily(codeFont ?? StudioDesignTokens.CodeFont)
            .FontSize(Math.Clamp(codeSize, 12, 24))
            .AutomationName(automationName + " · read-only, decoded text, not a byte-perfect file export");
    }
}
