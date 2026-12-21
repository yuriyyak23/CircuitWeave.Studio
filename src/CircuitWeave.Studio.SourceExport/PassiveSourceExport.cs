using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace CircuitWeave.Studio.SourceExport;

public sealed record SourceType(string Id, string Project, string Name, string Kind,
    ImmutableArray<string> Locations);
public sealed record Dependency(string From, string To);
public sealed record ExportFile(string Project, string Source, string Target, string SourceSha256,
    string ExportSha256, int Bytes, bool Extracted, string Encoding);
public sealed record ExportPreview(ImmutableArray<string> Roots, ImmutableArray<string> Required,
    ImmutableArray<Dependency> Edges, ImmutableArray<ExportFile> Files);
public sealed record Intel8080DraftInput(string Name, string Project, string Source, string ExportSha256, int Bytes);
public sealed record Intel8080DraftPreflight(bool Eligible, string Reason, string? DraftManifestSha256,
    ImmutableArray<Intel8080DraftInput> Inputs);
public sealed class SourceSnapshot
{
    internal SourceSnapshot(WorkspaceScope scope, ImmutableArray<Input> inputs,
        ImmutableArray<Unit> units, ImmutableArray<SourceType> types,
        ImmutableArray<Dependency> edges, ImmutableArray<string> diagnostics)
    { Scope = scope; Root = scope.WorkspaceRoot; Inputs = inputs; Units = units; Types = types; Edges = edges; Diagnostics = diagnostics; }
    public string Root { get; }
    public WorkspaceScope Scope { get; }
    public ImmutableArray<SourceType> Types { get; }
    public ImmutableArray<Dependency> Edges { get; }
    public ImmutableArray<string> Diagnostics { get; }
    internal ImmutableArray<Input> Inputs { get; }
    internal ImmutableArray<Unit> Units { get; }
}
internal sealed record Input(string Path, string Digest, ImmutableArray<byte> Bytes);
internal sealed record Declaration(string Id, MemberDeclarationSyntax Node);
internal sealed record Unit(Input Input, string Project, SyntaxTree Tree,
    ImmutableArray<Declaration> Declarations);
internal sealed record Project(string Path, string Name, string[] References, SyntaxTree[] Trees);
public sealed class ExportPlan
{
    internal ExportPlan(SourceSnapshot snapshot, ExportPreview preview, ImmutableArray<ImmutableArray<byte>> contents)
    { Snapshot = snapshot; Preview = preview; Contents = contents; }
    internal SourceSnapshot Snapshot { get; }
    internal ImmutableArray<ImmutableArray<byte>> Contents { get; }
    public ExportPreview Preview { get; }
}

/// <summary>Bounded passive inventory and local draft export; never a Csc input capture or Core admission.</summary>
public static class PassiveSourceExport
{
    private const int MaxFile = 1024 * 1024, MaxInputs = 1024, MaxTotal = 32 * 1024 * 1024;
    private static readonly StringComparer Paths = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes));
    private static string Relative(string root, string path) => Path.GetRelativePath(root, path).Replace('\\', '/');
    private static bool Within(string root, string path) =>
        Paths.Equals(root, path) || path.StartsWith(Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar,
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    private static bool Overlap(string a, string b) => Within(a, b) || Within(b, a);
    private static void CheckPath(string path)
    {
        for (string? p = path; p is not null; p = Path.GetDirectoryName(p))
        {
            if ((File.GetAttributes(p) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Linked path refused: " + p);
        }
    }
    private static string Resolve(WorkspaceScope scope, string referringProject, string parent, string relative)
    {
        if (Path.IsPathRooted(relative) || relative.IndexOfAny(['*', '?', '$', '@', '%', ':']) >= 0)
            throw new InvalidDataException("Nonliteral or rooted reference.");
        string path = Path.GetFullPath(relative.Replace('\\', Path.DirectorySeparatorChar), parent);
        if (!scope.Contains(path)) throw new WorkspaceScopeException(referringProject, relative, path, scope.ApprovedRoots);
        return path;
    }
    private static Input Read(string path, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        CheckPath(path);
        using FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length > MaxFile) throw new InvalidDataException("Input exceeds 1 MiB: " + path);
        byte[] data = new byte[(int)stream.Length];
        stream.ReadExactly(data);
        if (stream.ReadByte() != -1) throw new IOException("Input changed during read.");
        return new(path, Hash(data), ImmutableArray.CreateRange(data));
    }
    private static string Decode(Input input)
    {
        ReadOnlySpan<byte> bytes = input.Bytes.AsSpan();
        if (bytes.StartsWith(new byte[] { 0xef, 0xbb, 0xbf })) bytes = bytes[3..];
        return Utf8.GetString(bytes);
    }
    private static XElement Xml(Input input)
    {
        using XmlReader reader = XmlReader.Create(new StringReader(Decode(input)), new XmlReaderSettings
        { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = MaxFile });
        return XElement.Load(reader);
    }
    private static IEnumerable<string> SourceFiles(string directory, CancellationToken token)
    {
        Stack<string> pending = new Stack<string>();
        pending.Push(directory);
        int entries = 0;
        while (pending.TryPop(out string? current))
        {
            token.ThrowIfCancellationRequested();
            CheckPath(current);
            foreach (string entry in Directory.EnumerateFileSystemEntries(current))
            {
                token.ThrowIfCancellationRequested();
                if (++entries > 20000) throw new InvalidDataException("Directory inventory budget exceeded.");
                FileAttributes attr = File.GetAttributes(entry);
                if ((attr & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException("Linked inventory entry refused: " + entry);
                if ((attr & FileAttributes.Directory) != 0)
                {
                    string name = Path.GetFileName(entry);
                    if (new[] { "bin", "obj", ".git", ".vs" }.Contains(name, Paths)) continue;
                    // Nested projects own their default items; never silently absorb their sources.
                    if (Directory.EnumerateFiles(entry, "*.csproj", SearchOption.TopDirectoryOnly).Any()) continue;
                    pending.Push(entry);
                }
                else if (Paths.Equals(Path.GetExtension(entry), ".cs")) yield return entry;
            }
        }
    }
    private static string Id(INamedTypeSymbol type)
    {
        type = type.OriginalDefinition;
        while (type.ContainingType is { } parent) type = parent;
        return type.ContainingAssembly.Identity.Name + "::" +
            type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
    }
    private static IEnumerable<MemberDeclarationSyntax> TopTypes(CompilationUnitSyntax root) =>
        root.DescendantNodes().OfType<MemberDeclarationSyntax>()
            .Where(n => (n is BaseTypeDeclarationSyntax or DelegateDeclarationSyntax) &&
                !n.Ancestors().Any(a => a is BaseTypeDeclarationSyntax));

    public static SourceSnapshot Scan(string inputPath, CancellationToken token = default)
        => Scan(inputPath, new WorkspaceScope(Path.GetDirectoryName(Path.GetFullPath(inputPath))!), token);

    public static SourceSnapshot Scan(string inputPath, WorkspaceScope scope, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(scope);
        string full = Path.GetFullPath(inputPath);
        string root = scope.WorkspaceRoot;
        string entryDirectory = Path.GetDirectoryName(full)!;
        if (!scope.Contains(full)) throw new WorkspaceScopeException(full, inputPath, full, scope.ApprovedRoots);
        Dictionary<string, Input> inputs = new Dictionary<string, Input>(Paths);
        int total = 0;
        Input Capture(string path)
        {
            if (inputs.TryGetValue(path, out Input? existing)) return existing;
            if (!scope.Contains(path)) throw new WorkspaceScopeException(full, path, path, scope.ApprovedRoots);
            if (inputs.Count >= MaxInputs) throw new InvalidDataException("Input budget exceeded.");
            Input input = Read(path, token);
            total = checked(total + input.Bytes.Length);
            if (total > MaxTotal) throw new InvalidDataException("Input byte budget exceeded.");
            inputs.Add(path, input);
            return input;
        }
        List<string> diagnostics = new List<string> {
            "Incomplete: passive inventory; MSBuild conditions, imports, Compile items, TFM, defines, generated sources and target references are not evaluated.",
            "Draft only: host framework metadata and latest Roslyn parse options are advisory, not the project's Csc profile.",
            "CompilerNotRun / CompilerHandoffBlocked: no producer-owned capture or binding qualification." };
        Queue<string> queue = new Queue<string>();
        string ext = Path.GetExtension(full).ToLowerInvariant();
        if (ext == ".csproj") queue.Enqueue(full);
        else if (ext == ".slnx")
        {
            foreach (XElement? node in Xml(Capture(full)).Descendants().Where(e => e.Name.LocalName == "Project"))
            {
                string? path = (string?)node.Attribute("Path");
                if (path is not null && path.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))
                    queue.Enqueue(Resolve(scope, full, entryDirectory, path));
            }
        }
        else if (ext == ".sln")
        {
            foreach (string line in Decode(Capture(full)).Split('\n'))
            {
                Match m = Regex.Match(line, "^Project\\(\"[^\"]+\"\\)\\s*=\\s*\"[^\"]+\"\\s*,\\s*\"([^\"]+\\.csproj)\"",
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
                if (m.Success) queue.Enqueue(Resolve(scope, full, entryDirectory, m.Groups[1].Value));
            }
        }
        else throw new InvalidDataException("Select .sln, .slnx or .csproj.");
        Dictionary<string, Project> projects = new Dictionary<string, Project>(Paths);
        HashSet<string> names = new HashSet<string>(Paths);
        Dictionary<SyntaxTree, Input> syntaxInputs = new Dictionary<SyntaxTree, Input>();
        while (queue.TryDequeue(out string? path))
        {
            token.ThrowIfCancellationRequested();
            if (projects.ContainsKey(path)) continue;
            if (projects.Count >= 32) throw new InvalidDataException("Project budget exceeded.");
            XElement xml = Xml(Capture(path));
            if (xml.Name.LocalName != "Project") throw new InvalidDataException("Invalid project XML.");
            string directory = Path.GetDirectoryName(path)!;
            string name = Path.GetFileNameWithoutExtension(path);
            XElement[] assemblyNames = xml.Descendants().Where(e => e.Name.LocalName == "AssemblyName").ToArray();
            if (assemblyNames.Length > 0)
                diagnostics.Add(Relative(root, path) + ": explicit AssemblyName not evaluated; using provisional project name.");
            if (!names.Add(name)) throw new InvalidDataException("Ambiguous provisional assembly names.");
            string[] references = xml.Descendants().Where(e => e.Name.LocalName == "ProjectReference")
                .Select(e => Resolve(scope, path, directory, (string?)e.Attribute("Include") ??
                    throw new InvalidDataException("Missing ProjectReference Include."))).Distinct(Paths).ToArray();
            foreach (string reference in references) queue.Enqueue(reference);
            List<SyntaxTree> trees = new List<SyntaxTree>();
            foreach (string source in SourceFiles(directory, token).Order(StringComparer.Ordinal))
            {
                Input bytes = Capture(source);
                SyntaxTree tree = CSharpSyntaxTree.ParseText(Decode(bytes), new CSharpParseOptions(LanguageVersion.Latest),
                    path: Relative(root, source), cancellationToken: token);
                trees.Add(tree);
                syntaxInputs.Add(tree, bytes);
            }
            projects.Add(path, new(path, name, references, trees.ToArray()));
        }
        if (projects.Count == 0) throw new InvalidDataException("No C# projects discovered.");
        PortableExecutableReference[] platform = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Where(p => Path.GetFileName(p).StartsWith("System.", StringComparison.Ordinal) ||
                Path.GetFileName(p) is "mscorlib.dll" or "netstandard.dll")
            .Distinct(Paths).Select(p => MetadataReference.CreateFromFile(p)).ToArray();
        Dictionary<string, CSharpCompilation> compilations = new Dictionary<string, CSharpCompilation>(Paths);
        HashSet<string> visiting = new HashSet<string>(Paths);
        CSharpCompilation Build(string path)
        {
            token.ThrowIfCancellationRequested();
            if (compilations.TryGetValue(path, out CSharpCompilation? result)) return result;
            if (!visiting.Add(path)) throw new InvalidDataException("Project reference cycle.");
            Project project = projects[path];
            result = CSharpCompilation.Create(project.Name, project.Trees,
                platform.Cast<MetadataReference>().Concat(project.References.Select(p => Build(p).ToMetadataReference())),
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
            visiting.Remove(path);
            compilations.Add(path, result);
            return result;
        }
        List<Unit> units = new List<Unit>();
        Dictionary<string, SourceType> types = new Dictionary<string, SourceType>(StringComparer.Ordinal);
        foreach (Project? project in projects.Values.OrderBy(p => p.Path, StringComparer.Ordinal))
        {
            CSharpCompilation compilation = Build(project.Path);
            foreach (Diagnostic? d in compilation.GetDiagnostics(token).Where(d => d.Severity == DiagnosticSeverity.Error).Take(30))
                diagnostics.Add(project.Name + ": " + d.Id + " " + d.GetMessage(System.Globalization.CultureInfo.InvariantCulture));
            foreach (SyntaxTree tree in project.Trees)
            {
                SemanticModel model = compilation.GetSemanticModel(tree);
                ImmutableArray<Declaration>.Builder declarations = ImmutableArray.CreateBuilder<Declaration>();
                foreach (MemberDeclarationSyntax node in TopTypes((CompilationUnitSyntax)tree.GetRoot(token)))
                {
                    if (model.GetDeclaredSymbol(node, token) is not INamedTypeSymbol type)
                        throw new InvalidDataException("Unresolved type declaration.");
                    string id = Id(type);
                    string location = tree.FilePath + ":" + node.SpanStart + "+" + node.Span.Length;
                    if (types.TryGetValue(id, out SourceType? previous))
                    {
                        if (type.DeclaringSyntaxReferences.Length < 2)
                            throw new InvalidDataException("Ambiguous type identity: " + id);
                        types[id] = previous with { Locations = previous.Locations.Add(location) };
                    }
                    else types.Add(id, new(id, Relative(root, project.Path),
                        type.ToDisplayString(), type.TypeKind.ToString(), [location]));
                    declarations.Add(new(id, node));
                    if (types.Count > 4096) throw new InvalidDataException("Type budget exceeded.");
                }
                units.Add(new(syntaxInputs[tree], project.Path, tree, declarations.ToImmutable()));
            }
        }
        HashSet<Dependency> edges = new HashSet<Dependency>();
        foreach (Unit unit in units)
        {
            SemanticModel model = compilations[unit.Project].GetSemanticModel(unit.Tree);
            foreach (Declaration declaration in unit.Declarations)
            {
                void AddType(ITypeSymbol? type)
                {
                    if (type is IArrayTypeSymbol array) { AddType(array.ElementType); return; }
                    if (type is IPointerTypeSymbol pointer) { AddType(pointer.PointedAtType); return; }
                    if (type is not INamedTypeSymbol named || named.TypeKind == TypeKind.Error) return;
                    string id = Id(named);
                    if (id != declaration.Id && types.ContainsKey(id)) edges.Add(new(declaration.Id, id));
                    foreach (ITypeSymbol argument in named.TypeArguments) AddType(argument);
                }
                foreach (SyntaxNode node in declaration.Node.DescendantNodesAndSelf())
                {
                    token.ThrowIfCancellationRequested();
                    if (node is not (ExpressionSyntax or AttributeSyntax or ConstructorInitializerSyntax)) continue;
                    ISymbol? symbol = model.GetSymbolInfo(node, token).Symbol;
                    if (symbol is IAliasSymbol alias) symbol = alias.Target;
                    if (symbol is IMethodSymbol method) symbol = method.ReducedFrom ?? method;
                    AddType(symbol as ITypeSymbol ?? symbol?.ContainingType);
                    if (node is ExpressionSyntax expression) AddType(model.GetTypeInfo(expression, token).Type);
                    if (edges.Count > 100000) throw new InvalidDataException("Dependency budget exceeded.");
                }
            }
        }
        return new(scope, inputs.Values.OrderBy(i => i.Path, StringComparer.Ordinal).ToImmutableArray(),
            units.ToImmutableArray(), types.Values.OrderBy(t => t.Id, StringComparer.Ordinal).ToImmutableArray(),
            edges.OrderBy(e => e.From, StringComparer.Ordinal).ThenBy(e => e.To, StringComparer.Ordinal).ToImmutableArray(),
            diagnostics.Distinct().ToImmutableArray());
    }

    public static ExportPlan Plan(SourceSnapshot snapshot, IEnumerable<string> selection, CancellationToken token = default)
    {
        ImmutableArray<string> roots = selection.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToImmutableArray();
        if (roots.IsEmpty || roots.Any(id => !snapshot.Types.Any(t => t.Id == id)))
            throw new InvalidDataException("Select known source types.");
        HashSet<string> closure = roots.ToHashSet(StringComparer.Ordinal);
        Queue<string> pending = new Queue<string>(roots);
        ILookup<string, Dependency> outgoing = snapshot.Edges.ToLookup(e => e.From, StringComparer.Ordinal);
        while (pending.TryDequeue(out string? current))
        {
            token.ThrowIfCancellationRequested();
            foreach (Dependency? edge in outgoing[current]) if (closure.Add(edge.To)) pending.Enqueue(edge.To);
        }
        HashSet<string> activeProjects = snapshot.Units.Where(u => u.Declarations.Any(d => closure.Contains(d.Id)))
            .Select(u => u.Project).ToHashSet(Paths);
        ImmutableArray<ExportFile>.Builder files = ImmutableArray.CreateBuilder<ExportFile>();
        ImmutableArray<ImmutableArray<byte>>.Builder contents = ImmutableArray.CreateBuilder<ImmutableArray<byte>>();
        foreach (Unit? unit in snapshot.Units.OrderBy(u => u.Tree.FilePath, StringComparer.Ordinal))
        {
            token.ThrowIfCancellationRequested();
            Declaration[] selected = unit.Declarations.Where(d => closure.Contains(d.Id)).ToArray();
            CompilationUnitSyntax syntax = (CompilationUnitSyntax)unit.Tree.GetRoot(token);
            bool globalUsings = syntax.Usings.Any(u => u.GlobalKeyword.IsKind(SyntaxKind.GlobalKeyword));
            if (selected.Length == 0 && (!globalUsings || !activeProjects.Contains(unit.Project))) continue;
            if (syntax.DescendantTrivia(descendIntoTrivia: true).Any(t =>
                    t.IsKind(SyntaxKind.IfDirectiveTrivia) || t.IsKind(SyntaxKind.ElifDirectiveTrivia) ||
                    t.IsKind(SyntaxKind.ElseDirectiveTrivia)))
                throw new InvalidDataException("Conditional compilation requires a captured Csc profile: " + unit.Tree.FilePath);
            MemberDeclarationSyntax[] remove = unit.Declarations.Where(d => !closure.Contains(d.Id)).Select(d => d.Node).ToArray();
            if (syntax.Members.Any(m => m is GlobalStatementSyntax))
                throw new InvalidDataException("Top-level statements in export source are not supported.");
            ImmutableArray<byte> bytes = unit.Input.Bytes;
            if (remove.Length > 0)
            {
                if (syntax.ContainsDirectives) throw new InvalidDataException("Mixed-type file with directives cannot be safely extracted: " + unit.Tree.FilePath);
                CompilationUnitSyntax pruned = syntax.RemoveNodes(remove, SyntaxRemoveOptions.KeepExteriorTrivia)
                    ?? throw new InvalidDataException("Extraction failed.");
                string text = pruned.ToFullString();
                if (CSharpSyntaxTree.ParseText(text).GetDiagnostics(token).Any(d => d.Severity == DiagnosticSeverity.Error))
                    throw new InvalidDataException("Extracted source has syntax errors.");
                bytes = SourceTextEncoding.EncodeRewrittenUtf8(text, unit.Input.Bytes);
            }
            // Fixed safe names avoid Windows reserved names, path aliases and linked output subdirectories.
            string target = "source-" + Hash(Utf8.GetBytes(Relative(snapshot.Root, unit.Project) + "\n" + unit.Tree.FilePath)) + ".cs";
            files.Add(new(Relative(snapshot.Root, unit.Project), unit.Tree.FilePath, target, unit.Input.Digest,
                Hash(bytes.AsSpan()), bytes.Length, remove.Length > 0,
                bytes.AsSpan().StartsWith(new byte[] { 0xef, 0xbb, 0xbf }) ? "UTF-8 BOM" : "UTF-8"));
            contents.Add(bytes);
        }
        if (files.Count == 0) throw new InvalidDataException("No output files.");
        return new(snapshot, new(roots, closure.Except(roots).Order(StringComparer.Ordinal).ToImmutableArray(),
            snapshot.Edges.Where(e => closure.Contains(e.From)).ToImmutableArray(), files.ToImmutable()), contents.ToImmutable());
    }

    private static byte[] Manifest(ExportPlan plan)
    {
        byte[] manifest = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = "studio.local-source-export-draft/v1",
            status = "ExportedDraft", semanticModel = "Incomplete", compiler = "CompilerNotRun",
            handoff = "CompilerHandoffBlocked", coverage = "ExplicitFilesOnly", exporterVersion = "1-draft",
            diagnostics = plan.Snapshot.Diagnostics, plan.Preview.Roots, plan.Preview.Required, plan.Preview.Edges,
            plan.Preview.Files, types = plan.Snapshot.Types.Where(t => plan.Preview.Roots.Contains(t.Id) || plan.Preview.Required.Contains(t.Id)),
            inputs = plan.Snapshot.Inputs.Select(i => new { path = Relative(plan.Snapshot.Root, i.Path), sha256 = i.Digest, bytes = i.Bytes.Length }),
            limitations = new[] { "Passive inventory; no Csc capture.", "UTF-8 only; top-level type selection; nested types remain with owner.",
                "No exported MSBuild project, producer receipt or qualified binding." }
        }, new JsonSerializerOptions { WriteIndented = true });
        if (manifest.Length > MaxFile) throw new InvalidDataException("Manifest exceeds size budget.");
        return manifest;
    }

    /// <summary>Data-only candidate preflight; does not approve a process, assert lineage, or produce hardware.</summary>
    public static Intel8080DraftPreflight InspectIntel8080Add(ExportPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        static Intel8080DraftPreflight Refuse(string reason) => new(false, reason, null, []);
        string[] names = ["Bus.cs", "Cpu.cs", "Flags.cs", "Memory.cs", "Ops.cs", "Registers.cs", "Utils.cs"];
        Dictionary<string, string> expected = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Ops.cs"] = "B8EC21F18890DF180B9C9CBDDB54F6BFF48CBF0F47759156EF04463C1414B44A",
            ["Flags.cs"] = "1074EB1636B4ED44BD55689516AD3CC1B00C7B18F106EF7ACFFF55D33F7239FD",
            ["Utils.cs"] = "1F8E84A067973E2629BF33D8AE128984A25ADE69BAB9C21FEC1E0B114CAF77B6"
        };
        if (plan.Preview.Files.Length != names.Length || plan.Contents.Length != names.Length)
            return Refuse("Select the seven complete Intel 8080 source files; no files may be omitted or added.");
        List<Intel8080DraftInput> inputs = new List<Intel8080DraftInput>();
        foreach ((ExportFile? file, int index) in plan.Preview.Files.Select((file, index) => (file, index)))
        {
            string name = Path.GetFileName(file.Source.Replace('/', Path.DirectorySeparatorChar));
            if (!names.Contains(name, StringComparer.OrdinalIgnoreCase) ||
                inputs.Any(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase)) || file.Extracted ||
                !string.Equals(file.SourceSha256, file.ExportSha256, StringComparison.OrdinalIgnoreCase) ||
                file.Bytes != plan.Contents[index].Length ||
                !string.Equals(Hash(plan.Contents[index].AsSpan()), file.ExportSha256, StringComparison.OrdinalIgnoreCase))
                return Refuse("The selected source set is ambiguous, extracted, or differs from captured bytes.");
            if (expected.TryGetValue(name, out string? pin) && !string.Equals(pin, file.ExportSha256, StringComparison.OrdinalIgnoreCase))
                return Refuse(name + " differs from the reviewed Intel 8080 ADD source pin.");
            inputs.Add(new(name, file.Project, file.Source, file.ExportSha256.ToUpperInvariant(), file.Bytes));
        }
        if (inputs.Select(x => x.Project).Distinct(Paths).Count() != 1 ||
            !string.Equals(Path.GetFileName(inputs[0].Project), "emu8080.Core.csproj", StringComparison.OrdinalIgnoreCase))
            return Refuse("The source set must belong to one emu8080.Core.csproj.");
        return new(true, "ADD sum inputs match the reviewed pins; isolated host and producer lineage are still required.",
            Hash(Manifest(plan)), inputs.OrderBy(x => x.Name, StringComparer.Ordinal).ToImmutableArray());
    }

    /// <summary>Creates detached bytes for the fixed ADD candidate; does not run or approve a tool.</summary>
    public static IReadOnlyDictionary<string, byte[]> CreateIntel8080AddInputTree(ExportPlan plan, ReadOnlyMemory<byte> projection)
    {
        Intel8080DraftPreflight check = InspectIntel8080Add(plan);
        if (!check.Eligible) throw new InvalidDataException(check.Reason);
        if (projection.Length is < 1 or > 1024 * 1024) throw new InvalidDataException("Bridge projection exceeds its input bound.");
        Dictionary<string, byte[]> result = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["draft/export-manifest.json"] = Manifest(plan), ["add-behavior-projection.json"] = projection.ToArray()
        };
        for (int index = 0; index < plan.Preview.Files.Length; index++)
        {
            ExportFile file = plan.Preview.Files[index]; byte[] bytes = plan.Contents[index].ToArray();
            result.Add("draft/" + file.Target, bytes);
            string name = Path.GetFileName(file.Source.Replace('/', Path.DirectorySeparatorChar));
            string? stagedName = new[] { "Ops.cs", "Flags.cs", "Utils.cs" }
                .SingleOrDefault(x => string.Equals(x, name, StringComparison.OrdinalIgnoreCase));
            if (stagedName is not null) result.Add("sources/" + stagedName, bytes.ToArray());
        }
        if (result.Count != 12) throw new InvalidDataException("Bridge input set is incomplete.");
        return new System.Collections.ObjectModel.ReadOnlyDictionary<string, byte[]>(result);
    }

    public static string DestinationPath(ExportPlan plan, string destination) =>
        Path.Combine(Path.GetFullPath(destination), "HardwareExport-" + Hash(Manifest(plan))[..24]);

    /// <summary>Checks a draft destination without writing. The same checks run again during export.</summary>
    public static void ValidateDestination(WorkspaceScope scope, string destination, string? acceptedProjectPath)
    {
        ArgumentNullException.ThrowIfNull(scope);
        string parent = Path.TrimEndingDirectorySeparator(Path.GetFullPath(destination));
        if (!Directory.Exists(parent))
            throw new InvalidDataException("Export folder does not exist. Choose an existing folder outside all approved read roots.");
        CheckPath(parent);
        if (new DriveInfo(Path.GetPathRoot(parent)!).DriveType != DriveType.Fixed)
            throw new InvalidDataException("Export folder must be on a fixed local drive.");
        foreach (string root in scope.ApprovedRoots)
            if (Overlap(parent, root))
                throw new InvalidDataException("Export folder overlaps approved read root '" + root +
                    "'. Choose an existing folder outside all approved read roots.");
        if (acceptedProjectPath is not null && Overlap(parent, Path.GetDirectoryName(Path.GetFullPath(acceptedProjectPath))!))
            throw new InvalidDataException("Export folder overlaps the active publication. Choose a separate folder.");
        for (DirectoryInfo? d = new(parent); d is not null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "studio.project.json")))
                throw new InvalidDataException("Export folder is inside a publication. Choose a separate folder.");
    }

    public static string WriteDraft(ExportPlan plan, string destination, string? acceptedProjectPath,
        CancellationToken token = default)
    {
        string parent = Path.TrimEndingDirectorySeparator(Path.GetFullPath(destination));
        void CheckDestination() => ValidateDestination(plan.Snapshot.Scope, parent, acceptedProjectPath);
        void VerifyInputs()
        {
            foreach (Input input in plan.Snapshot.Inputs)
            {
                token.ThrowIfCancellationRequested();
                string digest;
                try { digest = Read(input.Path, token).Digest; }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                { throw new IOException("Cannot verify source input '" + input.Path + "': " + ex.Message, ex); }
                if (digest != input.Digest)
                    throw new InvalidDataException("Source input changed: '" + input.Path + "'. Review the draft plan again before exporting.");
            }
        }
        CheckDestination();
        VerifyInputs();
        byte[] manifest = Manifest(plan);
        string final = Path.Combine(parent, "HardwareExport-" + Hash(manifest)[..24]);
        string stage = Path.Combine(parent, ".cw-source-stage-" + Guid.NewGuid().ToString("N"));
        if (Directory.Exists(final) || File.Exists(final)) throw new IOException("Export already exists at '" + final + "'; no files were overwritten. Choose another export folder or inspect the existing export.");
        CheckDestination();
        if (Directory.Exists(stage) || File.Exists(stage)) throw new IOException("Staging name occupied.");
        Directory.CreateDirectory(stage);
        try
        {
            void Write(string name, ReadOnlySpan<byte> bytes)
            {
                token.ThrowIfCancellationRequested();
                CheckDestination();
                CheckPath(stage);
                using FileStream output = new FileStream(Path.Combine(stage, name), FileMode.CreateNew, FileAccess.Write, FileShare.None);
                output.Write(bytes);
                output.Flush(flushToDisk: true);
            }
            for (int i = 0; i < plan.Preview.Files.Length; i++)
            {
                ExportFile file = plan.Preview.Files[i];
                Write(file.Target, plan.Contents[i].AsSpan());
                if (Read(Path.Combine(stage, file.Target), token).Digest != file.ExportSha256)
                    throw new IOException("Output verification failed.");
            }
            VerifyInputs();
            Write("export-manifest.json", manifest);
            if (Read(Path.Combine(stage, "export-manifest.json"), token).Digest != Hash(manifest))
                throw new IOException("Manifest verification failed.");
            // This is a Studio-local draft, not a Core compiler capture or a producer claim.
            var files = plan.Preview.Files.Select((file, index) => new
            {
                path = Path.Combine(final, file.Target), sha256 = file.ExportSha256.ToLowerInvariant(),
                length = file.Bytes, bytes = plan.Contents[index].ToArray(), file.Project
            }).ToArray();
            List<object> symbols = new List<object>();
            foreach (var file in files)
            {
                token.ThrowIfCancellationRequested();
                string text = Utf8.GetString(file.bytes).TrimStart('\uFEFF');
                SyntaxTree tree = CSharpSyntaxTree.ParseText(text, cancellationToken: token);
                foreach (MemberDeclarationSyntax declaration in TopTypes((CompilationUnitSyntax)tree.GetRoot(token)))
                {
                    string? name = declaration switch
                    {
                        BaseTypeDeclarationSyntax type => type.Identifier.ValueText,
                        DelegateDeclarationSyntax del => del.Identifier.ValueText,
                        _ => null
                    };
                    if (string.IsNullOrEmpty(name)) continue;
                    string ns = string.Join(".", declaration.Ancestors().OfType<BaseNamespaceDeclarationSyntax>()
                        .Reverse().Select(n => n.Name.ToString()));
                    string symbol = "global::" + (ns.Length == 0 ? "" : ns + ".") + name;
                    LinePosition pos = declaration.GetLocation().GetLineSpan().StartLinePosition;
                    symbols.Add(new { symbol, assembly = Path.GetFileNameWithoutExtension(file.Project),
                        kind = declaration.Kind().ToString(), declarations = new[] { new {
                            location = new { file = file.path, startLine = pos.Line + 1, startColumn = pos.Character + 1 },
                            memberIds = Array.Empty<string>() } }, members = Array.Empty<object>() });
                }
            }
            // Merge partial type declarations; declaration positions refer to exported bytes.
            var groupedSymbols = symbols.Select(x => JsonSerializer.SerializeToElement(x))
                .GroupBy(x => (x.GetProperty("assembly").GetString(), x.GetProperty("symbol").GetString()))
                .Select(g => new { assembly = g.Key.Item1, symbol = g.Key.Item2,
                    kind = g.First().GetProperty("kind").GetString(),
                    declarations = g.SelectMany(x => x.GetProperty("declarations").EnumerateArray()).ToArray(),
                    members = Array.Empty<object>() }).ToArray();
            byte[] inventory = JsonSerializer.SerializeToUtf8Bytes(new {
                schema = "studio.local-source-inventory/v1", disposition = "incomplete-unqualified",
                project = "Local draft source export", configuration = "Draft - compiler not run",
                semanticReportSha256 = Hash(manifest).ToLowerInvariant(),
                capturedSourceFiles = files.Select(f => new { f.path, f.sha256, f.length }), symbols = groupedSymbols });
            byte[] captured = JsonSerializer.SerializeToUtf8Bytes(new {
                schema = "circuitweave.captured-sources/v1", inventorySha256 = Hash(inventory).ToLowerInvariant(),
                files = files.Select(f => new { f.path, f.bytes }) });
            if (inventory.Length > 32 * 1024 * 1024 || captured.Length > 32 * 1024 * 1024)
                throw new InvalidDataException("Draft publication exceeds the source artifact size limit.");
            Write("source-inventory.json", inventory);
            Write("captured-sources.json", captured);
            byte[] projectManifest = JsonSerializer.SerializeToUtf8Bytes(new {
                schemaVersion = "cwstudio.project/v1", projectId = "local-draft-" + Hash(manifest)[..24].ToLowerInvariant(),
                title = "C# source draft - incomplete, compiler not run", artifacts = new[] {
                    new { id = "draft-source-inventory", kind = "sourceInventory", relativePath = "source-inventory.json", sha256 = Hash(inventory).ToLowerInvariant(), byteLength = inventory.Length, mediaType = "application/json" },
                    new { id = "draft-captured-sources", kind = "capturedSources", relativePath = "captured-sources.json", sha256 = Hash(captured).ToLowerInvariant(), byteLength = captured.Length, mediaType = "application/json" }
                } });
            Write("studio.project.json", projectManifest);
            token.ThrowIfCancellationRequested();
            CheckDestination();
            CheckPath(stage);
            Directory.Move(stage, final);
            return final;
        }
        catch (OperationCanceledException ex) when (token.IsCancellationRequested)
        {
            // Do not recursively delete a stage that another process might have replaced.
            throw new OperationCanceledException("Export canceled; inspect retained staging directory: " + stage, ex, token);
        }
        catch (Exception ex)
        {
            // Deliberately do not recursively delete a path that may have been replaced by another process.
            throw new IOException("Export not committed: " + ex.Message + " Retained staging directory: " + stage, ex);
        }
    }
}
