using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Integration;

/// <summary>Bounded source excerpt from already verified snapshot bytes, never a live file read.</summary>
public static class CapturedNodeSource
{
    public static string? Excerpt(StudioWorkspaceSession workspace, StudioSourceLocation origin)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentNullException.ThrowIfNull(origin);
        StudioBridgeProvenance? bridge = workspace.BridgeProvenance;
        StudioSourceInventory? inventory = workspace.SourceInventory;
        if (inventory?.CapturedSourceFiles is null || workspace.CapturedSourceTexts is null || origin.Symbol is null ||
            inventory.SourceCaptureSha256 is null || Path.IsPathRooted(origin.RelativePath) || origin.RelativePath.Contains(':') ||
            origin.RelativePath.Replace('\\', '/').Split('/').Any(part => part is "" or "." or "..") ||
            workspace.SourceMap?.Mappings.Any(m => m.Source == origin) != true)
            return null;
        if (bridge is not null && (bridge.SourceKind != "capturedWorkingTree" || origin.Commit != bridge.BaseCommit ||
            origin.RelativePath != bridge.SourcePath || inventory.SourceCaptureSha256 != bridge.SourceCaptureSha256)) return null;
        string suffix = "/" + origin.RelativePath.Replace('\\', '/');
        StudioCapturedSourceFile[] files = inventory.CapturedSourceFiles.Where(f => f.Path.Replace('\\', '/').EndsWith(suffix, StringComparison.OrdinalIgnoreCase) &&
            (bridge is null || string.Equals(f.Sha256, bridge.OriginalSourceSha256, StringComparison.OrdinalIgnoreCase))).ToArray();
        if (files.Length != 1 || !workspace.CapturedSourceTexts.TryGetValue(files[0].Path, out string? text)) return null;
        StudioSourceInventoryMemberLocation[] members = inventory.Symbols.SelectMany(s => s.Members ?? Array.Empty<StudioSourceInventoryMember>())
            .Where(m => m.Id.StartsWith("M:" + origin.Symbol + "(", StringComparison.Ordinal))
            .SelectMany(m => m.Locations).Where(l => string.Equals(l.File, files[0].Path, StringComparison.OrdinalIgnoreCase) &&
                (origin.Line is null || origin.Line == l.Line)).ToArray();
        if (members.Length != 1) return null;
        string[] lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        int line = members[0].Line;
        if (line < 1 || line > lines.Length) return null;
        // Older coordinate-bearing snapshots pointed at the declaration's first
        // token; newer snapshots point at the method identifier itself.
        string sourceLine = lines[line - 1];
        int firstTokenColumn = sourceLine.Length - sourceLine.TrimStart().Length + 1;
        if (origin.Column is int mappedColumn && mappedColumn != members[0].Column && mappedColumn != firstTokenColumn) return null;
        int start = Math.Max(0, line - 6);
        string excerpt = string.Join("\n", lines.Skip(start).Take(11).Select((value, i) => (start + i + 1) + ": " + value));
        return files[0].Path + ":" + line + (bridge is null ? " · captured snapshot bytes; source association unverified\n" : " · captured snapshot bytes\n") +
            (excerpt.Length <= 5000 ? excerpt : excerpt[..5000] + "\n[preview truncated]");
    }
}
