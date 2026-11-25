using System.Text.Json;
using System.Security.Cryptography;

namespace CircuitWeave.Studio.ToolProviders.External;

public enum ExternalDownloadReportState
{
    NotFound,
    Loaded,
    Blocked
}

/// <summary>Bounded startup snapshot of machine-local setup JSON. It never grants launch permission.</summary>
public sealed record ExternalToolStartupSettings(string ProfilePath, string ReportPath,
    ExternalToolProfile? Profile, IReadOnlyList<InstalledToolDeclaration> Declarations,
    string? Problem, bool CreatedProfile, string DownloadReportPath,
    IReadOnlyList<DownloadedExternalArtifact> DownloadedArtifacts, string? DownloadReportProblem)
{
    /// <summary>
    /// True when Tool Center skipped the large embedded-Python tree recapture.
    /// A nextpnr action must still revalidate the complete runtime immediately before launch.
    /// </summary>
    public bool NextpnrRuntimeInventoryDeferred { get; init; }

    public bool NeedsSetup => Problem is not null || CreatedProfile || Profile?.Tools.Count == 0;
    public ExternalDownloadReportState DownloadReportState =>
        string.IsNullOrWhiteSpace(DownloadReportPath) ? ExternalDownloadReportState.NotFound :
        DownloadReportProblem is not null ? ExternalDownloadReportState.Blocked :
        ExternalDownloadReportState.Loaded;
}

public static class ExternalToolSetupDiagnostics
{
    /// <summary>Converts local setup failures to actionable text without echoing user paths.</summary>
    public static string DescribeSettingsFailure(Exception exception) => exception switch
    {
        UnauthorizedAccessException or System.Security.SecurityException =>
            "Access denied while reading or creating local external-tools settings. Check file and folder permissions, then choose a user-writable setup path. No tools were launched.",
        FileNotFoundException or DirectoryNotFoundException =>
            "A configured local setup file or folder is missing. Check the profile and installation-report paths in Advanced inventory. No tools were launched.",
        System.Text.Json.JsonException =>
            "Local external-tools settings contain invalid JSON. Correct or replace the selected settings file in Advanced inventory. No tools were launched.",
        InvalidDataException =>
            "Local external-tools settings failed validation. Review the profile and installation report in Advanced inventory. No tools were launched.",
        ArgumentException or NotSupportedException =>
            "The local external-tools settings path is invalid or unsupported. Choose another path in Advanced inventory. No tools were launched.",
        IOException =>
            "Local external-tools settings could not be read or created; the file may be unavailable or locked. Check the selected paths and permissions in Advanced inventory. No tools were launched.",
        _ => "Local external-tools settings could not be loaded. Review the selected paths in Advanced inventory. No tools were launched."
    };

    public static string DescribeInstallationReportFailure(Exception exception) =>
        DescribeFileFailure(exception, "installation report", "Advanced inventory");

    public static string DescribeProfileFailure(Exception exception) =>
        DescribeFileFailure(exception, "local external-tools profile", "Advanced inventory");

    public static string DescribeDownloadReportFailure(Exception exception) =>
        DescribeFileFailure(exception, "optional download metadata report", "Advanced inventory");

    public static string DescribeExecutableFailure(Exception exception) =>
        DescribeFileFailure(exception, "selected executable file", "Advanced inventory");

    private static string DescribeFileFailure(Exception exception, string resource, string destination) => exception switch
    {
        UnauthorizedAccessException or System.Security.SecurityException =>
            $"Access denied while reading the selected {resource}. Check file and folder permissions or choose another path in {destination}. No tool was launched.",
        FileNotFoundException or DirectoryNotFoundException =>
            $"The selected {resource} or its folder was not found. Check the path in {destination}. No tool was launched.",
        System.Text.Json.JsonException =>
            $"The selected {resource} contains invalid JSON. Choose or correct it in {destination}. No tool was launched.",
        InvalidDataException =>
            $"The selected {resource} failed validation. Review it in {destination}. No tool was launched.",
        IOException =>
            $"The selected {resource} could not be read; it may be unavailable or locked. Check its path and permissions in {destination}. No tool was launched.",
        _ =>
            $"The selected {resource} could not be read. Check its path in {destination}. No tool was launched."
    };
}

public static class ExternalToolStartupSettingsLoader
{
    public static Task<ExternalToolStartupSettings> LoadAsync(string? startingDirectory = null,
        string? profilePathOverride = null,
        CancellationToken token = default) =>
        LoadCoreAsync(startingDirectory, profilePathOverride, token, createMissingProfile: true,
            validateNextpnrRuntime: true);

    /// <summary>
    /// Reads startup inventory without recovering AppContainer runs or creating a profile scaffold.
    /// Use for diagnostics and inventory validation; normal application startup uses LoadAsync.
    /// </summary>
    public static Task<ExternalToolStartupSettings> LoadForInspectionAsync(string? startingDirectory = null,
        string? profilePathOverride = null,
        CancellationToken token = default) =>
        LoadCoreAsync(startingDirectory, profilePathOverride, token, createMissingProfile: false,
            validateNextpnrRuntime: true);

    /// <summary>
    /// Loads Tool Center's passive display snapshot while deferring only nextpnr's large
    /// embedded-Python rehash. The fixed action independently validates the complete runtime
    /// immediately before launching; this mode does not mark the runtime inspected.
    /// </summary>
    public static Task<ExternalToolStartupSettings> LoadForToolCenterAsync(string? startingDirectory = null,
        string? profilePathOverride = null,
        CancellationToken token = default) =>
        LoadCoreAsync(startingDirectory, profilePathOverride, token, createMissingProfile: false,
            validateNextpnrRuntime: false);

    private static async Task<ExternalToolStartupSettings> LoadCoreAsync(string? startingDirectory,
        string? profilePathOverride, CancellationToken token, bool createMissingProfile,
        bool validateNextpnrRuntime)
    {
        token.ThrowIfCancellationRequested();
        string profilePath;
        string reportPath;
        string downloadReportPath;
        try
        {
            profilePath = profilePathOverride is null
                ? InstallationReportPathHint.FindProfile(startingDirectory)
                : SafeToolPaths.RequireCanonicalAbsolute(profilePathOverride);
            if (profilePathOverride is not null && OperatingSystem.IsWindows() &&
                new DriveInfo(Path.GetPathRoot(profilePath)!).DriveType == DriveType.Network)
                throw new IOException("Network profile paths are not supported.");
            reportPath = InstallationReportPathHint.Find(startingDirectory);
            downloadReportPath = ExternalDownloadReportPathHint.Find(startingDirectory);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException or
            ArgumentException or NotSupportedException)
        {
            // Hint discovery is advisory, but invalid application/profile paths must not escape startup.
            return new(profilePathOverride ?? "", "", null, Array.Empty<InstalledToolDeclaration>(),
                ExternalToolSetupDiagnostics.DescribeSettingsFailure(ex), false, "",
                Array.Empty<DownloadedExternalArtifact>(), null);
        }
        bool created = false;
        string? problem = null;
        if (!File.Exists(profilePath) && createMissingProfile)
        {
            try
            {
                string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                string expectedReport = Path.Combine(desktop, "CircuitWeave ExTool", "installation-report.json");
                string profileDirectory = Path.GetDirectoryName(profilePath)!;
                if (profilePathOverride is null)
                {
                    Directory.CreateDirectory(profileDirectory);
                    SafeToolPaths.CheckComponentsNoLinks(profileDirectory, directory: true);
                }
                else
                {
                    // An explicit operator path may create only its scaffold file. Never
                    // create an arbitrary parent tree, and reject links before touching it.
                    if (Directory.Exists(profilePath))
                        throw new InvalidDataException("A profile file path is required.");
                    if (!Directory.Exists(profileDirectory))
                        throw new DirectoryNotFoundException("The selected profile folder does not exist.");
                    SafeToolPaths.CheckComponentsNoLinks(profileDirectory, directory: true);
                    try
                    {
                        FileAttributes existingAttributes = File.GetAttributes(profilePath);
                        if ((existingAttributes & FileAttributes.ReparsePoint) != 0)
                            throw new InvalidDataException("Linked profile is forbidden.");
                    }
                    catch (FileNotFoundException) { }
                    catch (DirectoryNotFoundException) { }
                }
                var scaffold = new
                {
                    schema = ExternalToolProfileReader.Schema,
                    installationReport = reportPath.Length > 0 ? reportPath : expectedReport,
                    generatedUtc = DateTimeOffset.UtcNow,
                    tools = Array.Empty<object>(),
                    executionLimits = ExternalToolExecutionLimitDefaults.CreateJsonShape()
                };
                byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(scaffold, new JsonSerializerOptions { WriteIndented = true });
                string tempPath = profilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    await using (FileStream file = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                        4096, FileOptions.Asynchronous | FileOptions.WriteThrough))
                    {
                        await file.WriteAsync(bytes, token);
                        await file.FlushAsync(token);
                    }
                    try { File.Move(tempPath, profilePath, overwrite: false); created = true; }
                    catch (IOException) when (File.Exists(profilePath)) { /* another Studio instance completed first */ }
                }
                finally
                {
                    try { if (File.Exists(tempPath)) File.Delete(tempPath); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException or
                ArgumentException or NotSupportedException or InvalidDataException)
            {
                problem = ExternalToolSetupDiagnostics.DescribeSettingsFailure(ex);
            }
        }

        ExternalToolProfile? profile = null;
        IReadOnlyList<InstalledToolDeclaration> declarations = Array.Empty<InstalledToolDeclaration>();
        try
        {
            profile = await ExternalToolProfileReader.ReadAsync(profilePath, token);
            reportPath = profile.InstallationReportPath;
            // The operator-selected report is authoritative for adjacent optional metadata.
            // App-directory discovery remains the first-run hint; published/temporary app
            // layouts must not hide metadata beside the report selected in the local profile.
            downloadReportPath = ExternalDownloadReportPathHint.FindBesideInstallationReport(reportPath);
            if (!PathHintProbe.ExistsOrInaccessible(reportPath)) problem = "Installation report JSON is missing.";
            else declarations = await InstallationReportReader.ReadAsync(reportPath, token);
            if (problem is null && profile is not null)
                problem = await ValidateExecutableSettingsAsync(profile, declarations, token,
                    validateNextpnrRuntime);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or
            InvalidDataException or System.Text.Json.JsonException or NotSupportedException)
        {
            problem ??= ExternalToolSetupDiagnostics.DescribeSettingsFailure(ex);
        }
        IReadOnlyList<DownloadedExternalArtifact> downloadedArtifacts = Array.Empty<DownloadedExternalArtifact>();
        string? downloadReportProblem = null;
        if (downloadReportPath.Length > 0)
        {
            try
            {
                downloadedArtifacts = await ExternalDownloadReportReader.ReadAsync(downloadReportPath, token);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException or
                ArgumentException or InvalidDataException or System.Text.Json.JsonException or NotSupportedException)
            {
                // Download metadata is optional inventory and must not block the primary profile or Studio startup.
                downloadReportProblem = ExternalToolSetupDiagnostics.DescribeDownloadReportFailure(ex);
            }
        }
        return new(profilePath, reportPath, profile, declarations, problem, created,
            downloadReportPath, downloadedArtifacts, downloadReportProblem)
        {
            NextpnrRuntimeInventoryDeferred = !validateNextpnrRuntime &&
                profile?.NextpnrIce40Runtime is not null && profile.Tools.Any(tool =>
                    string.Equals(tool.Id, "nextpnr-ice40", StringComparison.OrdinalIgnoreCase))
        };
    }

    private static async Task<string?> ValidateExecutableSettingsAsync(ExternalToolProfile profile,
        IReadOnlyList<InstalledToolDeclaration> declarations, CancellationToken token,
        bool validateNextpnrRuntime)
    {
        static bool SamePath(string configured, string declared)
        {
            try
            {
                if (!Path.IsPathFullyQualified(configured) || !Path.IsPathFullyQualified(declared)) return false;
                return string.Equals(Path.GetFullPath(configured), Path.GetFullPath(declared),
                    OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
            }
            catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException)
            { return false; }
        }

        List<string> missing = new List<string>();
        // Passive availability only: inspect operator-profile paths, never paths supplied solely
        // by the installation/download reports. Identity and version still require explicit inspection.
        bool Available(string path)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                if (OperatingSystem.IsWindows() && new DriveInfo(Path.GetPathRoot(path)!).DriveType == DriveType.Network)
                    return false;
                if (!File.Exists(path)) return false;
                SafeToolPaths.CheckComponentsNoLinks(path, directory: false);
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
                System.Security.SecurityException or ArgumentException or NotSupportedException)
            { return false; }
        }

        foreach (ExternalToolProfileEntry pin in profile.Tools)
            if (!Available(pin.ExecutablePath)) missing.Add(pin.Id + " executable unavailable");
        if (profile.GtkWaveRuntime is { } gtkRuntime)
        {
            string? bin = Path.GetDirectoryName(profile.Tools.Single(t =>
                t.Id.Equals("gtkwave", StringComparison.OrdinalIgnoreCase)).ExecutablePath);
            string RuntimePath(string key) => Path.Combine(
                key.StartsWith("bin/", StringComparison.Ordinal) ? bin! : gtkRuntime.LibraryDirectory,
                key[4..].Replace('/', Path.DirectorySeparatorChar));
            string? unavailableRuntimeFile = gtkRuntime.FileSha256.Keys.FirstOrDefault(key => !Available(RuntimePath(key)));
            if (unavailableRuntimeFile is not null)
                missing.Add("GTKWave runtime file unavailable: " + unavailableRuntimeFile);
        }
        if (profile.YosysRuntime is { } yosysRuntime)
        {
            string executable = profile.Tools.Single(t =>
                t.Id.Equals("oss-cad-suite", StringComparison.OrdinalIgnoreCase)).ExecutablePath;
            if (yosysRuntime.FileSha256.Keys.Any(key => !Available(key == "yosys.exe"
                    ? executable : Path.Combine(yosysRuntime.LibraryDirectory, key))))
                missing.Add("Yosys runtime file unavailable");
        }
        ExternalToolProfileEntry? circtPin = profile.Tools.SingleOrDefault(t =>
            string.Equals(t.Id, "circt", StringComparison.OrdinalIgnoreCase));
        if (circtPin is not null)
        {
            CirctRuntimeProfile? circtRuntime = profile.CirctRuntime;
            if (circtRuntime is null)
                missing.Add("CIRCT runtime pins");
            else if (circtRuntime.FileSha256.Keys.Any(key => !Available(Path.Combine(circtRuntime.LibraryDirectory, key))))
                missing.Add("CIRCT runtime file unavailable");
        }
        ExternalToolProfileEntry? firtoolPin = profile.Tools.SingleOrDefault(t =>
            string.Equals(t.Id, "circt-firtool", StringComparison.OrdinalIgnoreCase));
        if (firtoolPin is not null)
        {
            CirctFirtoolRuntimeProfile? firtoolRuntime = profile.CirctFirtoolRuntime;
            if (firtoolRuntime is null)
                missing.Add("CIRCT firtool runtime pins");
            else
            {
                try
                {
                    CirctFirtoolRuntimeSnapshot captured = await CirctFirtoolRuntimeSnapshot.CaptureAsync(
                        firtoolPin.ExecutablePath, firtoolRuntime.LibraryDirectory, token);
                    bool matches = captured.FileSha256.Count == firtoolRuntime.FileSha256.Count &&
                        captured.FileSha256.All(x => firtoolRuntime.FileSha256.TryGetValue(x.Key, out string? pin) &&
                            CryptographicOperations.FixedTimeEquals(Convert.FromHexString(pin), Convert.FromHexString(x.Value))) &&
                        CryptographicOperations.FixedTimeEquals(Convert.FromHexString(captured.IdentitySha256),
                            Convert.FromHexString(firtoolRuntime.IdentitySha256)) &&
                        firtoolRuntime.FileSha256.TryGetValue("firtool.exe", out string? executableHash) &&
                        CryptographicOperations.FixedTimeEquals(Convert.FromHexString(executableHash),
                            Convert.FromHexString(firtoolPin.ExecutableSha256));
                    if (!matches) missing.Add("CIRCT firtool runtime identity stale");
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
                    System.Security.SecurityException or ArgumentException or InvalidDataException or NotSupportedException)
                { missing.Add("CIRCT firtool runtime unavailable or stale"); }
            }
        }
        ExternalToolProfileEntry? vvpPin = profile.Tools.SingleOrDefault(t =>
            string.Equals(t.Id, "vvp", StringComparison.OrdinalIgnoreCase));
        if (vvpPin is not null)
        {
            VvpRuntimeProfile? vvpRuntime = profile.VvpRuntime;
            if (vvpRuntime is null)
                missing.Add("vvp runtime pins");
            else
            {
                try
                {
                    VvpRuntimeSnapshot captured = await VvpRuntimeSnapshot.CaptureAsync(
                        vvpPin.ExecutablePath, vvpRuntime.LibraryDirectory, token);
                    bool matches = captured.FileSha256.Count == vvpRuntime.FileSha256.Count &&
                        captured.FileSha256.All(x => vvpRuntime.FileSha256.TryGetValue(x.Key, out string? pin) &&
                            CryptographicOperations.FixedTimeEquals(Convert.FromHexString(pin), Convert.FromHexString(x.Value))) &&
                        CryptographicOperations.FixedTimeEquals(Convert.FromHexString(captured.IdentitySha256),
                            Convert.FromHexString(vvpRuntime.IdentitySha256)) &&
                        vvpRuntime.FileSha256.TryGetValue("bin/vvp.exe", out string? executableHash) &&
                        CryptographicOperations.FixedTimeEquals(Convert.FromHexString(executableHash),
                            Convert.FromHexString(vvpPin.ExecutableSha256));
                    if (!matches) missing.Add("vvp runtime identity stale");
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
                    System.Security.SecurityException or ArgumentException or InvalidDataException or NotSupportedException)
                { missing.Add("vvp runtime unavailable or stale"); }
            }
        }
        ExternalToolProfileEntry? verilatorPin = profile.Tools.SingleOrDefault(t =>
            string.Equals(t.Id, "verilator", StringComparison.OrdinalIgnoreCase));
        if (verilatorPin is not null)
        {
            VerilatorRuntimeProfile? verilatorRuntime = profile.VerilatorRuntime;
            if (verilatorRuntime is null)
                missing.Add("Verilator runtime pins");
            else
            {
                try
                {
                    VerilatorRuntimeSnapshot captured = await VerilatorRuntimeSnapshot.CaptureAsync(
                        verilatorPin.ExecutablePath, token);
                    bool matches = captured.FileSha256.Count == verilatorRuntime.FileSha256.Count &&
                        captured.FileSha256.All(x => verilatorRuntime.FileSha256.TryGetValue(x.Key, out string? pin) &&
                            CryptographicOperations.FixedTimeEquals(Convert.FromHexString(pin), Convert.FromHexString(x.Value))) &&
                        CryptographicOperations.FixedTimeEquals(Convert.FromHexString(captured.IdentitySha256),
                            Convert.FromHexString(verilatorRuntime.IdentitySha256)) &&
                        verilatorRuntime.FileSha256.TryGetValue("bin/verilator_bin.exe", out string? executableHash) &&
                        CryptographicOperations.FixedTimeEquals(Convert.FromHexString(executableHash),
                            Convert.FromHexString(verilatorPin.ExecutableSha256));
                    if (!matches) missing.Add("Verilator runtime identity stale");
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
                    System.Security.SecurityException or ArgumentException or InvalidDataException or NotSupportedException)
                { missing.Add("Verilator runtime unavailable or stale"); }
            }
        }
        ExternalToolProfileEntry? iverilogPin = profile.Tools.SingleOrDefault(t =>
            string.Equals(t.Id, "iverilog", StringComparison.OrdinalIgnoreCase));
        if (iverilogPin is not null)
        {
            IverilogRuntimeProfile? iverilogRuntime = profile.IverilogRuntime;
            if (iverilogRuntime is null)
                missing.Add("Icarus package support-tree pins");
            else
            {
                try
                {
                    IverilogRuntimeSnapshot captured = await IverilogRuntimeSnapshot.CaptureAsync(
                        iverilogPin.ExecutablePath, token);
                    bool matches = captured.FileSha256.Count == iverilogRuntime.FileSha256.Count &&
                        captured.FileSha256.All(x => iverilogRuntime.FileSha256.TryGetValue(x.Key, out string? pin) &&
                            CryptographicOperations.FixedTimeEquals(Convert.FromHexString(pin), Convert.FromHexString(x.Value))) &&
                        CryptographicOperations.FixedTimeEquals(Convert.FromHexString(captured.IdentitySha256),
                            Convert.FromHexString(iverilogRuntime.IdentitySha256)) &&
                        SafeToolPaths.Equal(captured.SuiteRoot, iverilogRuntime.SuiteRoot) &&
                        iverilogRuntime.FileSha256.TryGetValue("bin/iverilog.exe", out string? executableHash) &&
                        CryptographicOperations.FixedTimeEquals(Convert.FromHexString(executableHash),
                            Convert.FromHexString(iverilogPin.ExecutableSha256));
                    if (!matches) missing.Add("Icarus package support-tree identity stale");
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
                    System.Security.SecurityException or ArgumentException or InvalidDataException or NotSupportedException)
                { missing.Add("Icarus package support-tree unavailable or stale"); }
            }
        }
        ExternalToolProfileEntry? graphvizPin = profile.Tools.SingleOrDefault(t =>
            string.Equals(t.Id, "graphviz", StringComparison.OrdinalIgnoreCase));
        if (graphvizPin is not null)
        {
            GraphvizRuntimeProfile? graphvizRuntime = profile.GraphvizRuntime;
            if (graphvizRuntime is null)
                missing.Add("Graphviz runtime pins");
            else
            {
                try
                {
                    GraphvizRuntimeSnapshot captured = await GraphvizRuntimeSnapshot.CaptureAsync(
                        graphvizPin.ExecutablePath, graphvizRuntime.PluginDirectory, token);
                    bool matches = captured.FileSha256.Count == graphvizRuntime.FileSha256.Count &&
                        captured.FileSha256.All(x => graphvizRuntime.FileSha256.TryGetValue(x.Key, out string? pin) &&
                            CryptographicOperations.FixedTimeEquals(Convert.FromHexString(pin), Convert.FromHexString(x.Value))) &&
                        CryptographicOperations.FixedTimeEquals(Convert.FromHexString(captured.IdentitySha256),
                            Convert.FromHexString(graphvizRuntime.IdentitySha256)) &&
                        graphvizRuntime.FileSha256.TryGetValue("bin/dot.exe", out string? dotHash) &&
                        CryptographicOperations.FixedTimeEquals(Convert.FromHexString(dotHash),
                            Convert.FromHexString(graphvizPin.ExecutableSha256));
                    if (!matches) missing.Add("Graphviz runtime identity stale");
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
                    System.Security.SecurityException or ArgumentException or InvalidDataException or NotSupportedException)
                { missing.Add("Graphviz runtime unavailable or stale"); }
            }
        }
        ExternalToolProfileEntry? nextpnrIce40Pin = profile.Tools.SingleOrDefault(t =>
            string.Equals(t.Id, "nextpnr-ice40", StringComparison.OrdinalIgnoreCase));
        if (nextpnrIce40Pin is not null)
        {
            NextpnrIce40TargetDataProfile? targetData = profile.NextpnrIce40TargetData;
            if (targetData is null)
                missing.Add("nextpnr-ice40 HX8K candidate data pins");
            else
            {
                try
                {
                    NextpnrIce40TargetDataSnapshot captured = await NextpnrIce40TargetDataSnapshot.CaptureAsync(
                        nextpnrIce40Pin.ExecutablePath, token);
                    if (!captured.Matches(targetData))
                        missing.Add("nextpnr-ice40 HX8K candidate data identity stale");
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
                    System.Security.SecurityException or ArgumentException or InvalidDataException or NotSupportedException)
                { missing.Add("nextpnr-ice40 HX8K candidate data unavailable or stale"); }
            }

            NextpnrIce40RuntimeProfile? runtime = profile.NextpnrIce40Runtime;
            if (runtime is null)
                missing.Add("nextpnr-ice40 bounded runtime inventory pins");
            else if (validateNextpnrRuntime)
            {
                try
                {
                    NextpnrIce40RuntimeSnapshot captured = await NextpnrIce40RuntimeSnapshot.CaptureAsync(
                        nextpnrIce40Pin.ExecutablePath, token);
                    if (!captured.Matches(runtime))
                        missing.Add("nextpnr-ice40 runtime inventory identity stale");
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
                    System.Security.SecurityException or ArgumentException or InvalidDataException or NotSupportedException)
                { missing.Add("nextpnr-ice40 runtime inventory unavailable or stale"); }
            }
        }
        foreach (InstalledToolDeclaration declaration in declarations.Where(d => d.Kind == "binary-archive"))
        {
            ExternalToolProfileEntry? pin = profile.Tools.SingleOrDefault(t =>
                string.Equals(t.Id, declaration.Id, StringComparison.OrdinalIgnoreCase));
            // An installation report is inventory, not a list of required providers.
            // Only compare declarations for IDs the operator explicitly configured;
            // otherwise an extra suite binary (for example Verilator/Icarus inventory)
            // must not make unrelated host-owned pins stale or unavailable.
            if (pin is null) continue;
            if (declaration.DeclaredExecutable.Length == 0 ||
                !SamePath(pin.ExecutablePath, declaration.DeclaredExecutable) ||
                !string.Equals(pin.Version, declaration.Version, StringComparison.Ordinal))
                missing.Add(declaration.Id);
        }

        InstalledToolDeclaration? verible = declarations.SingleOrDefault(d =>
            string.Equals(d.Id, "verible", StringComparison.OrdinalIgnoreCase));
        ExternalToolProfileEntry? formatter = profile.Tools.SingleOrDefault(t =>
            string.Equals(t.Id, "verible-format", StringComparison.OrdinalIgnoreCase));
        if (verible is not null && verible.DeclaredExecutable.Length > 0)
        {
            string expectedFormatter = Path.Combine(Path.GetDirectoryName(verible.DeclaredExecutable)!,
                "verible-verilog-format.exe");
            bool formatterPresent = Available(expectedFormatter);
            if (formatterPresent && (formatter is null || !SamePath(formatter.ExecutablePath, expectedFormatter) ||
                !string.Equals(formatter.Version, verible.Version, StringComparison.Ordinal)))
                missing.Add("verible-format sibling/version pin");
            else if (formatter is not null && (!formatterPresent || !SamePath(formatter.ExecutablePath, expectedFormatter) ||
                !string.Equals(formatter.Version, verible.Version, StringComparison.Ordinal)))
                missing.Add("verible-format sibling/version pin");
        }

        InstalledToolDeclaration? suite = declarations.SingleOrDefault(d =>
            string.Equals(d.Id, "oss-cad-suite", StringComparison.OrdinalIgnoreCase));
        if (suite is not null)
        {
            string? gtkWavePath = InstallationReportReader.SuiteGtkWaveCandidate(suite);
            if (gtkWavePath is not null)
            {
                ExternalToolProfileEntry? gtkWavePin = profile.Tools.SingleOrDefault(t =>
                    string.Equals(t.Id, "gtkwave", StringComparison.OrdinalIgnoreCase));
                string? library = InstallationReportReader.SuiteLibraryCandidate(suite.DeclaredExecutable);
                if (gtkWavePin is null || !SamePath(gtkWavePin.ExecutablePath, gtkWavePath) ||
                    profile.GtkWaveRuntime is null || library is null ||
                    !SamePath(profile.GtkWaveRuntime.LibraryDirectory, library))
                    missing.Add("gtkwave runtime");
            }

            string? yosysLibrary = InstallationReportReader.SuiteLibraryCandidate(suite.DeclaredExecutable);
            ExternalToolProfileEntry? yosysPin = profile.Tools.SingleOrDefault(t =>
                string.Equals(t.Id, "oss-cad-suite", StringComparison.OrdinalIgnoreCase));
            if (yosysPin is not null && (profile.YosysRuntime is null || yosysLibrary is null ||
                !SamePath(profile.YosysRuntime.LibraryDirectory, yosysLibrary)))
                missing.Add("Yosys runtime");
            if (yosysPin is not null && string.IsNullOrWhiteSpace(profile.YosysRuntime?.ExpectedVersion))
                missing.Add("Yosys expected version");

            ExternalToolProfileEntry? verilatorProfilePin = profile.Tools.SingleOrDefault(t =>
                string.Equals(t.Id, "verilator", StringComparison.OrdinalIgnoreCase));
            if (verilatorProfilePin is not null && (profile.VerilatorRuntime is null ||
                !SamePath(profile.VerilatorRuntime.BinDirectory, Path.GetDirectoryName(verilatorProfilePin.ExecutablePath)!) ||
                !SamePath(profile.VerilatorRuntime.LibraryDirectory, Path.Combine(
                    Directory.GetParent(profile.VerilatorRuntime.BinDirectory)!.FullName, "lib"))))
                missing.Add("Verilator runtime");
            if (verilatorProfilePin is not null && string.IsNullOrWhiteSpace(profile.VerilatorRuntime?.ExpectedVersion))
                missing.Add("Verilator expected version");
        }

        return missing.Count == 0 ? null :
            "External-tools profile is incomplete, stale or unavailable for: " + string.Join(", ", missing.Distinct(StringComparer.OrdinalIgnoreCase)) +
            ". Availability does not verify bytes or versions; inspect pins explicitly before approving an action.";
    }
}
