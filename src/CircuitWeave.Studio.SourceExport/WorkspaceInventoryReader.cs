using System.Collections.Immutable;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace CircuitWeave.Studio.SourceExport;

public sealed record InventoryProject(string Path, ImmutableArray<string> SourceFiles);
public sealed record InventoryIssue(string Code, string ReferringProject, string OriginalReference,
    string ResolvedPath, string Message);
public sealed record WorkspaceInventory(ImmutableArray<InventoryProject> Projects, ImmutableArray<InventoryIssue> Issues);

/// <summary>Bounded, passive project/file discovery. This is not evaluated MSBuild or a compilation input inventory.</summary>
public static class WorkspaceInventoryReader
{
    private static readonly StringComparer Paths = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
    private const int MaxProjects = 512, MaxEntries = 100000, MaxXmlBytes = 1024 * 1024;

    public static WorkspaceInventory Discover(string inputPath, WorkspaceScope scope, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(scope);
        string entry = Path.GetFullPath(inputPath);
        List<InventoryIssue> issues = new List<InventoryIssue>();
        List<InventoryProject> projects = new List<InventoryProject>();
        Queue<string> queue = new Queue<string>();
        HashSet<string> visited = new HashSet<string>(Paths);
        int entries = 0;

        void Issue(string code, string referring, string original, string resolved, string message) =>
            issues.Add(new(code, referring, original, resolved, message));
        bool Guard(string path, string referring, string original)
        {
            if (!scope.Contains(path))
            {
                Issue("CWSE1001", referring, original, path, "Outside approved read roots. Choose a common workspace root or explicitly approve the containing directory.");
                return false;
            }
            try
            {
                for (string? p = path; p is not null; p = Path.GetDirectoryName(p))
                    if ((File.GetAttributes(p) & FileAttributes.ReparsePoint) != 0)
                        throw new InvalidDataException("Linked paths are not supported: " + p);
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                Issue("CWSE1002", referring, original, path, ex.Message);
                return false;
            }
        }
        void AddReference(string referring, string relative)
        {
            if (string.IsNullOrWhiteSpace(relative) || Path.IsPathRooted(relative) || relative.IndexOfAny(['*', '?', '$', '@', '%', ':']) >= 0)
            {
                Issue("CWSE2001", referring, relative, "", "Reference is nonliteral or rooted and cannot be evaluated passively.");
                return;
            }
            try
            {
                string path = Path.GetFullPath(relative.Replace('\\', Path.DirectorySeparatorChar), Path.GetDirectoryName(referring)!);
                if (Guard(path, referring, relative)) queue.Enqueue(path);
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            { Issue("CWSE2001", referring, relative, "", ex.Message); }
        }
        string ReadText(string path)
        {
            using FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (stream.Length > MaxXmlBytes) throw new InvalidDataException("Project or solution exceeds the inventory size budget.");
            using StreamReader reader = new StreamReader(stream, new UTF8Encoding(false, true), true);
            return reader.ReadToEnd();
        }
        XElement ReadXml(string path)
        {
            using XmlReader reader = XmlReader.Create(new StringReader(ReadText(path)), new XmlReaderSettings
            { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = MaxXmlBytes });
            return XElement.Load(reader);
        }
        if (!Guard(entry, entry, inputPath)) return new([], issues.ToImmutableArray());
        try
        {
            switch (Path.GetExtension(entry).ToLowerInvariant())
            {
                case ".csproj": queue.Enqueue(entry); break;
                case ".slnx":
                    foreach (XElement? node in ReadXml(entry).Descendants().Where(x => x.Name.LocalName == "Project"))
                        if ((string?)node.Attribute("Path") is { } path && path.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)) AddReference(entry, path);
                    break;
                case ".sln":
                    foreach (string line in ReadText(entry).Split('\n'))
                    {
                        Match match = Regex.Match(line, "^Project\\(\"[^\"]+\"\\)\\s*=\\s*\"[^\"]+\"\\s*,\\s*\"([^\"]+\\.csproj)\"", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
                        if (match.Success) AddReference(entry, match.Groups[1].Value);
                    }
                    break;
                default: Issue("CWSE2001", entry, inputPath, entry, "Select a .sln, .slnx or .csproj file."); break;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or XmlException or DecoderFallbackException)
        { Issue("CWSE2002", entry, inputPath, entry, ex.Message); }
        while (queue.TryDequeue(out string? project))
        {
            token.ThrowIfCancellationRequested();
            if (!visited.Add(project)) continue;
            if (visited.Count > MaxProjects) { Issue("CWSE2003", project, "", project, "Project inventory budget exceeded."); break; }
            if (!Guard(project, project, project)) continue;
            try
            {
                XElement xml = ReadXml(project);
                if (xml.Name.LocalName != "Project") throw new InvalidDataException("Invalid project XML.");
                foreach (XElement? reference in xml.Descendants().Where(x => x.Name.LocalName == "ProjectReference"))
                {
                    if (reference.AncestorsAndSelf().Any(x => x.Attribute("Condition") is not null))
                        Issue("CWSE2004", project, (string?)reference.Attribute("Include") ?? "", "", "Conditional reference not evaluated; shown as advisory.");
                    AddReference(project, (string?)reference.Attribute("Include") ?? "");
                }
                List<string> sources = new List<string>();
                Stack<string> directories = new Stack<string>();
                directories.Push(Path.GetDirectoryName(project)!);
                while (directories.TryPop(out string? directory))
                {
                    token.ThrowIfCancellationRequested();
                    if (!Guard(directory, project, directory)) continue;
                    foreach (string child in Directory.EnumerateFileSystemEntries(directory))
                    {
                        token.ThrowIfCancellationRequested();
                        if (++entries > MaxEntries) throw new InvalidDataException("Directory inventory budget exceeded.");
                        FileAttributes attr = File.GetAttributes(child);
                        if ((attr & FileAttributes.ReparsePoint) != 0)
                        { Issue("CWSE1002", project, child, child, "Linked inventory entry was skipped."); continue; }
                        if ((attr & FileAttributes.Directory) != 0)
                        {
                            string name = Path.GetFileName(child);
                            if (new[] { "bin", "obj", ".git", ".vs" }.Contains(name, Paths)) continue;
                            if (!Guard(child, project, child)) continue;
                            if (Directory.EnumerateFiles(child, "*.csproj", SearchOption.TopDirectoryOnly).Any()) continue;
                            directories.Push(child);
                        }
                        else if (Paths.Equals(Path.GetExtension(child), ".cs")) sources.Add(child);
                    }
                }
                projects.Add(new(project, sources.OrderBy(x => x, StringComparer.Ordinal).ToImmutableArray()));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or XmlException or DecoderFallbackException)
            { Issue("CWSE2002", project, project, project, ex.Message); }
        }
        return new(projects.OrderBy(p => p.Path, StringComparer.Ordinal).ToImmutableArray(), issues.Distinct().ToImmutableArray());
    }
}

/// <summary>Maps selected physical files in their project context to top-level draft roots.</summary>
public static class SourceSelection
{
    public static ImmutableArray<string> GetTypeIdsForFiles(SourceSnapshot snapshot,
        IEnumerable<(string ProjectPath, string SourcePath)> files)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(files);
        StringComparer paths = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        Dictionary<string, HashSet<string>> selected = new Dictionary<string, HashSet<string>>(paths);
        foreach ((string? project, string? source) in files)
        {
            string projectPath = Path.GetFullPath(project);
            if (!selected.TryGetValue(projectPath, out HashSet<string>? sources))
                selected.Add(projectPath, sources = new HashSet<string>(paths));
            sources.Add(Path.GetFullPath(source));
        }
        return snapshot.Units.Where(u => selected.TryGetValue(u.Project, out HashSet<string>? sources) && sources.Contains(u.Input.Path))
            .SelectMany(u => u.Declarations).Select(d => d.Id).Distinct(StringComparer.Ordinal)
            .OrderBy(x => x, StringComparer.Ordinal).ToImmutableArray();
    }
}
