using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace CircuitWeave.Studio.UIv2.Source;

internal enum SolutionNodeKind { Notice, Solution, Project, Folder, Dependencies, Reference, SourceFile }

internal sealed record SolutionNode(string Label, SolutionNode[] Children, string? Detail = null,
    SolutionNodeKind Kind = SolutionNodeKind.Notice);

internal static class SolutionOutline
{
    private const int MaxFileBytes = 512 * 1024;
    private const int MaxProjectDeclarations = 48;
    private static readonly Regex SolutionProject = new(
        "^Project\\(\"[^\"]+\"\\)\\s*=\\s*\"([^\"]+)\"\\s*,\\s*\"([^\"]+\\.csproj)\"",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    public static SolutionNode Read(string path, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        string scope = Path.GetDirectoryName(path)!;
        int budget = 500;
        SolutionNode Leaf(string label, string? detail = null) => new(label, [], detail);
        bool Take()
        {
            token.ThrowIfCancellationRequested();
            return budget-- > 0;
        }

        string Resolve(string directory, string relative)
        {
            if (Path.IsPathRooted(relative) || relative.IndexOfAny(['*', '?', '$', '@', '%', ':']) >= 0)
                throw new InvalidDataException();
            string full = Path.GetFullPath(relative, directory);
            string local = Path.GetRelativePath(scope, full);
            if (Path.IsPathRooted(local) || local == ".." ||
                local.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                throw new InvalidDataException();
            return full;
        }

        static void CheckPath(string path)
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException();
            for (DirectoryInfo? parent = new(Path.GetDirectoryName(path)!); parent is not null; parent = parent.Parent)
                if ((parent.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException();
        }

        string ReadText(string file)
        {
            CheckPath(file);
            using FileStream stream = File.OpenRead(file);
            if (stream.Length > MaxFileBytes) throw new InvalidDataException();
            using StreamReader reader = new StreamReader(stream);
            char[] data = new char[MaxFileBytes + 1];
            int count = reader.ReadBlock(data, 0, data.Length);
            if (count > MaxFileBytes) throw new InvalidDataException();
            return new string(data, 0, count);
        }

        XElement ReadXml(string file)
        {
            using XmlReader reader = XmlReader.Create(new StringReader(ReadText(file)),
                new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            return XElement.Load(reader);
        }

        SolutionNode[] Files(string directory, int depth)
        {
            if (depth > 6) return [Leaf("Folder depth limit")];
            List<SolutionNode> result = [];
            foreach (FileSystemInfo entry in new DirectoryInfo(directory).EnumerateFileSystemInfos())
            {
                if (!Take()) { result.Add(Leaf("Preview limit reached")); break; }
                if ((entry.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Hidden)) != 0)
                    continue;
                if (entry is DirectoryInfo && entry.Name is not ("bin" or "obj" or ".git" or ".vs"))
                {
                    SolutionNode[] children = Files(entry.FullName, depth + 1);
                    if (children.Length > 0) result.Add(new(entry.Name, children, Kind: SolutionNodeKind.Folder));
                }
                else if (entry.Extension.Equals(".cs", StringComparison.OrdinalIgnoreCase))
                    result.Add(new(entry.Name, [], entry.FullName, SolutionNodeKind.SourceFile));
            }
            return result.OrderByDescending(n => n.Children.Length > 0)
                .ThenBy(n => n.Label, StringComparer.OrdinalIgnoreCase).ToArray();
        }

        SolutionNode Project(string directory, string relative)
        {
            string label = Path.GetFileNameWithoutExtension(relative);
            try
            {
                string file = Resolve(directory, relative);
                if (!Path.GetExtension(file).Equals(".csproj", StringComparison.OrdinalIgnoreCase))
                    return Leaf(label, "Unsupported project type");
                XElement xml = ReadXml(file);
                if (xml.Name.LocalName != "Project")
                    return Leaf(label + " · unavailable", "Unsupported project XML root");
                SolutionNode[] dependencies = xml.Descendants().Where(e =>
                    e.Name.LocalName is "ProjectReference" or "PackageReference" or "Reference")
                    .TakeWhile(_ => Take()).Select(e => new SolutionNode(
                        (string?)e.Attribute("Include") ?? (string?)e.Attribute("Update") ?? e.Name.LocalName,
                        [], e.Name.LocalName, SolutionNodeKind.Reference)).ToArray();
                string projectDir = Path.GetDirectoryName(file)!;
                return new(label, [new("Declared dependencies", dependencies, Kind: SolutionNodeKind.Dependencies),
                    new("C# files on disk", Files(projectDir, 0), Kind: SolutionNodeKind.Folder),
                    Leaf("Declared preview only · MSBuild not evaluated",
                        "Project graph, configuration/TFM, Compile inputs and generated sources are not established by this preview.")],
                    file, SolutionNodeKind.Project);
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or
                XmlException or ArgumentException or NotSupportedException)
            {
                return Leaf(label + " · unavailable", "Missing, unsupported or outside the selected scope");
            }
        }

        static string CanonicalDeclarationPath(string directory, string relative)
        {
            try { return Path.GetFullPath(relative, directory); }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
                // Keep malformed declarations distinct unless their raw spelling matches.
                return relative;
            }
        }

        try
        {
            string name = Path.GetFileName(path);
            string extension = Path.GetExtension(path);
            if (extension.Equals(".csproj", StringComparison.OrdinalIgnoreCase))
                return Project(scope, name);
            IEnumerable<string> projects;
            if (extension.Equals(".slnx", StringComparison.OrdinalIgnoreCase))
            {
                XElement xml = ReadXml(path);
                if (xml.Name != "Solution")
                    return Leaf(name + " · unavailable", "Unsupported solution XML root");
                projects = xml.Descendants("Project").Select(e => (string?)e.Attribute("Path")).OfType<string>();
            }
            else if (extension.Equals(".sln", StringComparison.OrdinalIgnoreCase))
                projects = ReadText(path).Split('\n').Select(line => SolutionProject.Match(line.TrimStart()))
                    .Where(m => m.Success).Select(m => m.Groups[2].Value);
            else
                return Leaf(name + " · unavailable", "Unsupported solution or project type");
            // Keep duplicate declarations visible. Silently collapsing them makes
            // a malformed/ambiguous solution look like a clean project inventory.
            string[] declarations = projects.Take(MaxProjectDeclarations + 1).ToArray();
            token.ThrowIfCancellationRequested();
            // The omitted tail may contain aliases of any earlier project.
            // Never open a prefix whose duplicate status cannot be established.
            if (declarations.Length > MaxProjectDeclarations)
                return new(name, [Leaf("Preview limit reached",
                    "More than 48 C# project declarations; duplicate status is incomplete. No project preview opened.")],
                    path, SolutionNodeKind.Solution);
            HashSet<string> duplicatePaths = declarations
                .GroupBy(p => CanonicalDeclarationPath(scope, p), StringComparer.OrdinalIgnoreCase)
                .Where(group => group.Count() > 1)
                .Select(group => group.Key)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            List<SolutionNode> nodes = declarations.Select(p => duplicatePaths.Contains(CanonicalDeclarationPath(scope, p))
                ? Leaf(Path.GetFileNameWithoutExtension(p) + " · duplicate reference",
                    "The solution declares this project path more than once; project preview is ambiguous.")
                : Project(scope, p)).ToList();
            if (budget <= 0) nodes.Add(Leaf("Preview limit reached"));
            if (nodes.Count == 0) nodes.Add(Leaf("No C# projects declared"));
            return new(name, nodes.ToArray(), path, SolutionNodeKind.Solution);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or
            XmlException or ArgumentException or NotSupportedException)
        {
            return Leaf(Path.GetFileName(path) + " · unavailable", "Cannot read solution within preview limits");
        }
    }
}
