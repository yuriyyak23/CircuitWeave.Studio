// SPDX-License-Identifier: GPL-3.0-only
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;

namespace CircuitWeave.Studio.WinUI.Components;

/// <summary>
/// Bounded handoff to the already-existing UX05 in-memory code viewer.
/// Only the unique captured source file already admitted by CapturedNodeSource
/// can be shown. Never reads a live pathname or guesses from a matching name.
/// </summary>
internal static class TraceabilitySourceDocument
{
    public static CodeArtifact? Resolve(StudioWorkspaceSession workspace,
        StudioSourceLocation source, out string reason)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentNullException.ThrowIfNull(source);
        reason = "NotAvailable: captured source and exact location were not admitted.";
        if (source.Line is not > 0 || source.Column is not > 0 ||
            CapturedNodeSource.Excerpt(workspace, source) is null ||
            workspace.SourceInventory?.CapturedSourceFiles is not { } files ||
            workspace.CapturedSourceTexts is not { } captured)
            return null;

        // Match only the same unique safe path already admitted by the source
        // excerpt resolver. Case aliases and duplicate captures are not selectable.
        string suffix = "/" + source.RelativePath.Replace('\\', '/');
        StudioCapturedSourceFile[] matches = files.Where(f => f.Path.Replace('\\', '/')
            .EndsWith(suffix, StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
        if (matches.Length != 1 ||
            !captured.TryGetValue(matches[0].Path, out string? text) ||
            string.IsNullOrEmpty(matches[0].Sha256) ||
            matches[0].Sha256.Length != 64 ||
            !matches[0].Sha256.All(char.IsAsciiHexDigit))
            return null;

        CodeDocumentModel preview = CodeDocumentModel.Create(text);
        if (source.Line > preview.Lines.Count)
        {
            reason = "NotAvailable: published line lies beyond the bounded decoded preview. " +
                "Use the accepted 11-line source excerpt; no live file is opened.";
            return null;
        }

        reason = "Captured source file and accepted location, decoded text only; UNQUALIFIED.";
        return new CodeArtifact("trace-origin:" + matches[0].Sha256 + ":" + matches[0].Path,
            "C#", "Captured origin · " + source.RelativePath,
            matches[0].Path, matches[0].Sha256, matches[0].Length,
            false, text, null,
            "Accepted in-memory captured source; SHA from producer inventory, NOT independently attested");
    }
}
