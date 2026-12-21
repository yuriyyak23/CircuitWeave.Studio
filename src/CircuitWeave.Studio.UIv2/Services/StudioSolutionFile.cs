using System.Text.Json;
using System.Text.Json.Serialization;
using CircuitWeave.Studio.UIv2.Navigation;

namespace CircuitWeave.Studio.UIv2.Services;

internal sealed record StudioSolutionFile(string Schema, string Publication, string[] CSharpInputs, string[] Tabs, string ActiveTab)
{
    public const string Extension = ".cwsolution";
    public const string ProjectExtension = ".cwproject";
    public static bool HasSolutionExtension(string path) =>
        Path.GetExtension(path).ToLowerInvariant() is Extension or ProjectExtension;
    private const string Version = "cwstudio.solution/v1";
    private const int MaxBytes = 256 * 1024;
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        MaxDepth = 8,
        WriteIndented = true
    };

    public static StudioSolutionFile Create(string publication, IEnumerable<string> inputs,
        DocumentWorkspace docs) =>
        new(Version, publication, inputs.ToArray(), docs.Tabs.Select(t => t.ToString()).ToArray(), docs.Active.ToString());

    public static StudioSolutionFile Read(string file)
    {
        LocalPath(file);
        CheckLinks(file);
        using FileStream stream = File.OpenRead(file);
        if (stream.Length > MaxBytes) throw new InvalidDataException("Studio solution is too large.");
        byte[] buffer = new byte[(int)stream.Length];
        stream.ReadExactly(buffer);
        StudioSolutionFile solution = JsonSerializer.Deserialize<StudioSolutionFile>(buffer, Json)
            ?? throw new InvalidDataException("Empty Studio solution.");
        return solution.Resolve(file);
    }

    private StudioSolutionFile Resolve(string file)
    {
        if (Schema != Version || CSharpInputs is not { Length: <= 32 } ||
            Tabs is not { Length: > 0 and <= 32 } || !Tabs.All(IsView) ||
            Tabs.Distinct(StringComparer.Ordinal).Count() != Tabs.Length ||
            !Tabs.Contains(ActiveTab, StringComparer.Ordinal))
            throw new InvalidDataException("Unsupported Studio solution version or state.");
        string folder = Path.GetDirectoryName(file)!;
        string ResolvePath(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Length > 4096 ||
                (Path.IsPathRooted(value) && !Path.IsPathFullyQualified(value)))
                throw new InvalidDataException("Invalid solution path.");
            return LocalPath(Path.GetFullPath(value, folder));
        }

        string publication = ResolvePath(Publication);
        if (!Path.GetFileName(publication).Equals("studio.project.json", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Solution must reference studio.project.json.");
        string[] inputs = CSharpInputs.Select(ResolvePath).ToArray();
        if (inputs.Distinct(StringComparer.OrdinalIgnoreCase).Count() != inputs.Length ||
            inputs.Any(p => Path.GetExtension(p).ToLowerInvariant() is not (".sln" or ".slnx" or ".csproj")))
            throw new InvalidDataException("Invalid or duplicate C# solution input.");
        return this with { Publication = publication, CSharpInputs = inputs };
    }

    public DocumentWorkspace RestoreTabs(DocumentWorkspace docs)
    {
        foreach (string tab in Tabs) docs = docs.Open(Enum.Parse<WorkbenchView>(tab));
        return docs.Activate(Enum.Parse<WorkbenchView>(ActiveTab));
    }

    public void Write(string file)
    {
        LocalPath(file);
        if (!HasSolutionExtension(file))
            throw new InvalidDataException("Choose a .cwsolution or .cwproject file.");
        StudioSolutionFile solution = Resolve(file);
        bool replace = File.Exists(file);
        if (replace) _ = Read(file);
        string folder = Path.GetDirectoryName(file)!;
        CheckLinks(folder);
        string Relative(string value)
        {
            string path = Path.GetRelativePath(folder, value);
            return Path.IsPathRooted(path) ? value : path.Replace('\\', '/');
        }
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(solution with
        {
            Publication = Relative(solution.Publication),
            CSharpInputs = solution.CSharpInputs.Select(Relative).ToArray()
        }, Json);
        if (bytes.Length > MaxBytes) throw new InvalidDataException("Studio solution is too large.");
        string temporary = Path.Combine(folder, "." + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (FileStream stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write))
            {
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temporary, file, overwrite: replace);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    private static bool IsView(string value) =>
        Enum.TryParse<WorkbenchView>(value, out WorkbenchView view) && view.ToString() == value && Enum.IsDefined(view);

    private static string LocalPath(string path)
    {
        if (!Path.IsPathFullyQualified(path) || path.Length < 3 ||
            path[1] != ':' || !char.IsAsciiLetter(path[0]) ||
            path.AsSpan(2).Contains(':'))
            throw new InvalidDataException("Choose a local drive path.");
        return path;
    }

    private static void CheckLinks(string path)
    {
        for (string? current = path; current is not null; current = Path.GetDirectoryName(current))
            if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Linked solution paths are unsupported.");
    }
}
