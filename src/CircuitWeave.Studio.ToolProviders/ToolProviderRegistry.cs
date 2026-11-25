using System.Collections.ObjectModel;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace CircuitWeave.Studio.ToolProviders;

/// <summary>
/// Trusted host configuration, never deserialized from a studio project, trace or source map.
/// The version is a trusted administrator's pin; the executable's bytes are checked at run time.
/// </summary>
public sealed class ApprovedToolProvider
{
    public string Id { get; }
    public string VersionPin { get; }
    public string ExecutableSha256 { get; }
    public string TrustedInstallRoot { get; }
    public string AbsoluteExecutablePath { get; }
    public string TrustedWorkingRoot { get; }
    public IReadOnlyDictionary<string, string> Environment { get; }
    public IReadOnlyDictionary<string, ApprovedToolAction> Actions { get; }

    public ApprovedToolProvider(string id, string versionPin, string executableSha256,
        string trustedInstallRoot, string absoluteExecutablePath, string trustedWorkingRoot,
        IEnumerable<ApprovedToolAction> actions, IReadOnlyDictionary<string, string>? environment = null)
    {
        if (!Regex.IsMatch(id ?? "", @"\A[A-Za-z][A-Za-z0-9._-]{0,63}\z", RegexOptions.CultureInvariant))
            throw new ArgumentException("Invalid provider ID", nameof(id));
        if (!Regex.IsMatch(versionPin ?? "", @"\A[A-Za-z0-9][A-Za-z0-9._+-]{0,63}\z", RegexOptions.CultureInvariant))
            throw new ArgumentException("Invalid pinned version", nameof(versionPin));
        if (!Regex.IsMatch(executableSha256 ?? "", @"\A[0-9a-fA-F]{64}\z", RegexOptions.CultureInvariant))
            throw new ArgumentException("A full SHA-256 pin is required", nameof(executableSha256));
        TrustedInstallRoot = SafeToolPaths.RequireCanonicalAbsolute(trustedInstallRoot);
        AbsoluteExecutablePath = SafeToolPaths.RequireCanonicalAbsolute(absoluteExecutablePath);
        TrustedWorkingRoot = SafeToolPaths.RequireCanonicalAbsolute(trustedWorkingRoot);
        if (!SafeToolPaths.IsWithin(TrustedInstallRoot, AbsoluteExecutablePath) ||
            SafeToolPaths.Equal(TrustedInstallRoot, AbsoluteExecutablePath))
            throw new ArgumentException("Executable must be within trusted installation root");
        if (SafeToolPaths.IsForbiddenExecutable(AbsoluteExecutablePath))
            throw new ArgumentException("Scripts, command processors and interpreted files are not providers");

        Dictionary<string, ApprovedToolAction> actionMap = new Dictionary<string, ApprovedToolAction>(StringComparer.Ordinal);
        foreach (ApprovedToolAction? action in actions ?? throw new ArgumentNullException(nameof(actions)))
        {
            if (action is null)
                throw new ArgumentException("Null action", nameof(actions));
            if (!actionMap.TryAdd(action.Id, action))
                throw new ArgumentException("Duplicate action ID", nameof(actions));
            if (action.ArgumentPolicy != ApprovedToolArgumentPolicy.Exact &&
                !(id == "gtkwave" && action.Id == "open" && action.Permission == "waveform-open"))
                throw new ArgumentException("Parameterized argument policy is reserved for the GTKWave host open action.", nameof(actions));
        }
        if (actionMap.Count == 0)
            throw new ArgumentException("At least one approved action is required", nameof(actions));

        Dictionary<string, string> env = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach ((string? key, string? value) in environment ?? new Dictionary<string, string>())
        {
            // Variable names cannot trigger loader hooks or path redirection.
            if (!Regex.IsMatch(key, @"\A[A-Za-z_][A-Za-z0-9_]{0,63}\z", RegexOptions.CultureInvariant) ||
                key.Equals("PATH", StringComparison.OrdinalIgnoreCase) ||
                key.Equals("PATHEXT", StringComparison.OrdinalIgnoreCase) ||
                key.StartsWith("LD_", StringComparison.OrdinalIgnoreCase) ||
                key.StartsWith("DYLD_", StringComparison.OrdinalIgnoreCase) ||
                key.Equals("COMSPEC", StringComparison.OrdinalIgnoreCase) ||
                key.Equals("PSModulePath", StringComparison.OrdinalIgnoreCase) ||
                value is null || value.Length > 4096 || value.Contains('\0'))
                throw new ArgumentException("Unsafe fixed environment value", nameof(environment));
            env.Add(key, value);
        }
        Id = id!;
        VersionPin = versionPin!;
        ExecutableSha256 = executableSha256!.ToUpperInvariant();
        Environment = new ReadOnlyDictionary<string, string>(env);
        Actions = new ReadOnlyDictionary<string, ApprovedToolAction>(actionMap);
    }
}

/// <summary>Closed host-only argv policies; never supplied by project or profile JSON.</summary>
public enum ApprovedToolArgumentPolicy { Exact, GtkWavePreviewToken }

/// <summary>Only a literal, exact argv vector is allowed for an action; no metadata-driven flags.</summary>
public sealed class ApprovedToolAction
{
    public string Id { get; }
    public string Permission { get; }
    public IReadOnlyList<string> ExactArguments { get; }
    public TimeSpan MaximumDuration { get; }
    public int MaximumOutputBytesPerStream { get; }
    public int MaximumInputBytes { get; }
    public long MaximumArtifactBytes { get; }
    public bool AllowEmptyStdout { get; }
    public bool Duplex { get; }
    public ApprovedToolArgumentPolicy ArgumentPolicy { get; }
    public string? OutputFileName { get; }

    public ApprovedToolAction(string id, string permission, IEnumerable<string> exactArguments,
        TimeSpan maximumDuration, int maximumOutputBytesPerStream = 65536,
        string? outputFileName = null, long maximumArtifactBytes = 4 * 1024 * 1024,
        bool allowEmptyStdout = false, bool duplex = false, int? maximumInputBytes = null,
        ApprovedToolArgumentPolicy argumentPolicy = ApprovedToolArgumentPolicy.Exact)
    {
        if (!Regex.IsMatch(id ?? "", @"\A[A-Za-z][A-Za-z0-9._-]{0,63}\z", RegexOptions.CultureInvariant) ||
            !Regex.IsMatch(permission ?? "", @"\A[A-Za-z][A-Za-z0-9._-]{0,63}\z", RegexOptions.CultureInvariant))
            throw new ArgumentException("Action and permission IDs must be explicit identifiers");
        string[] argv = (exactArguments ?? throw new ArgumentNullException(nameof(exactArguments))).ToArray();
        if (argv.Length > 64 || argv.Any(a => a is null || a.Length > 4096 || a.Any(char.IsControl)))
            throw new ArgumentException("Invalid literal argv", nameof(exactArguments));
        if (argumentPolicy == ApprovedToolArgumentPolicy.GtkWavePreviewToken &&
            (argv.Length != 2 || argv[0] != "--open-token" || argv[1] != "{token}" ||
             id != "open" || permission != "waveform-open"))
            throw new ArgumentException("GTKWave token actions require the exact --open-token template.", nameof(argumentPolicy));
        if (!Enum.IsDefined(argumentPolicy))
            throw new ArgumentOutOfRangeException(nameof(argumentPolicy));
        if (maximumDuration < TimeSpan.FromMilliseconds(1) || maximumDuration > TimeSpan.FromMinutes(5))
            throw new ArgumentOutOfRangeException(nameof(maximumDuration));
        if (maximumOutputBytesPerStream < 1 || maximumOutputBytesPerStream > (duplex ? 8 : 1) * 1024 * 1024)
            throw new ArgumentOutOfRangeException(nameof(maximumOutputBytesPerStream));
        if (maximumInputBytes is < 1 or > 112 * 1024 * 1024)
            throw new ArgumentOutOfRangeException(nameof(maximumInputBytes));
        if (maximumArtifactBytes is < 1 or > 64 * 1024 * 1024)
            throw new ArgumentOutOfRangeException(nameof(maximumArtifactBytes));
        if (duplex && (outputFileName is not null || allowEmptyStdout))
            throw new ArgumentException("Duplex actions cannot publish command output artifacts.");
        if (outputFileName is not null && (outputFileName.Length == 0 ||
            outputFileName is "." or ".." ||
            outputFileName.IndexOfAny(['/', '\\', ':', '\0']) >= 0 ||
            !Regex.IsMatch(outputFileName, @"\A[A-Za-z0-9][A-Za-z0-9._-]{0,127}\z", RegexOptions.CultureInvariant) ||
            Regex.IsMatch(outputFileName, @"\A(?:CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(?:\..*)?\z",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) ||
            Path.GetFileName(outputFileName) != outputFileName))
            throw new ArgumentException("Output must be a fixed file name within the working directory");
        Id = id!;
        Permission = permission!;
        ExactArguments = Array.AsReadOnly(argv);
        MaximumDuration = maximumDuration;
        MaximumOutputBytesPerStream = maximumOutputBytesPerStream;
        MaximumInputBytes = maximumInputBytes ?? maximumOutputBytesPerStream;
        MaximumArtifactBytes = maximumArtifactBytes;
        AllowEmptyStdout = allowEmptyStdout;
        Duplex = duplex;
        ArgumentPolicy = argumentPolicy;
        OutputFileName = outputFileName;
    }

    internal bool Matches(IReadOnlyList<string>? args)
    {
        if (args is null || args.Count != ExactArguments.Count) return false;
        if (ArgumentPolicy == ApprovedToolArgumentPolicy.Exact)
            return !args.Where((a, i) => !StringComparer.Ordinal.Equals(a, ExactArguments[i])).Any();
        return ArgumentPolicy == ApprovedToolArgumentPolicy.GtkWavePreviewToken &&
            string.Equals(args[0], ExactArguments[0], StringComparison.Ordinal) &&
            Regex.IsMatch(args[1] ?? "", "\\A[0-9A-F]{64}\\z", RegexOptions.CultureInvariant);
    }
}

/// <summary>
/// Optional machine-local execution ceilings. These values can only tighten the
/// action bounds compiled into the trusted host; they never supply arguments.
/// </summary>
public sealed record ApprovedToolExecutionLimits(int MaximumDurationMilliseconds,
    int MaximumOutputBytesPerStream, int MaximumInputBytes, long MaximumArtifactBytes)
{
    public void Validate()
    {
        if (MaximumDurationMilliseconds is < 1 or > 300_000 ||
            MaximumOutputBytesPerStream is < 1 or > 8 * 1024 * 1024 ||
            MaximumInputBytes is < 1 or > 112 * 1024 * 1024 ||
            MaximumArtifactBytes is < 1 or > 64 * 1024 * 1024)
            throw new ArgumentOutOfRangeException(nameof(ApprovedToolExecutionLimits),
                "Execution limits must remain within the host hard ceilings.");
    }
}

public sealed class ApprovedToolRegistry
{
    private readonly IReadOnlyDictionary<string, ApprovedToolProvider> _providers;

    public ApprovedToolRegistry(IEnumerable<ApprovedToolProvider> providers)
    {
        Dictionary<string, ApprovedToolProvider> map = new Dictionary<string, ApprovedToolProvider>(StringComparer.Ordinal);
        foreach (ApprovedToolProvider? provider in providers ?? throw new ArgumentNullException(nameof(providers)))
        {
            if (provider is null)
                throw new ArgumentException("Null provider", nameof(providers));
            if (!map.TryAdd(provider.Id, provider))
                throw new ArgumentException("Duplicate provider ID", nameof(providers));
        }
        _providers = new ReadOnlyDictionary<string, ApprovedToolProvider>(map);
    }

    public IReadOnlyCollection<string> ProviderIds => _providers.Keys.ToArray();
    public bool TryGet(string id, out ApprovedToolProvider provider) =>
        _providers.TryGetValue(id, out provider!);
}

internal static class SafeToolPaths
{
    internal static readonly StringComparison Comparison = OperatingSystem.IsWindows()
        ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    internal static string RequireCanonicalAbsolute(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path))
            throw new ArgumentException("Absolute path required");
        string canonical = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        if (!string.Equals(Path.TrimEndingDirectorySeparator(path), canonical, Comparison))
            throw new ArgumentException("Non-canonical path not allowed");
        if (OperatingSystem.IsWindows() && (canonical.StartsWith(@"\\", StringComparison.Ordinal) ||
            canonical.StartsWith(@"\\?", StringComparison.Ordinal)))
            throw new ArgumentException("Remote and device paths not allowed");
        if (OperatingSystem.IsWindows() && canonical.AsSpan(Path.GetPathRoot(canonical)!.Length).Contains(':'))
            throw new ArgumentException("Alternate data streams are not supported");
        return canonical;
    }

    internal static bool Equal(string left, string right) => string.Equals(left, right, Comparison);

    internal static bool IsWithin(string root, string path)
    {
        string relative = Path.GetRelativePath(root, path);
        return !Path.IsPathRooted(relative) && relative != ".." &&
               !relative.StartsWith(".." + Path.DirectorySeparatorChar, Comparison);
    }

    internal static void CheckComponentsNoLinks(string path, bool directory)
    {
        string full = RequireCanonicalAbsolute(path);
        CheckNoDriveSubstitution(full);
        string root = Path.GetPathRoot(full) ?? throw new IOException("Missing volume root");
        string current = root;
        foreach (string component in full[root.Length..].Split(Path.DirectorySeparatorChar,
                     StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, component);
            FileAttributes attributes = File.GetAttributes(current);
            if ((attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Reparse point or symbolic link rejected");
        }
        FileAttributes finalAttributes = File.GetAttributes(full);
        if (((finalAttributes & FileAttributes.Directory) != 0) != directory)
            throw new IOException("Unexpected filesystem object type");
    }

    private static void CheckNoDriveSubstitution(string path)
    {
        if (!OperatingSystem.IsWindows()) return;
        string root = Path.GetPathRoot(path) ?? throw new IOException("Missing Windows path root.");
        if (root.Length < 2 || root[1] != ':')
            throw new IOException("Only local volume drive paths are permitted.");
        StringBuilder targetBuffer = new(32768);
        uint length = QueryDosDeviceW(root[..2], targetBuffer, (uint)targetBuffer.Capacity);
        if (length == 0 || length >= targetBuffer.Capacity)
        {
            int error = Marshal.GetLastWin32Error();
            throw new IOException("Could not verify the Windows drive mapping.", new System.ComponentModel.Win32Exception(error));
        }
        string target = targetBuffer.ToString();
        if (target.StartsWith("\\??\\", StringComparison.OrdinalIgnoreCase))
        {
            if (target.StartsWith("\\??\\Volume{", StringComparison.OrdinalIgnoreCase)) return;
            throw new IOException("DOS drive substitution or path alias rejected.");
        }
        const string diskPrefix = "\\Device\\HarddiskVolume";
        if (!target.StartsWith(diskPrefix, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Nonlocal or aliased Windows drive rejected.");
        int suffix = diskPrefix.Length;
        while (suffix < target.Length && char.IsAsciiDigit(target[suffix])) suffix++;
        if (suffix == diskPrefix.Length || (suffix < target.Length && target[suffix] != '\\'))
            throw new IOException("Nonlocal or aliased Windows drive rejected.");
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true,
        EntryPoint = "QueryDosDeviceW")]
    private static extern uint QueryDosDeviceW(string deviceName, StringBuilder targetPath, uint maxChars);

    internal static bool IsForbiddenExecutable(string path)
    {
        string filename = Path.GetFileName(path);
        string extension = Path.GetExtension(filename);
        return new[] { ".bat", ".cmd", ".ps1", ".psm1", ".sh", ".bash", ".zsh", ".fish",
            ".js", ".mjs", ".cjs", ".py", ".pl", ".rb", ".vbs", ".wsf", ".com", ".dll" }
            .Contains(extension, StringComparer.OrdinalIgnoreCase) ||
            new[] { "cmd", "cmd.exe", "powershell", "powershell.exe", "pwsh", "pwsh.exe",
                "sh", "bash", "zsh", "fish", "wscript.exe", "cscript.exe" }
            .Contains(filename, StringComparer.OrdinalIgnoreCase);
    }

    internal static async Task<string> HashNativeExecutableAsync(string path, CancellationToken cancellationToken)
    {
        CheckComponentsNoLinks(path, directory: false);
        await using FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            bufferSize: 65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
        if (stream.Length is < 4 or > 256L * 1024 * 1024)
            throw new IOException("Executable size outside policy");
        byte[] magic = new byte[4];
        await stream.ReadExactlyAsync(magic, cancellationToken);
        if (OperatingSystem.IsWindows())
        {
            if (magic[0] != 'M' || magic[1] != 'Z')
                throw new IOException("Only native PE executable files are permitted");
        }
        else
        {
            bool elf = magic.SequenceEqual(new byte[] { 0x7f, (byte)'E', (byte)'L', (byte)'F' });
            bool machO = magic.SequenceEqual(new byte[] { 0xfe, 0xed, 0xfa, 0xce }) ||
                         magic.SequenceEqual(new byte[] { 0xce, 0xfa, 0xed, 0xfe }) ||
                         magic.SequenceEqual(new byte[] { 0xfe, 0xed, 0xfa, 0xcf }) ||
                         magic.SequenceEqual(new byte[] { 0xcf, 0xfa, 0xed, 0xfe }) ||
                         magic.SequenceEqual(new byte[] { 0xca, 0xfe, 0xba, 0xbe });
            if (!elf && !machO)
                throw new IOException("Script/interpreter launch refused: expected native binary");
        }
        stream.Position = 0;
        return Convert.ToHexString(await System.Security.Cryptography.SHA256.HashDataAsync(stream, cancellationToken));
    }
}
