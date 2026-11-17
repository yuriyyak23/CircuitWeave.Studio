using System.Collections.ObjectModel;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CircuitWeave.Studio.RtlSource.External;

namespace CircuitWeave.Studio.RtlSource.External.Lsp;

/// <summary>Source bytes originate in an already-approved immutable, read-only source selection.</summary>
public sealed record HdlPinnedText(string RelativePath, string Utf8Text, int DocumentVersion);
public sealed record HdlSourceObservation(byte[] Bytes, int DocumentVersion);

/// <summary>The trusted host reads current source bytes from its approved root, never via an LSP URI.</summary>
public interface IHdlCurrentSourceProbe
{
    Task<HdlSourceObservation> ReadCurrentAsync(string relativePath, CancellationToken cancellationToken);
}

/// <summary>Immutable source bytes and exact ordered compilation context. This is NOT a proof authority.</summary>
public sealed record HdlPinnedFile(string RelativePath, string Utf8Text, int DocumentVersion,
    string Sha256, string FileUri);

public sealed class PinnedHdlWorkspace
{
    public const int MaximumFileBytes = 1024 * 1024;
    public const int MaximumFiles = 128;
    private const int MaximumTotalBytes = 8 * 1024 * 1024;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private readonly IReadOnlyDictionary<string, HdlPinnedFile> _byPath;
    private readonly IReadOnlyDictionary<string, HdlPinnedFile> _byUri;

    public HdlSourceSnapshot Source { get; }
    public IReadOnlyList<HdlPinnedFile> Files { get; }
    public string RootUri { get; }
    public string ExactFileList { get; }
    public string ServerConfigurationJson { get; }

    private PinnedHdlWorkspace(HdlSourceSnapshot source, HdlPinnedFile[] files,
        string rootUri, string fileList, string config)
    {
        Source = source;
        Files = Array.AsReadOnly(files);
        RootUri = rootUri;
        ExactFileList = fileList;
        ServerConfigurationJson = config;
        _byPath = new ReadOnlyDictionary<string, HdlPinnedFile>(
            files.ToDictionary(f => f.RelativePath, StringComparer.Ordinal));
        _byUri = new ReadOnlyDictionary<string, HdlPinnedFile>(
            files.ToDictionary(f => f.FileUri, StringComparer.Ordinal));
    }

    /// <summary>
    /// Create a deterministic snapshot. The root must be a separately approved, isolated local
    /// staging root containing *only* these files; this method never creates or scans it.
    /// All text and flags are copied; server discovery, launch and file materialization are out of scope.
    /// </summary>
    public static PinnedHdlWorkspace Create(string trustedIsolatedRoot, string sourceSetSha256,
        string topModule, IEnumerable<HdlPinnedText> sourceFiles,
        IEnumerable<string> includeDirectories, IReadOnlyDictionary<string, string> defines)
    {
        ArgumentNullException.ThrowIfNull(sourceFiles);
        ArgumentNullException.ThrowIfNull(includeDirectories);
        ArgumentNullException.ThrowIfNull(defines);
        if (!IsDigest(sourceSetSha256) || topModule is null or { Length: > 128 } ||
            !Regex.IsMatch(topModule, @"\A[A-Za-z_][A-Za-z0-9_]{0,127}\z",
                RegexOptions.CultureInvariant))
            throw new ArgumentException("A full source-set digest and a literal top module are required.");
        if (string.IsNullOrWhiteSpace(trustedIsolatedRoot) ||
            trustedIsolatedRoot.Contains("://", StringComparison.Ordinal) ||
            trustedIsolatedRoot.StartsWith(@"\\", StringComparison.Ordinal) ||
            trustedIsolatedRoot.StartsWith("//", StringComparison.Ordinal) ||
            !Path.IsPathFullyQualified(trustedIsolatedRoot))
            throw new ArgumentException("Only an explicitly selected local absolute staging root is allowed.");
        string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(trustedIsolatedRoot));
        if (root != Path.TrimEndingDirectorySeparator(trustedIsolatedRoot) ||
            root == Path.GetPathRoot(root))
            throw new ArgumentException("The isolated staging root must be canonical and not a volume root.");

        HdlPinnedText[] inputs = sourceFiles.ToArray();
        if (inputs.Length is < 1 or > MaximumFiles || inputs.Any(f => f is null))
            throw new ArgumentException($"Expected 1..{MaximumFiles} pinned files.");
        List<HdlPinnedFile> files = new List<HdlPinnedFile>(inputs.Length);
        int total = 0;
        foreach (HdlPinnedText? input in inputs)
        {
            if (!SafeRelative(input.RelativePath, directory: false) ||
                input.DocumentVersion is < 1 or > 1_000_000 ||
                input.Utf8Text is null || input.Utf8Text.Contains('\0'))
                throw new ArgumentException("Unsafe HDL file or version.");
            byte[] bytes;
            try { bytes = StrictUtf8.GetBytes(input.Utf8Text); }
            catch (EncoderFallbackException ex) { throw new ArgumentException("Invalid UTF-16 source text.", ex); }
            total = checked(total + bytes.Length);
            if (bytes.Length > MaximumFileBytes || total > MaximumTotalBytes)
                throw new ArgumentException("Pinned source byte limit exceeded.");
            string path = Path.GetFullPath(Path.Combine(root,
                input.RelativePath.Replace('/', Path.DirectorySeparatorChar)));
            if (!path.StartsWith(root + Path.DirectorySeparatorChar,
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                throw new ArgumentException("Source path escapes staging root.");
            files.Add(new HdlPinnedFile(input.RelativePath, input.Utf8Text, input.DocumentVersion,
                Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(),
                new Uri(path).AbsoluteUri));
        }
        // Windows paths are case-insensitive; refuse case-folding aliases even on Unix
        // to keep identical source identities across supported OS targets.
        if (files.Select(f => f.RelativePath).Distinct(StringComparer.OrdinalIgnoreCase).Count() != files.Count)
            throw new ArgumentException("Duplicate or case-aliased source path.");
        if (files.Select(f => f.FileUri).Distinct(StringComparer.OrdinalIgnoreCase).Count() != files.Count)
            throw new ArgumentException("Aliased local file URI.");

        string[] includes = includeDirectories.ToArray();
        if (includes.Length > 32 || includes.Any(d => !SafeRelative(d, directory: true)) ||
            includes.Distinct(StringComparer.OrdinalIgnoreCase).Count() != includes.Length)
            throw new ArgumentException("Unsafe/duplicate include directory.");
        SortedDictionary<string, string> defs = new SortedDictionary<string, string>(StringComparer.Ordinal);
        if (defines.Count > 64)
            throw new ArgumentException("Too many preprocessor defines.");
        foreach ((string? key, string? value) in defines)
        {
            if (key is null or { Length: > 64 } || value is null or { Length: > 64 } ||
                !Regex.IsMatch(key, @"\A[A-Za-z_][A-Za-z0-9_]{0,63}\z") ||
                !Regex.IsMatch(value, @"\A[A-Za-z0-9_+.-]{0,64}\z"))
                throw new ArgumentException("Unsafe preprocessor define or value.");
            defs.Add(key, value);
        }

        // No shell, nested -f/-F, env expansion, workspace script, or source-provided flags.
        StringBuilder fileList = new StringBuilder();
        foreach (string? d in includes) fileList.Append("-I").Append(d).Append('\n');
        foreach ((string? key, string? value) in defs)
            fileList.Append("-D").Append(key).Append('=').Append(value).Append('\n');
        fileList.Append("--top ").Append(topModule).Append('\n');
        foreach (HdlPinnedFile file in files) fileList.Append(file.RelativePath).Append('\n');

        byte[] canonical = JsonSerializer.SerializeToUtf8Bytes(new
        {
            sourceSet = sourceSetSha256.ToLowerInvariant(), top = topModule,
            files = files.Select(f => new { f.RelativePath, f.Sha256, f.DocumentVersion }).ToArray(),
            includes, defines = defs.ToArray()
        });
        string digest = Convert.ToHexString(SHA256.HashData(canonical)).ToLowerInvariant();
        HdlSourceSnapshot source = new HdlSourceSnapshot(digest, sourceSetSha256.ToLowerInvariant(), topModule,
            Array.AsReadOnly(files.Select(f => f.RelativePath).ToArray()),
            Array.AsReadOnly(includes),
            new ReadOnlyDictionary<string, string>(defs));
        // These files are inert DATA for an approved host to write to an isolated, non-writable
        // staging root. slang-server can read other configs and invoke command-backed builds
        // outside this adapter; never launch from this configuration without OS confinement.
        string config = JsonSerializer.Serialize(new
        {
            flags = "-f ext01.f",
            build = "ext01.f",
            // The isolated staging root contains only the approved source set and
            // generated configuration; index only that staged tree, never project paths.
            index = new[] { new { dirs = new[] { "." } } },
            builds = Array.Empty<object>(),
            incdirs = includes,
            wcpCommand = ""
        });
        return new PinnedHdlWorkspace(source, files.ToArray(),
            new Uri(root + Path.DirectorySeparatorChar).AbsoluteUri, fileList.ToString(), config);
    }

    internal HdlPinnedFile FromPath(string path) =>
        _byPath.TryGetValue(path ?? "", out HdlPinnedFile? file)
            ? file : throw new InvalidDataException("Source is not in the pinned filelist.");

    internal HdlPinnedFile FromUri(string value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out Uri? uri) ||
            uri.Scheme != Uri.UriSchemeFile || uri.IsUnc || uri.Query.Length != 0 ||
            uri.Fragment.Length != 0 || value != uri.AbsoluteUri ||
            !_byUri.TryGetValue(value, out HdlPinnedFile? file))
            throw new InvalidDataException("Remote, aliased, or unpinned source URI refused.");
        return file;
    }

    internal HdlExternalLocation Map(string uri, int zeroBasedLine, int zeroBasedColumn)
    {
        HdlPinnedFile file = FromUri(uri);
        CheckPosition(file, zeroBasedLine, zeroBasedColumn);
        return new HdlExternalLocation(file.RelativePath, zeroBasedLine + 1, zeroBasedColumn + 1,
            null, Source.SnapshotDigest) { DocumentVersion = file.DocumentVersion };
    }

    internal HdlPinnedFile CheckOrigin(HdlExternalLocation location)
    {
        if (location is null || location.SnapshotDigest != Source.SnapshotDigest)
            throw new InvalidDataException("Stale origin snapshot.");
        HdlPinnedFile file = FromPath(location.FileId);
        if (location.DocumentVersion != file.DocumentVersion)
            throw new InvalidDataException("Stale or missing origin document version.");
        CheckPosition(file, location.Line - 1, location.Column - 1);
        return file;
    }

    internal void CheckIdentity(HdlSourceSnapshot source)
    {
        if (source is null || source.SnapshotDigest != Source.SnapshotDigest ||
            source.SourceSetDigest != Source.SourceSetDigest ||
            source.TopModule != Source.TopModule ||
            !source.SourceFiles.SequenceEqual(Source.SourceFiles, StringComparer.Ordinal) ||
            !source.IncludeDirectories.SequenceEqual(Source.IncludeDirectories, StringComparer.Ordinal) ||
            source.Defines.Count != Source.Defines.Count ||
            source.Defines.Any(kv => !Source.Defines.TryGetValue(kv.Key, out string? v) || v != kv.Value))
            throw new InvalidDataException("Requested compilation context is stale or changed.");
    }

    public async Task RequireCurrentAsync(IHdlCurrentSourceProbe probe, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(probe);
        foreach (HdlPinnedFile file in Files)
        {
            token.ThrowIfCancellationRequested();
            HdlSourceObservation? observation = await probe.ReadCurrentAsync(file.RelativePath, token);
            if (observation is null || observation.Bytes is null ||
                observation.Bytes.Length > MaximumFileBytes ||
                observation.DocumentVersion != file.DocumentVersion ||
                !Convert.ToHexString(SHA256.HashData(observation.Bytes))
                    .Equals(file.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("STALE: pinned source bytes or document version changed.");
        }
    }

    private static void CheckPosition(HdlPinnedFile file, int line, int column)
    {
        string[] lines = file.Utf8Text.Split('\n');
        if (line < 0 || line >= lines.Length)
            throw new InvalidDataException("LSP line outside pinned bytes.");
        string current = lines[line].TrimEnd('\r');
        if (column < 0 || column > current.Length ||
            (column < current.Length && char.IsLowSurrogate(current[column])))
            throw new InvalidDataException("LSP UTF-16 column outside pinned bytes.");
    }

    public static bool IsDigest(string? value) =>
        value is { Length: 64 } && value.All(Uri.IsHexDigit);

    // Portable Windows device aliases (including superscript COM/LPT digits) must
    // also be refused on Linux so an approved snapshot is safe on Windows.
    private static bool IsReservedDevice(string segment)
    {
        string stem = segment.Split('.')[0].ToUpperInvariant();
        if (stem is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$")
            return true;
        return stem.Length == 4 &&
            (stem.StartsWith("COM", StringComparison.Ordinal) ||
             stem.StartsWith("LPT", StringComparison.Ordinal)) &&
            stem[3] is >= '1' and <= '9' or '¹' or '²' or '³';
    }

    private static bool SafeRelative(string? value, bool directory)
    {
        if (string.IsNullOrEmpty(value) || value.Length > 512 ||
            value[0] is '/' or '\\' || value.Contains(':') || value.Contains('%') ||
            value.Any(char.IsControl))
            return false;
        string[] parts = value.Split('/');
        if (parts.Any(p => p.Length is < 1 or > 128 || p is "." or ".." ||
            p[0] is '-' or '.' ||
            p.Equals(".git", StringComparison.OrdinalIgnoreCase) ||
            p.Equals(".slang", StringComparison.OrdinalIgnoreCase) ||
            p.EndsWith('.') || p.EndsWith(' ') ||
            // slang-server expands $VAR in .f files / config; this allowlist
            // does not accept expansion, nor flag-like paths beginning with '-'.
            !p.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '.' or '-') ||
            IsReservedDevice(p)))
            return false;
        if (directory) return true;
        return value.EndsWith(".sv", StringComparison.OrdinalIgnoreCase) ||
            value.EndsWith(".v", StringComparison.OrdinalIgnoreCase) ||
            value.EndsWith(".svh", StringComparison.OrdinalIgnoreCase) ||
            value.EndsWith(".vh", StringComparison.OrdinalIgnoreCase);
    }
}
