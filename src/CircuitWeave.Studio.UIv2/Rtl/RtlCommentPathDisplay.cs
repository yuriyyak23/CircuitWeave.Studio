using System.Text;

namespace CircuitWeave.Studio.UIv2.Rtl;

/// <summary>Display-only abbreviation of long absolute paths inside lexical comments.
/// The accepted text, navigation, search and page copy are never changed.</summary>
internal static class RtlCommentPathDisplay
{
    internal static string CompactComment(string comment)
    {
        StringBuilder output = new System.Text.StringBuilder(comment.Length);
        int start = 0;
        while (start < comment.Length)
        {
            if (char.IsWhiteSpace(comment[start])) { output.Append(comment[start++]); continue; }
            int end = start + 1;
            while (end < comment.Length && !char.IsWhiteSpace(comment[end])) end++;
            string token = comment[start..end];
            bool windows = token.Length > 3 && char.IsAsciiLetter(token[0]) && token[1] == ':' &&
                token[2] is '\\' or '/';
            bool unix = token.StartsWith('/') && !token.StartsWith("//", StringComparison.Ordinal) &&
                token.Count(c => c == '/') >= 2;
            int separator = token.LastIndexOfAny(['/', '\\']);
            if ((windows || unix) && token.Length > 64 && separator >= 0 && separator < token.Length - 1)
                output.Append("[path omitted]/").Append(token[(separator + 1)..]);
            else output.Append(token);
            start = end;
        }
        return output.ToString();
    }

    internal static IReadOnlyList<RtlSyntaxRun> CompactRuns(IReadOnlyList<RtlSyntaxRun> runs) =>
        runs.Select(run => run.Kind == RtlSyntaxKind.Comment
            ? run with { Text = CompactComment(run.Text) } : run).ToArray();
}
