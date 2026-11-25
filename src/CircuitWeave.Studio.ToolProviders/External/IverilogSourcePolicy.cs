// SPDX-License-Identifier: GPL-3.0-only
namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>Rejects source constructs that can make compile-only Icarus read files outside its staged tree.</summary>
public static class IverilogSourcePolicy
{
    public const string IncludeBlockedReason =
        "Blocked: Icarus compile-only refuses active `include directives until the complete include closure is admitted and isolated.";

    public static bool HasActiveIncludeDirective(string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return HasActiveIncludeDirective(source.AsSpan());
    }

    private static bool HasActiveIncludeDirective(ReadOnlySpan<char> source)
    {
        const int Normal = 0, LineComment = 1, BlockComment = 2, String = 3;
        int state = Normal;
        for (int index = 0; index < source.Length; index++)
        {
            char current = source[index];
            if (state == LineComment)
            {
                if (current is '\r' or '\n') state = Normal;
                continue;
            }
            if (state == BlockComment)
            {
                if (current == '*' && index + 1 < source.Length && source[index + 1] == '/')
                {
                    index++;
                    state = Normal;
                }
                continue;
            }
            if (state == String)
            {
                if (current == '\\' && index + 1 < source.Length) index++;
                else if (current == '"') state = Normal;
                continue;
            }

            if (current == '/' && index + 1 < source.Length && source[index + 1] == '/')
            {
                index++;
                state = LineComment;
            }
            else if (current == '/' && index + 1 < source.Length && source[index + 1] == '*')
            {
                index++;
                state = BlockComment;
            }
            else if (current == '"') state = String;
            else if (current == '`')
            {
                int tokenStart = index + 1;
                int tokenEnd = tokenStart;
                while (tokenEnd < source.Length &&
                    (char.IsAsciiLetterOrDigit(source[tokenEnd]) || source[tokenEnd] == '_'))
                    tokenEnd++;
                if (source[tokenStart..tokenEnd].Equals("include", StringComparison.OrdinalIgnoreCase))
                    return true;
                index = tokenEnd - 1;
            }
        }
        return false;
    }
}
