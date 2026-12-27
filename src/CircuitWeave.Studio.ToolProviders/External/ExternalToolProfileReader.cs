using System.Collections.ObjectModel;
using System.Text.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using CircuitWeave.Studio.ToolProviders;

namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>
/// Reads a user-created local tool profile.  It is deliberately separate from a
/// project and an installation report: it provides setup hints only, never an
/// approval to start a program.
/// </summary>
public sealed record ExternalToolProfile(string InstallationReportPath,
    IReadOnlyList<ExternalToolProfileEntry> Tools, GtkWaveRuntimeProfile? GtkWaveRuntime = null,
    YosysRuntimeProfile? YosysRuntime = null,
    IReadOnlyDictionary<string, ApprovedToolExecutionLimits>? ExecutionLimits = null,
    CirctRuntimeProfile? CirctRuntime = null, GraphvizRuntimeProfile? GraphvizRuntime = null,
    CirctFirtoolRuntimeProfile? CirctFirtoolRuntime = null,
    VvpRuntimeProfile? VvpRuntime = null,
    VerilatorRuntimeProfile? VerilatorRuntime = null,
    IverilogRuntimeProfile? IverilogRuntime = null,
    NextpnrIce40TargetDataProfile? NextpnrIce40TargetData = null,
    NextpnrIce40RuntimeProfile? NextpnrIce40Runtime = null,
    YosysWslRuntimeProfile? YosysWslRuntime = null,
    NextpnrWslRuntimeProfile? NextpnrWslRuntime = null,
    OpenRoadWslRuntimeProfile? OpenRoadWslRuntime = null,
    OpenRoadPowerActivityProfile? OpenRoadPowerActivity = null,
    OpenStaWslRuntimeProfile? OpenStaWslRuntime = null,
    OpenStaSampleExperimentProfile? OpenStaSampleExperiment = null);

/// <summary>Locked Linux nextpnr runtime and its complete file inventory manifest; grants no launch permission.</summary>
public sealed record NextpnrWslRuntimeProfile(string RuntimeDirectory, string LockFilePath,
    string LockFileSha256, string IdentitySha256, string ExpectedVersion = "nextpnr-ice40 0.9-3");

/// <summary>Locked OpenROAD runtime and fixed SKY130 HD experiment collateral; configuration never approves execution.</summary>
public sealed record OpenRoadWslRuntimeProfile(string Distribution, string RuntimeDirectory,
    string LockFilePath, string LockFileSha256, string IdentitySha256, string ExpectedVersion,
    string LibertyPath, string LibertySha256, string TechnologyLefPath, string TechnologyLefSha256,
    string CellLefPath, string CellLefSha256);

/// <summary>Independent standalone OpenSTA package closure; profile pins do not grant launch approval.</summary>
public sealed record OpenStaWslRuntimeProfile(string Distribution, string RuntimeDirectory,
    string LockFilePath, string LockFileSha256, string IdentitySha256, string ExpectedVersion);

/// <summary>Exact hand-authored sample STA experiment inputs; never producer lineage.</summary>
public sealed record OpenStaSampleExperimentProfile(string ArtifactId, string Top, string SourceSha256,
    string NetlistPath, string NetlistSha256, string LibertyPath, string LibertySha256,
    string SdcPath, string SdcSha256);

/// <summary>Exact local sample activity-trace pins; describes an experiment input and never approves a run.</summary>
public sealed record OpenRoadPowerActivityProfile(string ArtifactId, string Top, string SourceSha256,
    string ActivityVcdPath, string ActivityVcdSha256, string ActivityReceiptPath,
    string ActivityReceiptSha256, string IcarusTestbenchSha256);

public sealed record OpenRoadPowerActivitySnapshot(byte[] ActivityVcd, string ActivityVcdSha256,
    string ActivityReceiptSha256, string IcarusTestbenchSha256)
{
    internal ReadOnlyMemory<byte> VerifiedReceipt { get; init; }
}

public sealed record ExternalToolProfileEntry(string Id, string Version,
    string ExecutablePath, string ExecutableSha256);

/// <summary>Saved GTKWave direct runtime DLL inventory; not launch approval.</summary>
public sealed record GtkWaveRuntimeProfile(string LibraryDirectory,
    IReadOnlyDictionary<string, string> FileSha256, string IdentitySha256);

/// <summary>Saved fixed Yosys executable/dependency inventory; not execution permission.</summary>
public sealed record YosysRuntimeProfile(string LibraryDirectory,
    IReadOnlyDictionary<string, string> FileSha256, string IdentitySha256,
    string? ExpectedVersion = null);

/// <summary>Saved CIRCT opt executable and direct bin DLL inventory; not launch approval.</summary>
public sealed record CirctRuntimeProfile(string LibraryDirectory,
    IReadOnlyDictionary<string, string> FileSha256, string IdentitySha256);

/// <summary>Saved separate firtool.exe and direct bin DLL inventory; never launch approval or full loader closure.</summary>
public sealed record CirctFirtoolRuntimeProfile(string LibraryDirectory,
    IReadOnlyDictionary<string, string> FileSha256, string IdentitySha256);

/// <summary>Saved vvp executable and fixed runtime dependency map; not simulation approval.</summary>
public sealed record VvpRuntimeProfile(string BinDirectory, string LibraryDirectory,
    IReadOnlyDictionary<string, string> FileSha256, string IdentitySha256, string ExpectedVersion);

/// <summary>Saved Verilator executable plus direct suite-bin/lib DLL inventory; not loader closure or source approval.</summary>
public sealed record VerilatorRuntimeProfile(string BinDirectory, string LibraryDirectory,
    IReadOnlyDictionary<string, string> FileSha256, string IdentitySha256, string ExpectedVersion);

/// <summary>Saved Icarus package support-tree identity for fixed version and compile-only actions.</summary>
public sealed record IverilogRuntimeProfile(string SuiteRoot,
    IReadOnlyDictionary<string, string> FileSha256, string IdentitySha256, string ExpectedVersion);

/// <summary>Candidate iCE40 HX8K data hashes; not target admission or runtime qualification.</summary>
public sealed class NextpnrIce40TargetDataProfile
{
    public NextpnrIce40TargetDataProfile(string iceboxDirectory,
        IReadOnlyDictionary<string, string> fileSha256, string identitySha256)
    {
        ArgumentNullException.ThrowIfNull(fileSha256);
        SortedDictionary<string, string> copy = new(StringComparer.Ordinal);
        foreach (KeyValuePair<string, string> pin in fileSha256)
            copy.Add(pin.Key, pin.Value);
        IceboxDirectory = iceboxDirectory;
        FileSha256 = new ReadOnlyDictionary<string, string>(copy);
        IdentitySha256 = identitySha256;
    }

    public string IceboxDirectory { get; }
    public IReadOnlyDictionary<string, string> FileSha256 { get; }
    public string IdentitySha256 { get; }
}

/// <summary>Saved static nextpnr executable/DLL import closure; no plugin or execution authority.</summary>
public sealed class NextpnrIce40RuntimeProfile
{
    public NextpnrIce40RuntimeProfile(string suiteRoot,
        IReadOnlyDictionary<string, string> fileSha256, string identitySha256,
        string pythonLibraryDirectory, string pythonTreeIdentitySha256, int pythonFileCount, long pythonTotalBytes)
    {
        ArgumentNullException.ThrowIfNull(fileSha256);
        SuiteRoot = suiteRoot;
        SortedDictionary<string, string> copy = new(StringComparer.Ordinal);
        foreach (KeyValuePair<string, string> pin in fileSha256) copy.Add(pin.Key, pin.Value);
        FileSha256 = new ReadOnlyDictionary<string, string>(copy);
        IdentitySha256 = identitySha256;
        PythonLibraryDirectory = pythonLibraryDirectory;
        PythonTreeIdentitySha256 = pythonTreeIdentitySha256;
        PythonFileCount = pythonFileCount;
        PythonTotalBytes = pythonTotalBytes;
    }

    public string SuiteRoot { get; }
    public IReadOnlyDictionary<string, string> FileSha256 { get; }
    public string IdentitySha256 { get; }
    public string PythonLibraryDirectory { get; }
    public string PythonTreeIdentitySha256 { get; }
    public int PythonFileCount { get; }
    public long PythonTotalBytes { get; }
}

/// <summary>Saved bounded Graphviz executable, direct-bin DLL and GVBINDIR observation; not launch approval or full loader closure.</summary>
public sealed record GraphvizRuntimeProfile(string PluginDirectory,
    IReadOnlyDictionary<string, string> FileSha256, string IdentitySha256);

public static class ExternalToolProfileReader
{
    public const int MaximumBytes = 128 * 1024;
    public const string Schema = "circuitweave.studio.external-tools-profile/v1";

    /// <summary>Match a captured observation to a local profile entry; this is not execution approval.</summary>
    public static bool MatchesObservation(ExternalToolProfileEntry entry, string expectedId,
        DeclaredExecutableObservation observation)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(observation);
        return string.Equals(entry.Id, expectedId, StringComparison.Ordinal) &&
            string.Equals(entry.ExecutablePath, observation.Path, OperatingSystem.IsWindows()
                ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) &&
            entry.ExecutableSha256 is { Length: 64 } && observation.Sha256 is { Length: 64 } &&
            entry.ExecutableSha256.All(Uri.IsHexDigit) && observation.Sha256.All(Uri.IsHexDigit) &&
            System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
                Convert.FromHexString(entry.ExecutableSha256), Convert.FromHexString(observation.Sha256));
    }

    public static async Task<ExternalToolProfile> ReadAsync(string profilePath,
        CancellationToken token = default)
    {
        string path = SafeToolPaths.RequireCanonicalAbsolute(profilePath);
        if (OperatingSystem.IsWindows() && new DriveInfo(Path.GetPathRoot(path)!).DriveType == DriveType.Network)
            throw new IOException("Network drives are not supported.");
        SafeToolPaths.CheckComponentsNoLinks(path, directory: false);
        await using FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
        if (stream.Length is < 1 or > MaximumBytes) throw new InvalidDataException("Tool profile exceeds the allowed size.");
        long expectedLength = stream.Length;
        byte[] bytes = new byte[checked((int)expectedLength)];
        await stream.ReadExactlyAsync(bytes, token);
        if (stream.Length != expectedLength || stream.ReadByte() != -1)
            throw new InvalidDataException("Tool profile changed while reading.");
        using JsonDocument json = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 12 });
        JsonElement root = json.RootElement;
        static void RejectDuplicateProperties(JsonElement element)
        {
            if (element.ValueKind != JsonValueKind.Object) return;
            HashSet<string> names = new HashSet<string>(StringComparer.Ordinal);
            foreach (JsonProperty property in element.EnumerateObject())
                if (!names.Add(property.Name)) throw new InvalidDataException("Duplicate tool profile field: " + property.Name);
        }
        static void RejectUnknownProperties(JsonElement element, params string[] allowed)
        {
            HashSet<string> names = new HashSet<string>(allowed, StringComparer.Ordinal);
            foreach (JsonProperty property in element.EnumerateObject())
                if (!names.Contains(property.Name)) throw new InvalidDataException("Unknown tool profile field: " + property.Name);
        }
        RejectDuplicateProperties(root);
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("schema", out JsonElement schema) || schema.ValueKind != JsonValueKind.String || schema.GetString() != Schema ||
            !root.TryGetProperty("installationReport", out JsonElement report) || report.ValueKind != JsonValueKind.String ||
            !root.TryGetProperty("tools", out JsonElement tools) || tools.ValueKind != JsonValueKind.Array ||
            tools.GetArrayLength() > 32)
            throw new InvalidDataException("Invalid external tool profile.");
        RejectUnknownProperties(root, "schema", "installationReport", "tools", "generatedUtc", "gtkWaveRuntime", "yosysRuntime", "yosysWslRuntime", "nextpnrWslRuntime", "openroadWslRuntime", "openroadPowerActivity", "openStaWslRuntime", "openStaSampleExperiment", "circtRuntime", "circtFirtoolRuntime", "graphvizRuntime", "vvpRuntime", "verilatorRuntime", "iverilogRuntime", "nextpnrIce40TargetData", "nextpnrIce40Runtime", "executionLimits");

        List<ExternalToolProfileEntry> result = new List<ExternalToolProfileEntry>();
        HashSet<string> ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (JsonElement item in tools.EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            if (item.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Invalid tool profile entry.");
            RejectDuplicateProperties(item);
            RejectUnknownProperties(item, "id", "version", "executable", "sha256");
            string Required(string name)
            {
                if (!item.TryGetProperty(name, out JsonElement value) || value.ValueKind != JsonValueKind.String ||
                    value.GetString() is not { Length: > 0 and <= 4096 } text) throw new InvalidDataException("Invalid tool profile field: " + name);
                return text;
            }
            string id = Required("id");
            string version = Required("version");
            string executable = SafeToolPaths.RequireCanonicalAbsolute(Required("executable"));
            string sha256 = Required("sha256");
            if (!System.Text.RegularExpressions.Regex.IsMatch(id, "\\A[A-Za-z][A-Za-z0-9._-]{0,63}\\z") ||
                !System.Text.RegularExpressions.Regex.IsMatch(version, "\\A[A-Za-z0-9][A-Za-z0-9._+-]{0,63}\\z") ||
                !System.Text.RegularExpressions.Regex.IsMatch(sha256, "\\A[0-9a-fA-F]{64}\\z") || !ids.Add(id))
                throw new InvalidDataException("Invalid or duplicate tool profile entry.");
            if (id.Equals("circt", StringComparison.OrdinalIgnoreCase) &&
                !Path.GetFileName(executable).Equals("circt-opt.exe", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The circt profile ID is pinned to circt-opt.exe; other CIRCT tools need distinct IDs.");
            if (id.Equals("circt-firtool", StringComparison.OrdinalIgnoreCase) &&
                !Path.GetFileName(executable).Equals("firtool.exe", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The circt-firtool profile ID is pinned only to firtool.exe.");
            if (id.Equals("vvp", StringComparison.OrdinalIgnoreCase) &&
                !Path.GetFileName(executable).Equals("vvp.exe", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The vvp profile ID is pinned only to vvp.exe.");
            if (id.Equals("iverilog", StringComparison.OrdinalIgnoreCase) &&
                !Path.GetFileName(executable).Equals("iverilog.exe", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The iverilog inventory ID is pinned only to iverilog.exe.");
            if (id.Equals("nextpnr-ice40", StringComparison.OrdinalIgnoreCase) &&
                !Path.GetFileName(executable).Equals("nextpnr-ice40.exe", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The nextpnr-ice40 inventory ID is pinned only to nextpnr-ice40.exe.");
            if (id.Equals("verible-format", StringComparison.OrdinalIgnoreCase) &&
                !Path.GetFileName(executable).Equals("verible-verilog-format.exe", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The verible-format profile ID is pinned to verible-verilog-format.exe.");
            result.Add(new ExternalToolProfileEntry(id, version, executable, sha256.ToUpperInvariant()));
        }
        GtkWaveRuntimeProfile? gtkWaveRuntime = null;
        if (root.TryGetProperty("gtkWaveRuntime", out JsonElement runtime))
        {
            if (runtime.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Invalid GTKWave runtime profile.");
            RejectDuplicateProperties(runtime);
            RejectUnknownProperties(runtime, "libraryDirectory", "identitySha256", "fileSha256");
            if (!runtime.TryGetProperty("libraryDirectory", out JsonElement libraryElement) || libraryElement.ValueKind != JsonValueKind.String ||
                !runtime.TryGetProperty("identitySha256", out JsonElement identityElement) || identityElement.ValueKind != JsonValueKind.String ||
                !runtime.TryGetProperty("fileSha256", out JsonElement filesElement) || filesElement.ValueKind != JsonValueKind.Object ||
                filesElement.EnumerateObject().Count() is < 2 or > 1025)
                throw new InvalidDataException("Invalid GTKWave runtime profile fields.");
            string library = SafeToolPaths.RequireCanonicalAbsolute(libraryElement.GetString()!);
            string identity = identityElement.GetString()!;
            if (!System.Text.RegularExpressions.Regex.IsMatch(identity, "\\A[0-9a-fA-F]{64}\\z"))
                throw new InvalidDataException("Invalid GTKWave runtime identity hash.");
            SortedDictionary<string, string> files = new SortedDictionary<string, string>(StringComparer.Ordinal);
            HashSet<string> fileNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (JsonProperty file in filesElement.EnumerateObject())
            {
                if (file.Value.ValueKind != JsonValueKind.String || file.Value.GetString() is not { } hash ||
                    !System.Text.RegularExpressions.Regex.IsMatch(hash, "\\A[0-9a-fA-F]{64}\\z") ||
                    !(file.Name == "bin/gtkwave.exe" || IsRuntimeDllKey(file.Name)) || !fileNames.Add(file.Name) ||
                    !files.TryAdd(file.Name, hash.ToUpperInvariant()))
                    throw new InvalidDataException("Invalid GTKWave runtime DLL pin.");
            }
            ExternalToolProfileEntry? executablePin = result.SingleOrDefault(x => x.Id.Equals("gtkwave", StringComparison.OrdinalIgnoreCase));
            if (executablePin is null || !files.TryGetValue("bin/gtkwave.exe", out string? executableHash) ||
                !string.Equals(Path.GetFileName(executablePin.ExecutablePath), "gtkwave.exe", StringComparison.OrdinalIgnoreCase) ||
                !CryptographicOperations.FixedTimeEquals(Convert.FromHexString(executablePin.ExecutableSha256), Convert.FromHexString(executableHash)))
                throw new InvalidDataException("GTKWave runtime must match a gtkwave executable pin.");
            string canonical = string.Join('\n', files.Select(x => x.Key + ":" + x.Value)) + "\n";
            byte[] expectedIdentity = SHA256.HashData(Encoding.UTF8.GetBytes(canonical));
            if (!CryptographicOperations.FixedTimeEquals(expectedIdentity, Convert.FromHexString(identity)))
                throw new InvalidDataException("GTKWave runtime identity does not match its file hashes.");
            gtkWaveRuntime = new GtkWaveRuntimeProfile(library, files, identity.ToUpperInvariant());
        }
        YosysRuntimeProfile? yosysRuntime = null;
        if (root.TryGetProperty("yosysRuntime", out JsonElement yosys))
        {
            if (yosys.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Invalid Yosys runtime profile.");
            RejectDuplicateProperties(yosys);
            RejectUnknownProperties(yosys, "libraryDirectory", "identitySha256", "fileSha256", "expectedVersion");
            if (!yosys.TryGetProperty("libraryDirectory", out JsonElement libraryElement) || libraryElement.ValueKind != JsonValueKind.String ||
                !yosys.TryGetProperty("identitySha256", out JsonElement identityElement) || identityElement.ValueKind != JsonValueKind.String ||
                !yosys.TryGetProperty("fileSha256", out JsonElement filesElement) || filesElement.ValueKind != JsonValueKind.Object ||
                filesElement.EnumerateObject().Count() != 9)
                throw new InvalidDataException("Invalid Yosys runtime profile fields.");
            string library = SafeToolPaths.RequireCanonicalAbsolute(libraryElement.GetString()!);
            string identity = identityElement.GetString()!;
            if (!System.Text.RegularExpressions.Regex.IsMatch(identity, "\\A[0-9a-fA-F]{64}\\z"))
                throw new InvalidDataException("Invalid Yosys runtime identity hash.");
            HashSet<string> allowedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "yosys.exe", "libgcc_s_seh-1.dll", "libwinpthread-1.dll", "libstdc++-6.dll", "libffi-8.dll",
                "libreadline8.dll", "libtermcap-0.dll", "tcl86.dll", "zlib1.dll"
            };
            SortedDictionary<string, string> files = new SortedDictionary<string, string>(StringComparer.Ordinal);
            HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (JsonProperty file in filesElement.EnumerateObject())
            {
                if (file.Value.ValueKind != JsonValueKind.String || file.Value.GetString() is not { } hash ||
                    !System.Text.RegularExpressions.Regex.IsMatch(hash, "\\A[0-9a-fA-F]{64}\\z") ||
                    !allowedNames.Contains(file.Name) || !names.Add(file.Name) || !files.TryAdd(file.Name, hash.ToUpperInvariant()))
                    throw new InvalidDataException("Invalid Yosys runtime file pin.");
            }
            ExternalToolProfileEntry? yosysPin = result.SingleOrDefault(x => x.Id.Equals("oss-cad-suite", StringComparison.OrdinalIgnoreCase));
            if (yosysPin is null || !files.TryGetValue("yosys.exe", out string? exeHash) ||
                !string.Equals(Path.GetFileName(yosysPin.ExecutablePath), "yosys.exe", StringComparison.OrdinalIgnoreCase) ||
                !CryptographicOperations.FixedTimeEquals(Convert.FromHexString(yosysPin.ExecutableSha256), Convert.FromHexString(exeHash)))
                throw new InvalidDataException("Yosys runtime must match the oss-cad-suite executable pin.");
            string canonical = string.Join('\n', files.Select(x => x.Key + ":" + x.Value)) + "\n";
            if (!CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.ASCII.GetBytes(canonical)),
                    Convert.FromHexString(identity)))
                throw new InvalidDataException("Yosys runtime identity does not match its file hashes.");
            string? expectedVersion = null;
            if (yosys.TryGetProperty("expectedVersion", out JsonElement versionElement))
            {
                if (versionElement.ValueKind != JsonValueKind.String || versionElement.GetString() is not { Length: > 0 and <= 64 } version ||
                    !System.Text.RegularExpressions.Regex.IsMatch(version, "\\A[A-Za-z0-9][A-Za-z0-9._+-]{0,63}\\z"))
                    throw new InvalidDataException("Invalid Yosys expected version.");
                expectedVersion = version;
            }
            yosysRuntime = new YosysRuntimeProfile(library, files, identity.ToUpperInvariant(), expectedVersion);
        }
        YosysWslRuntimeProfile? yosysWslRuntime = null;
        if (root.TryGetProperty("yosysWslRuntime", out JsonElement yosysWsl))
        {
            if (yosysWsl.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("Invalid WSL Yosys runtime profile.");
            RejectDuplicateProperties(yosysWsl);
            RejectUnknownProperties(yosysWsl, "distribution", "runtimeDirectory", "expectedVersionOutput", "identitySha256", "fileSha256");
            string RequiredText(string name, int maxLength)
            {
                if (!yosysWsl.TryGetProperty(name, out JsonElement value) || value.ValueKind != JsonValueKind.String ||
                    value.GetString() is not { Length: > 0 } text || text.Length > maxLength)
                    throw new InvalidDataException("Invalid WSL Yosys runtime field: " + name);
                return text;
            }
            string distribution = RequiredText("distribution", 64);
            string runtimeDirectory = SafeToolPaths.RequireCanonicalAbsolute(RequiredText("runtimeDirectory", 4096));
            string expectedVersion = RequiredText("expectedVersionOutput", 128);
            string identity = RequiredText("identitySha256", 64);
            if (!yosysWsl.TryGetProperty("fileSha256", out JsonElement filesElement) ||
                filesElement.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("Invalid WSL Yosys runtime file inventory.");
            int fileCount = filesElement.EnumerateObject().Count();
            if (fileCount != YosysWslRuntimeSnapshot.RequiredFileKeys.Count &&
                fileCount != YosysWslRuntimeSnapshot.RequiredFileKeys.Count +
                    YosysWslRuntimeSnapshot.OptionalFileKeys.Count)
                throw new InvalidDataException("Invalid WSL Yosys runtime file inventory.");
            RejectDuplicateProperties(filesElement);
            SortedDictionary<string, string> files = new(StringComparer.Ordinal);
            foreach (JsonProperty file in filesElement.EnumerateObject())
            {
                if (file.Value.ValueKind != JsonValueKind.String || file.Value.GetString() is not { } hash ||
                    !Regex.IsMatch(hash, @"\A[0-9a-fA-F]{64}\z", RegexOptions.CultureInvariant) ||
                    !files.TryAdd(file.Name, hash.ToUpperInvariant()))
                    throw new InvalidDataException("Invalid WSL Yosys runtime file pin.");
            }
            YosysWslRuntimeProfile candidate = new(distribution, runtimeDirectory, expectedVersion, files,
                identity.ToUpperInvariant());
            YosysWslRuntimeSnapshot.ValidateProfile(candidate);
            yosysWslRuntime = candidate;
        }
        NextpnrWslRuntimeProfile? nextpnrWslRuntime = null;
        if (root.TryGetProperty("nextpnrWslRuntime", out JsonElement nextpnrWsl))
        {
            if (nextpnrWsl.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("Invalid WSL nextpnr runtime profile.");
            RejectDuplicateProperties(nextpnrWsl);
            RejectUnknownProperties(nextpnrWsl, "runtimeDirectory", "lockFilePath", "lockFileSha256", "identitySha256", "expectedVersion");
            string RequiredNextpnrText(string name, int maximum)
            {
                if (!nextpnrWsl.TryGetProperty(name, out JsonElement value) || value.ValueKind != JsonValueKind.String ||
                    value.GetString() is not { Length: > 0 } text || text.Length > maximum)
                    throw new InvalidDataException("Invalid WSL nextpnr profile field: " + name);
                return text;
            }
            string runtimeDirectory = SafeToolPaths.RequireCanonicalAbsolute(RequiredNextpnrText("runtimeDirectory", 4096));
            string lockPath = SafeToolPaths.RequireCanonicalAbsolute(RequiredNextpnrText("lockFilePath", 4096));
            string lockSha = RequiredNextpnrText("lockFileSha256", 64);
            string identity = RequiredNextpnrText("identitySha256", 64);
            string expectedVersion = RequiredNextpnrText("expectedVersion", 64);
            if (!Regex.IsMatch(lockSha, @"\A[0-9a-fA-F]{64}\z") ||
                !Regex.IsMatch(identity, @"\A[0-9a-fA-F]{64}\z") ||
                expectedVersion != "nextpnr-ice40 0.9-3")
                throw new InvalidDataException("Invalid WSL nextpnr identity or version pin.");
            nextpnrWslRuntime = new(runtimeDirectory, lockPath, lockSha.ToUpperInvariant(),
                identity.ToUpperInvariant(), expectedVersion);
        }
        OpenRoadWslRuntimeProfile? openRoadWslRuntime = null;
        if (root.TryGetProperty("openroadWslRuntime", out JsonElement openRoadWsl))
        {
            if (openRoadWsl.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("Invalid WSL OpenROAD runtime profile.");
            RejectDuplicateProperties(openRoadWsl);
            RejectUnknownProperties(openRoadWsl, "distribution", "runtimeDirectory", "lockFilePath",
                "lockFileSha256", "identitySha256", "expectedVersion", "libertyPath", "libertySha256",
                "technologyLefPath", "technologyLefSha256", "cellLefPath", "cellLefSha256");
            string RequiredOpenRoadText(string name, int maximum)
            {
                if (!openRoadWsl.TryGetProperty(name, out JsonElement value) ||
                    value.ValueKind != JsonValueKind.String || value.GetString() is not { Length: > 0 } text ||
                    text.Length > maximum)
                    throw new InvalidDataException("Invalid WSL OpenROAD profile field: " + name);
                return text;
            }
            string distribution = RequiredOpenRoadText("distribution", 64);
            string runtimeDirectory = SafeToolPaths.RequireCanonicalAbsolute(RequiredOpenRoadText("runtimeDirectory", 4096));
            string lockPath = SafeToolPaths.RequireCanonicalAbsolute(RequiredOpenRoadText("lockFilePath", 4096));
            string lockSha = RequiredOpenRoadText("lockFileSha256", 64);
            string identity = RequiredOpenRoadText("identitySha256", 64);
            string version = RequiredOpenRoadText("expectedVersion", 64);
            string libertyPath = SafeToolPaths.RequireCanonicalAbsolute(RequiredOpenRoadText("libertyPath", 4096));
            string libertySha = RequiredOpenRoadText("libertySha256", 64);
            string techLefPath = SafeToolPaths.RequireCanonicalAbsolute(RequiredOpenRoadText("technologyLefPath", 4096));
            string techLefSha = RequiredOpenRoadText("technologyLefSha256", 64);
            string cellLefPath = SafeToolPaths.RequireCanonicalAbsolute(RequiredOpenRoadText("cellLefPath", 4096));
            string cellLefSha = RequiredOpenRoadText("cellLefSha256", 64);
            string[] hashes = [lockSha, identity, libertySha, techLefSha, cellLefSha];
            if (distribution != "Ubuntu-24.04" || version != "26Q2-1164-g08f67ee5ec" ||
                hashes.Any(hash => !Regex.IsMatch(hash, @"\A[0-9a-fA-F]{64}\z", RegexOptions.CultureInvariant)))
                throw new InvalidDataException("OpenROAD WSL runtime must match the pinned Ubuntu 24.04 experiment identity.");
            openRoadWslRuntime = new(distribution, runtimeDirectory, lockPath, lockSha.ToUpperInvariant(),
                identity.ToUpperInvariant(), version, libertyPath, libertySha.ToUpperInvariant(),
                techLefPath, techLefSha.ToUpperInvariant(), cellLefPath, cellLefSha.ToUpperInvariant());
        }
        OpenStaWslRuntimeProfile? openStaWslRuntime = null;
        if (root.TryGetProperty("openStaWslRuntime", out JsonElement openStaRuntime))
        {
            if (openStaRuntime.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Invalid WSL OpenSTA runtime profile.");
            RejectDuplicateProperties(openStaRuntime);
            RejectUnknownProperties(openStaRuntime, "distribution", "runtimeDirectory", "lockFilePath", "lockFileSha256", "identitySha256", "expectedVersion");
            string ReadStaRuntime(string name, int maximum)
            {
                if (!openStaRuntime.TryGetProperty(name, out JsonElement value) || value.ValueKind != JsonValueKind.String ||
                    value.GetString() is not { Length: > 0 } text || text.Length > maximum)
                    throw new InvalidDataException("Invalid WSL OpenSTA profile field: " + name);
                return text;
            }
            string distribution = ReadStaRuntime("distribution", 64);
            string runtimeDirectory = SafeToolPaths.RequireCanonicalAbsolute(ReadStaRuntime("runtimeDirectory", 4096));
            string lockPath = SafeToolPaths.RequireCanonicalAbsolute(ReadStaRuntime("lockFilePath", 4096));
            string lockSha = ReadStaRuntime("lockFileSha256", 64).ToUpperInvariant();
            string identity = ReadStaRuntime("identitySha256", 64).ToUpperInvariant();
            string version = ReadStaRuntime("expectedVersion", 32);
            if (distribution != "Ubuntu-24.04" || version != "3.1.0" ||
                lockSha != OpenStaWslRuntimeSnapshot.ExpectedLockSha256 ||
                identity != OpenStaWslRuntimeSnapshot.ExpectedRuntimeIdentitySha256)
                throw new InvalidDataException("OpenSTA runtime profile differs from the fixed standalone runtime lock.");
            openStaWslRuntime = new(distribution, runtimeDirectory, lockPath, lockSha, identity, version);
        }
        OpenStaSampleExperimentProfile? openStaSampleExperiment = null;
        if (root.TryGetProperty("openStaSampleExperiment", out JsonElement staExperiment))
        {
            if (staExperiment.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Invalid OpenSTA sample experiment profile.");
            RejectDuplicateProperties(staExperiment);
            RejectUnknownProperties(staExperiment, "artifactId", "top", "sourceSha256", "netlistPath", "netlistSha256", "libertyPath", "libertySha256", "sdcPath", "sdcSha256");
            string ReadStaExperiment(string name, int maximum)
            {
                if (!staExperiment.TryGetProperty(name, out JsonElement value) || value.ValueKind != JsonValueKind.String ||
                    value.GetString() is not { Length: > 0 } text || text.Length > maximum)
                    throw new InvalidDataException("Invalid OpenSTA experiment field: " + name);
                return text;
            }
            string artifactId = ReadStaExperiment("artifactId", 64);
            string top = ReadStaExperiment("top", 128);
            string sourceSha = ReadStaExperiment("sourceSha256", 64).ToUpperInvariant();
            string netlistPath = SafeToolPaths.RequireCanonicalAbsolute(ReadStaExperiment("netlistPath", 4096));
            string netlistSha = ReadStaExperiment("netlistSha256", 64).ToUpperInvariant();
            string libertyPath = SafeToolPaths.RequireCanonicalAbsolute(ReadStaExperiment("libertyPath", 4096));
            string libertySha = ReadStaExperiment("libertySha256", 64).ToUpperInvariant();
            string sdcPath = SafeToolPaths.RequireCanonicalAbsolute(ReadStaExperiment("sdcPath", 4096));
            string sdcSha = ReadStaExperiment("sdcSha256", 64).ToUpperInvariant();
            if (artifactId != "scalar_addw.sample.sv" || top != "scalar_addw_preview" ||
                sourceSha != "DDA2DA1CF022C84A18C56BA05DBB85DFBCB8372ACB9110C3537878133D3F4ED4" ||
                netlistSha != "2FED2ACC16409746AE071B98611647775A81CDF190869AB11D02C6319A838A34" ||
                libertySha != "EC0E1067A35C8BF20B11E58D1E8AC53326067E4DAC84A125CC1B917A3518D0D9" ||
                sdcSha != "2F10047CF7231ACFD4C7679245B9BA0B048DB832FCC20C0720A11B2A92D445A8")
                throw new InvalidDataException("OpenSTA sample experiment differs from its pinned artifact/top/source/netlist/Liberty/SDC identity.");
            openStaSampleExperiment = new(artifactId, top, sourceSha, netlistPath, netlistSha, libertyPath, libertySha, sdcPath, sdcSha);
        }
        OpenRoadPowerActivityProfile? openRoadPowerActivity = null;
        if (root.TryGetProperty("openroadPowerActivity", out JsonElement powerActivity))
        {
            if (powerActivity.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("Invalid OpenROAD power activity profile.");
            RejectDuplicateProperties(powerActivity);
            RejectUnknownProperties(powerActivity, "artifactId", "top", "sourceSha256", "activityVcdPath",
                "activityVcdSha256", "activityReceiptPath", "activityReceiptSha256", "icarusTestbenchSha256");
            string RequiredPowerText(string name, int maximum)
            {
                if (!powerActivity.TryGetProperty(name, out JsonElement value) || value.ValueKind != JsonValueKind.String ||
                    value.GetString() is not { Length: > 0 } text || text.Length > maximum)
                    throw new InvalidDataException("Invalid OpenROAD power activity profile field: " + name);
                return text;
            }
            string artifactId = RequiredPowerText("artifactId", 64);
            string top = RequiredPowerText("top", 128);
            string sourceSha = RequiredPowerText("sourceSha256", 64).ToUpperInvariant();
            string vcdPath = SafeToolPaths.RequireCanonicalAbsolute(RequiredPowerText("activityVcdPath", 4096));
            string vcdSha = RequiredPowerText("activityVcdSha256", 64).ToUpperInvariant();
            string receiptPath = SafeToolPaths.RequireCanonicalAbsolute(RequiredPowerText("activityReceiptPath", 4096));
            string receiptSha = RequiredPowerText("activityReceiptSha256", 64).ToUpperInvariant();
            string testbenchSha = RequiredPowerText("icarusTestbenchSha256", 64).ToUpperInvariant();
            if (artifactId != CorePowerActivityExperimentPins.ArtifactId || top != CorePowerActivityExperimentPins.Top ||
                sourceSha != CorePowerActivityExperimentPins.SourceSha256 ||
                vcdSha != CorePowerActivityExperimentPins.ActivityVcdSha256 ||
                receiptSha != CorePowerActivityExperimentPins.ActivityReceiptSha256 ||
                testbenchSha != CorePowerActivityExperimentPins.IcarusTestbenchSha256)
                throw new InvalidDataException("OpenROAD power activity profile differs from the fixed Core candidate experiment pins.");
            openRoadPowerActivity = new(artifactId, top, sourceSha, vcdPath, vcdSha, receiptPath, receiptSha, testbenchSha);
        }
        CirctRuntimeProfile? circtRuntime = null;
        if (root.TryGetProperty("circtRuntime", out JsonElement circt))
        {
            if (circt.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Invalid CIRCT runtime profile.");
            RejectDuplicateProperties(circt);
            RejectUnknownProperties(circt, "libraryDirectory", "identitySha256", "fileSha256");
            if (!circt.TryGetProperty("libraryDirectory", out JsonElement libraryElement) || libraryElement.ValueKind != JsonValueKind.String ||
                !circt.TryGetProperty("identitySha256", out JsonElement identityElement) || identityElement.ValueKind != JsonValueKind.String ||
                !circt.TryGetProperty("fileSha256", out JsonElement filesElement) || filesElement.ValueKind != JsonValueKind.Object ||
                filesElement.EnumerateObject().Count() is < 1 or > 33)
                throw new InvalidDataException("Invalid CIRCT runtime profile fields.");
            string library = SafeToolPaths.RequireCanonicalAbsolute(libraryElement.GetString()!);
            string identity = identityElement.GetString()!;
            if (!Regex.IsMatch(identity, "\\A[0-9a-fA-F]{64}\\z"))
                throw new InvalidDataException("Invalid CIRCT runtime identity hash.");
            SortedDictionary<string, string> files = new(StringComparer.Ordinal);
            HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
            foreach (JsonProperty file in filesElement.EnumerateObject())
            {
                if (file.Value.ValueKind != JsonValueKind.String || file.Value.GetString() is not { } hash ||
                    !Regex.IsMatch(hash, "\\A[0-9a-fA-F]{64}\\z") ||
                    !(file.Name.Equals("circt-opt.exe", StringComparison.OrdinalIgnoreCase) ||
                      (file.Name.Length is > 4 and <= 128 && file.Name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) &&
                       file.Name.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-' or '+'))) ||
                    !names.Add(file.Name) || !files.TryAdd(file.Name, hash.ToUpperInvariant()))
                    throw new InvalidDataException("Invalid CIRCT executable or runtime DLL pin.");
            }
            ExternalToolProfileEntry? circtPin = result.SingleOrDefault(x => x.Id.Equals("circt", StringComparison.OrdinalIgnoreCase));
            if (circtPin is null || !files.TryGetValue("circt-opt.exe", out string? exeHash) ||
                !string.Equals(Path.GetFileName(circtPin.ExecutablePath), "circt-opt.exe", StringComparison.OrdinalIgnoreCase) ||
                !SamePath(Path.GetDirectoryName(circtPin.ExecutablePath)!, library) ||
                !CryptographicOperations.FixedTimeEquals(Convert.FromHexString(circtPin.ExecutableSha256), Convert.FromHexString(exeHash)))
                throw new InvalidDataException("CIRCT runtime must match the circt executable pin and bin directory.");
            if (!CryptographicOperations.FixedTimeEquals(Convert.FromHexString(CirctRuntimeSnapshot.ComputeIdentity(files)),
                    Convert.FromHexString(identity)))
                throw new InvalidDataException("CIRCT runtime identity does not match its file hashes.");
            circtRuntime = new CirctRuntimeProfile(library, files, identity.ToUpperInvariant());
        }
        CirctFirtoolRuntimeProfile? circtFirtoolRuntime = null;
        if (root.TryGetProperty("circtFirtoolRuntime", out JsonElement firtoolJson))
        {
            if (firtoolJson.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Invalid CIRCT firtool runtime profile.");
            RejectDuplicateProperties(firtoolJson);
            RejectUnknownProperties(firtoolJson, "libraryDirectory", "identitySha256", "fileSha256");
            if (!firtoolJson.TryGetProperty("libraryDirectory", out JsonElement libraryElement) || libraryElement.ValueKind != JsonValueKind.String ||
                !firtoolJson.TryGetProperty("identitySha256", out JsonElement identityElement) || identityElement.ValueKind != JsonValueKind.String ||
                !firtoolJson.TryGetProperty("fileSha256", out JsonElement filesElement) || filesElement.ValueKind != JsonValueKind.Object ||
                filesElement.EnumerateObject().Count() is < 1 or > CirctFirtoolRuntimeSnapshot.MaximumFiles)
                throw new InvalidDataException("Invalid CIRCT firtool runtime profile fields.");
            string library = SafeToolPaths.RequireCanonicalAbsolute(libraryElement.GetString()!);
            string identity = identityElement.GetString()!;
            if (!Regex.IsMatch(identity, "\\A[0-9a-fA-F]{64}\\z"))
                throw new InvalidDataException("Invalid CIRCT firtool runtime identity hash.");
            SortedDictionary<string, string> files = new(StringComparer.Ordinal);
            HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
            foreach (JsonProperty file in filesElement.EnumerateObject())
            {
                bool executableKey = file.Name.Equals("firtool.exe", StringComparison.OrdinalIgnoreCase);
                bool dllKey = file.Name.Length is > 4 and <= 128 &&
                    file.Name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) &&
                    file.Name.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-' or '+');
                if (file.Value.ValueKind != JsonValueKind.String || file.Value.GetString() is not { } hash ||
                    !Regex.IsMatch(hash, "\\A[0-9a-fA-F]{64}\\z") || !(executableKey || dllKey) ||
                    !names.Add(file.Name) || !files.TryAdd(file.Name, hash.ToUpperInvariant()))
                    throw new InvalidDataException("Invalid CIRCT firtool executable or runtime DLL pin.");
            }
            ExternalToolProfileEntry? firtoolPin = result.SingleOrDefault(x => x.Id.Equals("circt-firtool", StringComparison.OrdinalIgnoreCase));
            if (firtoolPin is null || !files.TryGetValue("firtool.exe", out string? exeHash) ||
                !Path.GetFileName(firtoolPin.ExecutablePath).Equals("firtool.exe", StringComparison.OrdinalIgnoreCase) ||
                !SamePath(Path.GetDirectoryName(firtoolPin.ExecutablePath)!, library) ||
                !CryptographicOperations.FixedTimeEquals(Convert.FromHexString(firtoolPin.ExecutableSha256), Convert.FromHexString(exeHash)))
                throw new InvalidDataException("CIRCT firtool runtime must match the separate circt-firtool executable pin.");
            if (!CryptographicOperations.FixedTimeEquals(Convert.FromHexString(CirctFirtoolRuntimeSnapshot.ComputeIdentity(files)),
                    Convert.FromHexString(identity)))
                throw new InvalidDataException("CIRCT firtool runtime identity does not match its file hashes.");
            circtFirtoolRuntime = new CirctFirtoolRuntimeProfile(library, files, identity.ToUpperInvariant());
        }
        VvpRuntimeProfile? vvpRuntime = null;
        if (root.TryGetProperty("vvpRuntime", out JsonElement vvpJson))
        {
            if (vvpJson.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Invalid vvp runtime profile.");
            RejectDuplicateProperties(vvpJson);
            RejectUnknownProperties(vvpJson, "binDirectory", "libraryDirectory", "identitySha256", "fileSha256", "expectedVersion");
            if (!vvpJson.TryGetProperty("binDirectory", out JsonElement binElement) || binElement.ValueKind != JsonValueKind.String ||
                !vvpJson.TryGetProperty("libraryDirectory", out JsonElement libraryElement) || libraryElement.ValueKind != JsonValueKind.String ||
                !vvpJson.TryGetProperty("identitySha256", out JsonElement identityElement) || identityElement.ValueKind != JsonValueKind.String ||
                !vvpJson.TryGetProperty("fileSha256", out JsonElement filesElement) || filesElement.ValueKind != JsonValueKind.Object ||
                filesElement.EnumerateObject().Count() != VvpRuntimeSnapshot.FileCount ||
                !vvpJson.TryGetProperty("expectedVersion", out JsonElement versionElement) || versionElement.ValueKind != JsonValueKind.String ||
                versionElement.GetString() is not { Length: > 0 and <= 128 } expectedVersion ||
                !Regex.IsMatch(expectedVersion, "\\A[A-Za-z0-9][A-Za-z0-9._+() -]{0,127}\\z"))
                throw new InvalidDataException("Invalid vvp runtime profile fields.");
            string bin = SafeToolPaths.RequireCanonicalAbsolute(binElement.GetString()!);
            string library = SafeToolPaths.RequireCanonicalAbsolute(libraryElement.GetString()!);
            string identity = identityElement.GetString()!;
            if (!Regex.IsMatch(identity, "\\A[0-9a-fA-F]{64}\\z"))
                throw new InvalidDataException("Invalid vvp runtime identity hash.");
            HashSet<string> allowed = new(StringComparer.Ordinal)
            {
                "bin/vvp.exe", "bin/libvvp-1.dll", "lib/libgcc_s_seh-1.dll", "lib/libreadline8.dll",
                "lib/libstdc++-6.dll", "lib/libwinpthread-1.dll", "lib/libtermcap-0.dll"
            };
            SortedDictionary<string, string> files = new(StringComparer.Ordinal);
            foreach (JsonProperty file in filesElement.EnumerateObject())
            {
                if (!allowed.Contains(file.Name) || file.Value.ValueKind != JsonValueKind.String ||
                    file.Value.GetString() is not { } hash || !Regex.IsMatch(hash, "\\A[0-9a-fA-F]{64}\\z") ||
                    !files.TryAdd(file.Name, hash.ToUpperInvariant()))
                    throw new InvalidDataException("Invalid vvp runtime file pin.");
            }
            ExternalToolProfileEntry? vvpPin = result.SingleOrDefault(x => x.Id.Equals("vvp", StringComparison.OrdinalIgnoreCase));
            ExternalToolProfileEntry? suitePin = result.SingleOrDefault(x => x.Id.Equals("oss-cad-suite", StringComparison.OrdinalIgnoreCase));
            if (vvpPin is null || !files.TryGetValue("bin/vvp.exe", out string? exeHash) ||
                !Path.GetFileName(vvpPin.ExecutablePath).Equals("vvp.exe", StringComparison.OrdinalIgnoreCase) ||
                !SamePath(Path.GetDirectoryName(vvpPin.ExecutablePath)!, bin) ||
                !CryptographicOperations.FixedTimeEquals(Convert.FromHexString(vvpPin.ExecutableSha256), Convert.FromHexString(exeHash)))
                throw new InvalidDataException("vvp runtime must match the distinct vvp.exe profile pin.");
            if (suitePin is null || !SamePath(Path.GetDirectoryName(suitePin.ExecutablePath)!, bin) ||
                !string.Equals(suitePin.Version, vvpPin.Version, StringComparison.Ordinal) ||
                SamePath(suitePin.ExecutablePath, vvpPin.ExecutablePath) ||
                CryptographicOperations.FixedTimeEquals(Convert.FromHexString(suitePin.ExecutableSha256),
                    Convert.FromHexString(vvpPin.ExecutableSha256)))
                throw new InvalidDataException("vvp must be a distinct sibling executable in the pinned OSS CAD Suite package.");
            if (!CryptographicOperations.FixedTimeEquals(Convert.FromHexString(VvpRuntimeSnapshot.ComputeIdentity(files)),
                    Convert.FromHexString(identity)))
                throw new InvalidDataException("vvp runtime identity does not match its file hashes.");
            vvpRuntime = new VvpRuntimeProfile(bin, library, files, identity.ToUpperInvariant(), expectedVersion);
        }
        VerilatorRuntimeProfile? verilatorRuntime = null;
        if (root.TryGetProperty("verilatorRuntime", out JsonElement verilatorJson))
        {
            if (verilatorJson.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Invalid Verilator runtime profile.");
            RejectDuplicateProperties(verilatorJson);
            RejectUnknownProperties(verilatorJson, "binDirectory", "libraryDirectory", "identitySha256", "fileSha256", "expectedVersion");
            if (!verilatorJson.TryGetProperty("binDirectory", out JsonElement binElement) || binElement.ValueKind != JsonValueKind.String ||
                !verilatorJson.TryGetProperty("libraryDirectory", out JsonElement libraryElement) || libraryElement.ValueKind != JsonValueKind.String ||
                !verilatorJson.TryGetProperty("identitySha256", out JsonElement identityElement) || identityElement.ValueKind != JsonValueKind.String ||
                !verilatorJson.TryGetProperty("fileSha256", out JsonElement filesElement) || filesElement.ValueKind != JsonValueKind.Object ||
                filesElement.EnumerateObject().Count() is < 2 or > VerilatorRuntimeSnapshot.MaximumFileCount ||
                !verilatorJson.TryGetProperty("expectedVersion", out JsonElement versionElement) || versionElement.ValueKind != JsonValueKind.String ||
                versionElement.GetString() is not { Length: > 0 and <= 128 } expectedVersion ||
                !Regex.IsMatch(expectedVersion, "\\A[A-Za-z0-9][A-Za-z0-9._+() -]{0,127}\\z"))
                throw new InvalidDataException("Invalid Verilator runtime profile fields.");
            string bin = SafeToolPaths.RequireCanonicalAbsolute(binElement.GetString()!);
            string library = SafeToolPaths.RequireCanonicalAbsolute(libraryElement.GetString()!);
            string identity = identityElement.GetString()!;
            if (!Regex.IsMatch(identity, "\\A[0-9a-fA-F]{64}\\z"))
                throw new InvalidDataException("Invalid Verilator runtime identity hash.");
            SortedDictionary<string, string> files = new(StringComparer.Ordinal);
            HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
            foreach (JsonProperty file in filesElement.EnumerateObject())
            {
                bool isExecutable = file.Name == "bin/verilator_bin.exe";
                // The prefix doubles as the runner's staging location. Require its
                // canonical lowercase spelling; case-folded aliases hash differently
                // from the captured inventory and are never meaningful profile keys.
                bool validDll = Regex.IsMatch(file.Name,
                    "\\A(?:bin|lib)/[A-Za-z0-9][A-Za-z0-9._+-]{0,127}\\.dll\\z",
                    RegexOptions.CultureInvariant);
                string basename = Path.GetFileName(file.Name);
                if ((!isExecutable && !validDll) || !names.Add(basename) || file.Value.ValueKind != JsonValueKind.String ||
                    file.Value.GetString() is not { } hash || !Regex.IsMatch(hash, "\\A[0-9a-fA-F]{64}\\z") ||
                    !files.TryAdd(file.Name, hash.ToUpperInvariant()))
                    throw new InvalidDataException("Invalid or colliding Verilator runtime file pin.");
            }
            if (!files.ContainsKey("bin/verilator_bin.exe"))
                throw new InvalidDataException("Verilator runtime is missing its executable pin.");
            ExternalToolProfileEntry? verilatorPin = result.SingleOrDefault(x => x.Id.Equals("verilator", StringComparison.OrdinalIgnoreCase));
            ExternalToolProfileEntry? suitePin = result.SingleOrDefault(x => x.Id.Equals("oss-cad-suite", StringComparison.OrdinalIgnoreCase));
            string suiteRoot = Directory.GetParent(bin)?.FullName ?? string.Empty;
            if (verilatorPin is null || !Path.GetFileName(verilatorPin.ExecutablePath).Equals("verilator_bin.exe", StringComparison.OrdinalIgnoreCase) ||
                !SamePath(Path.GetDirectoryName(verilatorPin.ExecutablePath)!, bin) ||
                !SamePath(library, Path.Combine(suiteRoot, "lib")) ||
                !CryptographicOperations.FixedTimeEquals(Convert.FromHexString(verilatorPin.ExecutableSha256),
                    Convert.FromHexString(files["bin/verilator_bin.exe"])))
                throw new InvalidDataException("Verilator runtime must match the distinct verilator_bin.exe profile pin and suite layout.");
            if (suitePin is null || !SamePath(Path.GetDirectoryName(Path.GetDirectoryName(suitePin.ExecutablePath)!)!, suiteRoot) ||
                string.Equals(suitePin.Version, verilatorPin.Version, StringComparison.Ordinal) == false ||
                SamePath(suitePin.ExecutablePath, verilatorPin.ExecutablePath) ||
                CryptographicOperations.FixedTimeEquals(Convert.FromHexString(suitePin.ExecutableSha256),
                    Convert.FromHexString(verilatorPin.ExecutableSha256)))
                throw new InvalidDataException("Verilator must be a distinct sibling executable in the pinned OSS CAD Suite package.");
            if (!CryptographicOperations.FixedTimeEquals(Convert.FromHexString(VerilatorRuntimeSnapshot.ComputeIdentity(files)),
                    Convert.FromHexString(identity)))
                throw new InvalidDataException("Verilator runtime identity does not match its file hashes.");
            verilatorRuntime = new VerilatorRuntimeProfile(bin, library, files, identity.ToUpperInvariant(), expectedVersion);
        }
        IverilogRuntimeProfile? iverilogRuntime = null;
        if (root.TryGetProperty("iverilogRuntime", out JsonElement iverilogJson))
        {
            if (iverilogJson.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Invalid Icarus runtime profile.");
            RejectDuplicateProperties(iverilogJson);
            RejectUnknownProperties(iverilogJson, "suiteRoot", "identitySha256", "fileSha256", "expectedVersion");
            if (!iverilogJson.TryGetProperty("suiteRoot", out JsonElement suiteElement) || suiteElement.ValueKind != JsonValueKind.String ||
                !iverilogJson.TryGetProperty("identitySha256", out JsonElement identityElement) || identityElement.ValueKind != JsonValueKind.String ||
                !iverilogJson.TryGetProperty("fileSha256", out JsonElement filesElement) || filesElement.ValueKind != JsonValueKind.Object ||
                filesElement.EnumerateObject().Count() is < 5 or > IverilogRuntimeSnapshot.MaximumFileCount ||
                !iverilogJson.TryGetProperty("expectedVersion", out JsonElement versionElement) || versionElement.ValueKind != JsonValueKind.String ||
                versionElement.GetString() is not { Length: > 0 and <= 128 } expectedVersion ||
                !Regex.IsMatch(expectedVersion, "\\AIcarus Verilog version [A-Za-z0-9][A-Za-z0-9._+() -]{0,110}\\z"))
                throw new InvalidDataException("Invalid Icarus runtime profile fields.");
            string suiteRoot = SafeToolPaths.RequireCanonicalAbsolute(suiteElement.GetString()!);
            string identity = identityElement.GetString()!;
            if (!Regex.IsMatch(identity, "\\A[0-9a-fA-F]{64}\\z"))
                throw new InvalidDataException("Invalid Icarus runtime identity hash.");
            SortedDictionary<string, string> files = new(StringComparer.Ordinal);
            HashSet<string> keysIgnoreCase = new(StringComparer.OrdinalIgnoreCase);
            foreach (JsonProperty file in filesElement.EnumerateObject())
            {
                bool exe = file.Name == "bin/iverilog.exe";
                bool runtimeDll = file.Name is "lib/libgcc_s_seh-1.dll" or "lib/libstdc++-6.dll" or "lib/libwinpthread-1.dll";
                bool supportFile = file.Name.StartsWith("lib/ivl/", StringComparison.Ordinal) &&
                    Regex.IsMatch(file.Name, "\\Alib/ivl/(?:include/)?[A-Za-z0-9][A-Za-z0-9._+-]{0,127}\\.(?:conf|exe|tgt|vams|vpi)\\z",
                        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                if ((!exe && !runtimeDll && !supportFile) || file.Value.ValueKind != JsonValueKind.String ||
                    file.Value.GetString() is not { } hash || !Regex.IsMatch(hash, "\\A[0-9a-fA-F]{64}\\z") ||
                    !keysIgnoreCase.Add(file.Name) || !files.TryAdd(file.Name, hash.ToUpperInvariant()))
                    throw new InvalidDataException("Invalid or aliased Icarus runtime file pin.");
            }
            if (!files.ContainsKey("bin/iverilog.exe") ||
                !new[] { "lib/ivl/ivl.exe", "lib/ivl/ivlpp.exe", "lib/ivl/vhdlpp.exe",
                    "lib/libgcc_s_seh-1.dll", "lib/libstdc++-6.dll", "lib/libwinpthread-1.dll" }.All(files.ContainsKey))
                throw new InvalidDataException("Icarus runtime profile is missing a fixed package component.");
            ExternalToolProfileEntry? iverilogPin = result.SingleOrDefault(x => x.Id.Equals("iverilog", StringComparison.OrdinalIgnoreCase));
            ExternalToolProfileEntry? suitePin = result.SingleOrDefault(x => x.Id.Equals("oss-cad-suite", StringComparison.OrdinalIgnoreCase));
            string pinRoot = Directory.GetParent(Path.GetDirectoryName(iverilogPin?.ExecutablePath ?? "") ?? "")?.FullName ?? "";
            if (iverilogPin is null || suitePin is null || !Path.GetFileName(iverilogPin.ExecutablePath).Equals("iverilog.exe", StringComparison.OrdinalIgnoreCase) ||
                !SamePath(pinRoot, suiteRoot) || !SamePath(suiteRoot, Path.GetFullPath(suiteRoot)) ||
                !SamePath(Path.GetDirectoryName(Path.GetDirectoryName(suitePin.ExecutablePath)!)!.TrimEnd(Path.DirectorySeparatorChar), suiteRoot) ||
                !CryptographicOperations.FixedTimeEquals(Convert.FromHexString(iverilogPin.ExecutableSha256), Convert.FromHexString(files["bin/iverilog.exe"])) ||
                string.Equals(suitePin.Version, iverilogPin.Version, StringComparison.Ordinal) == false)
                throw new InvalidDataException("Icarus runtime must match its distinct locked OSS CAD Suite sibling pin.");
            if (!CryptographicOperations.FixedTimeEquals(Convert.FromHexString(IverilogRuntimeSnapshot.ComputeIdentity(files)), Convert.FromHexString(identity)))
                throw new InvalidDataException("Icarus runtime identity does not match its file hashes.");
            iverilogRuntime = new IverilogRuntimeProfile(suiteRoot, files, identity.ToUpperInvariant(), expectedVersion);
        }
        NextpnrIce40TargetDataProfile? nextpnrIce40TargetData = null;
        if (root.TryGetProperty("nextpnrIce40TargetData", out JsonElement nextpnrDataJson))
        {
            if (nextpnrDataJson.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("Invalid nextpnr-ice40 target data profile.");
            RejectDuplicateProperties(nextpnrDataJson);
            RejectUnknownProperties(nextpnrDataJson, "iceboxDirectory", "identitySha256", "fileSha256");
            if (!nextpnrDataJson.TryGetProperty("iceboxDirectory", out JsonElement directoryElement) ||
                directoryElement.ValueKind != JsonValueKind.String ||
                !nextpnrDataJson.TryGetProperty("identitySha256", out JsonElement identityElement) ||
                identityElement.ValueKind != JsonValueKind.String ||
                !nextpnrDataJson.TryGetProperty("fileSha256", out JsonElement filesElement) ||
                filesElement.ValueKind != JsonValueKind.Object || filesElement.EnumerateObject().Count() != 2)
                throw new InvalidDataException("Invalid nextpnr-ice40 target data profile fields.");
            string directory = SafeToolPaths.RequireCanonicalAbsolute(directoryElement.GetString()!);
            string identity = identityElement.GetString()!;
            if (!Regex.IsMatch(identity, "\\A[0-9a-fA-F]{64}\\z"))
                throw new InvalidDataException("Invalid nextpnr-ice40 target data identity hash.");
            SortedDictionary<string, string> files = new(StringComparer.Ordinal);
            foreach (JsonProperty file in filesElement.EnumerateObject())
            {
                if (file.Name is not (NextpnrIce40TargetDataSnapshot.ChipDatabaseFile or
                        NextpnrIce40TargetDataSnapshot.TimingFile) ||
                    file.Value.ValueKind != JsonValueKind.String || file.Value.GetString() is not { } hash ||
                    !Regex.IsMatch(hash, "\\A[0-9a-fA-F]{64}\\z") || !files.TryAdd(file.Name, hash.ToUpperInvariant()))
                    throw new InvalidDataException("Invalid nextpnr-ice40 target data file pin.");
            }
            ExternalToolProfileEntry? nextpnrPin = result.SingleOrDefault(x =>
                x.Id.Equals("nextpnr-ice40", StringComparison.OrdinalIgnoreCase));
            string expectedDirectory = nextpnrPin is null ? string.Empty : Path.GetFullPath(Path.Combine(
                Directory.GetParent(Path.GetDirectoryName(nextpnrPin.ExecutablePath)!)!.FullName, "share", "icebox"));
            if (nextpnrPin is null || !SamePath(directory, expectedDirectory) ||
                !files.ContainsKey(NextpnrIce40TargetDataSnapshot.ChipDatabaseFile) ||
                !files.ContainsKey(NextpnrIce40TargetDataSnapshot.TimingFile) ||
                !CryptographicOperations.FixedTimeEquals(Convert.FromHexString(
                    NextpnrIce40TargetDataSnapshot.ComputeIdentity(files)), Convert.FromHexString(identity)))
                throw new InvalidDataException("nextpnr-ice40 target data must bind the exact HX8K files beside the locked executable package.");
            nextpnrIce40TargetData = new NextpnrIce40TargetDataProfile(directory, files, identity.ToUpperInvariant());
        }
        bool hasNextpnrIce40Pin = result.Any(x => x.Id.Equals("nextpnr-ice40", StringComparison.OrdinalIgnoreCase));
        if (hasNextpnrIce40Pin != (nextpnrIce40TargetData is not null))
            throw new InvalidDataException("nextpnr-ice40 executable and bounded HX8K candidate data pins must be declared together.");
        NextpnrIce40RuntimeProfile? nextpnrIce40Runtime = null;
        if (root.TryGetProperty("nextpnrIce40Runtime", out JsonElement nextpnrRuntimeJson))
        {
            if (nextpnrRuntimeJson.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("Invalid nextpnr-ice40 runtime profile.");
            RejectDuplicateProperties(nextpnrRuntimeJson);
            RejectUnknownProperties(nextpnrRuntimeJson, "suiteRoot", "identitySha256", "fileSha256",
                "pythonLibraryDirectory", "pythonTreeIdentitySha256", "pythonFileCount", "pythonTotalBytes");
            if (!nextpnrRuntimeJson.TryGetProperty("suiteRoot", out JsonElement suiteElement) ||
                suiteElement.ValueKind != JsonValueKind.String ||
                !nextpnrRuntimeJson.TryGetProperty("identitySha256", out JsonElement runtimeIdentityElement) ||
                runtimeIdentityElement.ValueKind != JsonValueKind.String ||
                !nextpnrRuntimeJson.TryGetProperty("fileSha256", out JsonElement runtimeFilesElement) ||
                runtimeFilesElement.ValueKind != JsonValueKind.Object ||
                !nextpnrRuntimeJson.TryGetProperty("pythonLibraryDirectory", out JsonElement pythonDirectoryElement) || pythonDirectoryElement.ValueKind != JsonValueKind.String ||
                !nextpnrRuntimeJson.TryGetProperty("pythonTreeIdentitySha256", out JsonElement pythonIdentityElement) || pythonIdentityElement.ValueKind != JsonValueKind.String ||
                !nextpnrRuntimeJson.TryGetProperty("pythonFileCount", out JsonElement pythonCountElement) || !pythonCountElement.TryGetInt32(out int pythonFileCount) ||
                !nextpnrRuntimeJson.TryGetProperty("pythonTotalBytes", out JsonElement pythonBytesElement) || !pythonBytesElement.TryGetInt64(out long pythonTotalBytes) ||
                runtimeFilesElement.EnumerateObject().Count() != NextpnrIce40RuntimeSnapshot.RequiredFileKeys.Count)
                throw new InvalidDataException("Invalid nextpnr-ice40 runtime profile fields.");
            string suiteRoot = SafeToolPaths.RequireCanonicalAbsolute(suiteElement.GetString()!);
            string pythonDirectory = SafeToolPaths.RequireCanonicalAbsolute(pythonDirectoryElement.GetString()!);
            string expectedPythonDirectory = SafeToolPaths.RequireCanonicalAbsolute(Path.Combine(suiteRoot, "lib", "python3.11"));
            string pythonIdentity = pythonIdentityElement.GetString()!;
            if (!SamePath(pythonDirectory, expectedPythonDirectory) || !Regex.IsMatch(pythonIdentity, "\\A[0-9a-fA-F]{64}\\z") ||
                pythonFileCount is < 1 or > NextpnrPythonRuntimeSnapshot.MaximumFileCount ||
                pythonTotalBytes < 0 || pythonTotalBytes > NextpnrPythonRuntimeSnapshot.MaximumTotalBytes)
                throw new InvalidDataException("Invalid nextpnr embedded Python runtime inventory.");
            string runtimeIdentity = runtimeIdentityElement.GetString()!;
            if (!Regex.IsMatch(runtimeIdentity, "\\A[0-9a-fA-F]{64}\\z"))
                throw new InvalidDataException("Invalid nextpnr-ice40 runtime identity hash.");
            SortedDictionary<string, string> runtimeFiles = new(StringComparer.Ordinal);
            foreach (JsonProperty file in runtimeFilesElement.EnumerateObject())
            {
                if (!NextpnrIce40RuntimeSnapshot.RequiredFileKeys.Contains(file.Name, StringComparer.Ordinal) ||
                    file.Value.ValueKind != JsonValueKind.String || file.Value.GetString() is not { } hash ||
                    !Regex.IsMatch(hash, "\\A[0-9a-fA-F]{64}\\z") || !runtimeFiles.TryAdd(file.Name, hash.ToUpperInvariant()))
                    throw new InvalidDataException("Invalid nextpnr-ice40 runtime file pin.");
            }
            ExternalToolProfileEntry? nextpnrPin = result.SingleOrDefault(x =>
                x.Id.Equals("nextpnr-ice40", StringComparison.OrdinalIgnoreCase));
            string expectedRoot = nextpnrPin is null ? string.Empty :
                Directory.GetParent(Path.GetDirectoryName(nextpnrPin.ExecutablePath)!)?.FullName ?? string.Empty;
            if (nextpnrPin is null || nextpnrIce40TargetData is null || !SamePath(suiteRoot, expectedRoot) ||
                !runtimeFiles.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(NextpnrIce40RuntimeSnapshot.RequiredFileKeys) ||
                !CryptographicOperations.FixedTimeEquals(Convert.FromHexString(runtimeFiles["bin/nextpnr-ice40.exe"]),
                    Convert.FromHexString(nextpnrPin.ExecutableSha256)) ||
                !CryptographicOperations.FixedTimeEquals(Convert.FromHexString(
                    NextpnrIce40RuntimeSnapshot.ComputeIdentity(runtimeFiles, pythonIdentity.ToUpperInvariant(), pythonFileCount, pythonTotalBytes)), Convert.FromHexString(runtimeIdentity)))
                throw new InvalidDataException("nextpnr-ice40 runtime inventory must bind the exact locked package and executable pin.");
            nextpnrIce40Runtime = new NextpnrIce40RuntimeProfile(suiteRoot, runtimeFiles, runtimeIdentity.ToUpperInvariant(),
                pythonDirectory, pythonIdentity.ToUpperInvariant(), pythonFileCount, pythonTotalBytes);
        }
        GraphvizRuntimeProfile? graphvizRuntime = null;
        if (root.TryGetProperty("graphvizRuntime", out JsonElement graphvizJson))
        {
            if (graphvizJson.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Invalid Graphviz runtime profile.");
            RejectDuplicateProperties(graphvizJson);
            RejectUnknownProperties(graphvizJson, "pluginDirectory", "identitySha256", "fileSha256");
            if (!graphvizJson.TryGetProperty("pluginDirectory", out JsonElement pluginElement) || pluginElement.ValueKind != JsonValueKind.String ||
                !graphvizJson.TryGetProperty("identitySha256", out JsonElement identityElement) || identityElement.ValueKind != JsonValueKind.String ||
                !graphvizJson.TryGetProperty("fileSha256", out JsonElement filesElement) || filesElement.ValueKind != JsonValueKind.Object ||
                filesElement.EnumerateObject().Count() is < 2 or > GraphvizRuntimeSnapshot.MaximumFiles)
                throw new InvalidDataException("Invalid Graphviz runtime profile fields.");
            string pluginDirectory = SafeToolPaths.RequireCanonicalAbsolute(pluginElement.GetString()!);
            string identity = identityElement.GetString()!;
            if (!Regex.IsMatch(identity, "\\A[0-9a-fA-F]{64}\\z"))
                throw new InvalidDataException("Invalid Graphviz runtime identity hash.");
            SortedDictionary<string, string> files = new(StringComparer.Ordinal);
            HashSet<string> keysIgnoreCase = new(StringComparer.OrdinalIgnoreCase);
            foreach (JsonProperty file in filesElement.EnumerateObject())
            {
                if (file.Value.ValueKind != JsonValueKind.String || file.Value.GetString() is not { } hash ||
                    !Regex.IsMatch(hash, "\\A[0-9a-fA-F]{64}\\z") || !IsGraphvizRuntimeKey(file.Name) ||
                    !keysIgnoreCase.Add(file.Name) || !files.TryAdd(file.Name, hash.ToUpperInvariant()))
                    throw new InvalidDataException("Invalid Graphviz runtime file pin.");
            }
            ExternalToolProfileEntry? graphvizPin = result.SingleOrDefault(x => x.Id.Equals("graphviz", StringComparison.OrdinalIgnoreCase));
            if (graphvizPin is null || !files.TryGetValue("bin/dot.exe", out string? dotHash) ||
                !Path.GetFileName(graphvizPin.ExecutablePath).Equals("dot.exe", StringComparison.OrdinalIgnoreCase) ||
                !CryptographicOperations.FixedTimeEquals(Convert.FromHexString(graphvizPin.ExecutableSha256), Convert.FromHexString(dotHash)))
                throw new InvalidDataException("Graphviz runtime must match a graphviz dot.exe pin.");
            string installRoot = Directory.GetParent(Path.GetDirectoryName(graphvizPin.ExecutablePath)!)?.FullName ??
                throw new InvalidDataException("Graphviz executable must be under an installation root.");
            if (!SafeToolPaths.IsWithin(installRoot, pluginDirectory))
                throw new InvalidDataException("Graphviz plugin/config directory must be inside the pinned installation root.");
            if (!CryptographicOperations.FixedTimeEquals(Convert.FromHexString(GraphvizRuntimeSnapshot.ComputeIdentity(files)),
                    Convert.FromHexString(identity)))
                throw new InvalidDataException("Graphviz runtime identity does not match its file hashes.");
            graphvizRuntime = new GraphvizRuntimeProfile(pluginDirectory, files, identity.ToUpperInvariant());
        }
        IReadOnlyDictionary<string, ApprovedToolExecutionLimits>? executionLimits = null;
        if (root.TryGetProperty("executionLimits", out JsonElement limitsElement))
        {
            if (limitsElement.ValueKind != JsonValueKind.Object || limitsElement.EnumerateObject().Count() is < 1 or > 11)
                throw new InvalidDataException("Invalid external-tool execution limits.");
            HashSet<string> knownProviderIds = new HashSet<string>(StringComparer.Ordinal)
                { "circt", "circt-firtool", "graphviz", "gtkwave", "iverilog", "nextpnr-ice40", "slang-server", "verible", "verilator", "vvp", "yosys" };
            Dictionary<string, ApprovedToolExecutionLimits> limits = new Dictionary<string, ApprovedToolExecutionLimits>(StringComparer.Ordinal);
            foreach (JsonProperty tool in limitsElement.EnumerateObject())
            {
                if (!knownProviderIds.Contains(tool.Name) || tool.Value.ValueKind != JsonValueKind.Object)
                    throw new InvalidDataException("Unknown external-tool execution limit entry: " + tool.Name);
                RejectDuplicateProperties(tool.Value);
                RejectUnknownProperties(tool.Value, "maximumDurationMilliseconds", "maximumOutputBytesPerStream",
                    "maximumInputBytes", "maximumArtifactBytes");
                int RequiredInt(string name, int min, int max)
                {
                    if (!tool.Value.TryGetProperty(name, out JsonElement value) ||
                        value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out int number) || number < min || number > max)
                        throw new InvalidDataException("Invalid external-tool execution limit: " + tool.Name + "." + name);
                    return number;
                }
                long RequiredLong(string name, long min, long max)
                {
                    if (!tool.Value.TryGetProperty(name, out JsonElement value) ||
                        value.ValueKind != JsonValueKind.Number || !value.TryGetInt64(out long number) || number < min || number > max)
                        throw new InvalidDataException("Invalid external-tool execution limit: " + tool.Name + "." + name);
                    return number;
                }
                ApprovedToolExecutionLimits parsed = new ApprovedToolExecutionLimits(
                    RequiredInt("maximumDurationMilliseconds", 1, 300_000),
                    RequiredInt("maximumOutputBytesPerStream", 1, 8 * 1024 * 1024),
                    RequiredInt("maximumInputBytes", 1, 112 * 1024 * 1024),
                    RequiredLong("maximumArtifactBytes", 1, 64 * 1024 * 1024));
                parsed.Validate();
                limits.Add(tool.Name, parsed);
            }
            executionLimits = new System.Collections.ObjectModel.ReadOnlyDictionary<string, ApprovedToolExecutionLimits>(limits);
        }
        // Older profiles predate this optional field. Supply the complete typed
        // settings snapshot in memory; explicit JSON entries override defaults,
        // while the bridge still intersects every value with compiled action caps.
        Dictionary<string, ApprovedToolExecutionLimits> effectiveLimits =
            new Dictionary<string, ApprovedToolExecutionLimits>(ExternalToolExecutionLimitDefaults.Create(), StringComparer.Ordinal);
        foreach ((string id, ApprovedToolExecutionLimits configured) in
                 executionLimits ?? new Dictionary<string, ApprovedToolExecutionLimits>(StringComparer.Ordinal))
            effectiveLimits[id] = configured;
        executionLimits = new System.Collections.ObjectModel.ReadOnlyDictionary<string, ApprovedToolExecutionLimits>(effectiveLimits);
        return new(SafeToolPaths.RequireCanonicalAbsolute(report.GetString()!), result.AsReadOnly(),
            gtkWaveRuntime, yosysRuntime, executionLimits, circtRuntime, graphvizRuntime, circtFirtoolRuntime,
            vvpRuntime, verilatorRuntime, iverilogRuntime, nextpnrIce40TargetData, nextpnrIce40Runtime,
            yosysWslRuntime, nextpnrWslRuntime, openRoadWslRuntime, openRoadPowerActivity,
            openStaWslRuntime, openStaSampleExperiment);
    }

    private static bool SamePath(string left, string right)
    {
        try
        {
            return string.Equals(Path.GetFullPath(left), Path.GetFullPath(right), OperatingSystem.IsWindows()
                ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException) { return false; }
    }

    private static bool IsRuntimeDllKey(string key)
    {
        // These keys are also staging paths. Keep prefixes canonical because the runner
        // routes only the exact lowercase layout captured from the suite.
        if (key.Length is < 8 or > 140 || !(key.StartsWith("bin/", StringComparison.Ordinal) || key.StartsWith("lib/", StringComparison.Ordinal))) return false;
        string name = key[4..];
        string[] parts = name.Split('/');
        return parts.All(part => part.Length is > 0 and <= 128 && part is not "." and not ".." &&
                   part.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-' or '+')) &&
            name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsGraphvizRuntimeKey(string key)
    {
        if (key.Length is < 8 or > 256) return false;
        string prefix;
        string relative;
        if (key.StartsWith("bin/", StringComparison.Ordinal)) { prefix = "bin/"; relative = key[4..]; }
        else if (key.StartsWith("plugins/", StringComparison.Ordinal)) { prefix = "plugins/"; relative = key[8..]; }
        else return false;
        _ = prefix;
        string[] segments = relative.Split('/');
        if (segments.Any(part => part.Length is 0 or > 128 || part is "." or ".." ||
                part.EndsWith(' ') || part.EndsWith('.') ||
                !part.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-' or '+' or ' '))) return false;
        string leaf = segments[^1];
        return (key.Equals("bin/dot.exe", StringComparison.OrdinalIgnoreCase) ||
                (key.StartsWith("bin/", StringComparison.Ordinal) && leaf.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))) ||
               key.StartsWith("plugins/", StringComparison.Ordinal);
    }
}
