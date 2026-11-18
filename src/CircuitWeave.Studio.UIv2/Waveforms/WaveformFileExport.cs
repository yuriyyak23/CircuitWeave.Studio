using System.Text;

namespace CircuitWeave.Studio.UIv2.Waveforms;

internal sealed record WaveformExportContext(object? Viewport, string? Signal);

internal static class WaveformFileExport
{
    // The picker selects a destination, not permission to replace an existing file.
    public static void WriteNew(string path, string projectPath, string extension, string text)
    {
        if (!Path.IsPathFullyQualified(path) || !Path.IsPathFullyQualified(projectPath) ||
            extension is not (".csv" or ".svg") ||
            !Path.GetExtension(path).Equals(extension, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Choose an absolute destination with the requested extension.");
        string full = Path.GetFullPath(path);
        string root = Path.GetDirectoryName(Path.GetFullPath(projectPath))!;
        string relative = Path.GetRelativePath(root, full);
        if (!Path.IsPathRooted(relative) && relative != ".." &&
            !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            throw new InvalidDataException("Choose a destination outside the publication.");
        if (new Uri(full).IsUnc)
            throw new InvalidDataException("Choose a local destination.");
        for (DirectoryInfo? directory = new(Path.GetDirectoryName(full)!); directory is not null; directory = directory.Parent)
            if ((directory.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Destination directories cannot contain links or reparse points.");
        using FileStream stream = new(full, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        using StreamWriter writer = new(stream, new UTF8Encoding(false));
        writer.Write(text);
    }
}
