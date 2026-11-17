using CircuitWeave.Studio.RtlSource.External.Lsp;
using System.Text;

namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>Convert explicit picker results to ordered safe paths under a chosen source root.</summary>
public static class SelectedHdlPaths
{
    /// <summary>Read an explicitly selected UTF-8 file containing only one relative HDL path per line.
    /// This is not an HDL filelist parser: flags, comments, expansion and nested lists are refused.</summary>
    public static async Task<IReadOnlyList<string>> FromPlainListAsync(string sourceRoot, string listPath,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string root = ValidateSourceRoot(sourceRoot);
        string list = SafeToolPaths.RequireCanonicalAbsolute(listPath);
        SafeToolPaths.CheckComponentsNoLinks(list, directory: false);
        const int maximumBytes = 64 * 1024;
        await using FileStream stream = new FileStream(list, FileMode.Open, FileAccess.Read, FileShare.Read,
            4096, FileOptions.Asynchronous | FileOptions.SequentialScan);
        if (stream.Length > maximumBytes) throw new InvalidDataException("HDL path list exceeds 64 KiB.");
        byte[] buffer = new byte[maximumBytes + 1];
        int count = 0;
        while (count < buffer.Length)
        {
            int read = await stream.ReadAsync(buffer.AsMemory(count), cancellationToken);
            if (read == 0) break;
            count += read;
        }
        if (count > maximumBytes) throw new InvalidDataException("HDL path list exceeds 64 KiB.");
        string text = new UTF8Encoding(false, true).GetString(buffer, 0, count).TrimStart('\uFEFF');
        string[] paths = text.Split('\n').Select(line => line.TrimEnd('\r'))
            .Where(line => line.Length != 0).ToArray();
        // Validate portable literal relative paths before combining with the root.
        _ = PinnedHdlWorkspace.Create(root, new string('0', 64), "selection",
            paths.Select(path => new HdlPinnedText(path, "", 1)), [], new Dictionary<string, string>());
        cancellationToken.ThrowIfCancellationRequested();
        return FromAbsolutePaths(root, paths.Select(path => Path.Combine(root,
            path.Replace('/', Path.DirectorySeparatorChar))).ToArray());
    }

    public static string ValidateSourceRoot(string sourceRoot)
    {
        string root = SafeToolPaths.RequireCanonicalAbsolute(sourceRoot);
        SafeToolPaths.CheckComponentsNoLinks(root, directory: true);
        return root;
    }

    public static IReadOnlyList<string> FromAbsolutePaths(string sourceRoot, IReadOnlyList<string> selected)
    {
        string root = ValidateSourceRoot(sourceRoot);
        if (selected is null || selected.Count is < 1 or > PinnedHdlWorkspace.MaximumFiles)
            throw new ArgumentException($"Select 1..{PinnedHdlWorkspace.MaximumFiles} HDL files.");
        List<string> relative = new List<string>(selected.Count);
        foreach (string item in selected)
        {
            string path = SafeToolPaths.RequireCanonicalAbsolute(item);
            if (!SafeToolPaths.IsWithin(root, path)) throw new InvalidDataException("A selected file is outside the source root.");
            SafeToolPaths.CheckComponentsNoLinks(path, directory: false);
            relative.Add(Path.GetRelativePath(root, path).Replace('\\', '/'));
        }
        // Reuse the same portable path, extension, collision and count rules as staging.
        _ = PinnedHdlWorkspace.Create(root, new string('0', 64), "selection",
            relative.Select(path => new HdlPinnedText(path, "", 1)), [], new Dictionary<string, string>());
        return Array.AsReadOnly(relative.ToArray());
    }
}
