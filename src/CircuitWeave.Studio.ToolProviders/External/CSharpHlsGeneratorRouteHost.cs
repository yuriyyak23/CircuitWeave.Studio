using System.Runtime.InteropServices;
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CircuitWeave.Studio.ToolProviders;

namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>
/// Machine-local configuration for Core's generator route. The runtime directory is a
/// composed, immutable Linux root containing the Core producer, pinned SDK, Python, route scripts,
/// and the complete system-library closure. Root-owned key/work/budget/cgroup paths stay in WSL.
/// </summary>
public sealed record CSharpHlsGeneratorRouteProfile(
    string Schema,
    string Distribution,
    string RuntimeDirectory,
    string RuntimeLockFilePath,
    string RuntimeLockSha256,
    string RuntimeSourceSnapshotSha256,
    string HostPinsPath,
    string HostPinsSha256,
    string TrustedPublicKeyPath,
    string TrustedPublicKeySha256,
    string SigningKeyId,
    string CgroupRootWsl,
    string WorkRootWsl,
    string BudgetDirectoryWsl,
    string SigningKeyWsl,
    string PythonRelativePath = "usr/bin/python3",
    string CoreCliRelativePath = "core/CircuitWeave.Cli.dll",
    string DriverRootRelativePath = "core",
    string CoordinatorRelativePath = "core/tools/linux/run-csharp-hls-generator-route.py",
    string ObserverRelativePath = "core/tools/linux/run-csharp-hls-generator-observe.py",
    string DotnetRelativePath = "capture/dotnet/dotnet",
    string BwrapRelativePath = "usr/bin/bwrap",
    string LoaderRelativePath = "usr/lib/x86_64-linux-gnu/ld-linux-x86-64.so.2",
    string LibraryRelativePath = "usr/lib/x86_64-linux-gnu",
    string DashRelativePath = "usr/bin/dash");

public sealed record CSharpHlsGeneratorRoutePreview(
    string CaptureSha256,
    string SemanticContextSha256,
    string RuntimeIdentitySha256,
    string RuntimeLockSha256,
    string HostPinsSha256,
    string TrustedPublicKeySha256,
    string ProducerImageSha256,
    string ProducerSourceSnapshotSha256,
    string SigningKeyId,
    string Boundary,
    string PreviewDigest)
{
    public IReadOnlyList<string?> GeneratorProjectIds { get; init; } = Array.Empty<string?>();
    private int _issued;

    public CSharpHlsGeneratorRouteApproval ApproveOnce()
    {
        if (Interlocked.CompareExchange(ref _issued, 1, 0) != 0)
            throw new InvalidOperationException("This generator-route preview has already been approved.");
        return new(PreviewDigest, Guid.NewGuid().ToString("N"));
    }

    internal bool Consume(CSharpHlsGeneratorRouteApproval approval) => approval.Consume(PreviewDigest);
}

public sealed class CSharpHlsGeneratorRouteApproval
{
    private readonly string _digest;
    private int _consumed;
    internal CSharpHlsGeneratorRouteApproval(string digest, string nonce)
    { _digest = digest; Nonce = nonce; }
    public string Nonce { get; }
    internal bool Consume(string digest) =>
        CryptographicOperations.FixedTimeEquals(Convert.FromHexString(_digest), Convert.FromHexString(digest)) &&
        Interlocked.CompareExchange(ref _consumed, 1, 0) == 0;
}

public sealed class CSharpHlsGeneratorRouteReceipt
{
    internal CSharpHlsGeneratorRouteReceipt(string schema, string status, string captureSha256,
        string hostPinsSha256, string attestationKeyId, string trustedPublicKeySha256,
        IReadOnlyList<CSharpHlsGeneratorRouteStepReceipt> steps, string attachedCaptureSha256,
        string finalHlsRequestSha256, string producerImageSha256, string producerSourceSnapshotSha256)
    {
        Schema = schema; Status = status; CaptureSha256 = captureSha256; HostPinsSha256 = hostPinsSha256;
        AttestationKeyId = attestationKeyId; TrustedPublicKeySha256 = trustedPublicKeySha256;
        Steps = steps;
        AttachedCaptureSha256 = attachedCaptureSha256; FinalHlsRequestSha256 = finalHlsRequestSha256;
        ProducerImageSha256 = producerImageSha256; ProducerSourceSnapshotSha256 = producerSourceSnapshotSha256;
    }
    public string Schema { get; }
    public string Status { get; }
    public string CaptureSha256 { get; }
    public string HostPinsSha256 { get; }
    public string AttestationKeyId { get; }
    public string TrustedPublicKeySha256 { get; }
    public IReadOnlyList<CSharpHlsGeneratorRouteStepReceipt> Steps { get; }
    // Convenience projections retain the existing single-route status UI while the receipt
    // itself carries and validates every node's individual lineage.
    public string GeneratorRequestSha256 => Steps[^1].GeneratorRequestSha256;
    public string RequestDigest => Steps[^1].RequestDigest;
    public string InputSnapshotSha256 => Steps[^1].InputSnapshotSha256;
    public string ManifestSha256 => Steps[^1].ManifestSha256;
    public string AttestationSha256 => Steps[^1].AttestationSha256;
    public string HostBudgetAttestationSha256 => Steps[^1].HostBudgetAttestationSha256;
    public string IsolationReceiptSha256 => Steps[^1].IsolationReceiptSha256;
    public int GeneratedSourceCount => Steps.Sum(step => step.GeneratedSourceCount);
    public bool ZeroOutputObserved => GeneratedSourceCount == 0;
    public string Evidence => "StructuralOnly";
    public string Execution => "NotEstablished";
    public string AttachedCaptureSha256 { get; }
    public string FinalHlsRequestSha256 { get; }
    public string ProducerImageSha256 { get; }
    public string ProducerSourceSnapshotSha256 { get; }
}

public sealed record CSharpHlsGeneratorRouteStepReceipt(string? ProjectId,
    string InputCaptureSha256, string GeneratorRequestSha256, string RequestDigest,
    string InputSnapshotSha256, string ManifestSha256, string AttestationSha256,
    string HostBudgetAttestationSha256, string IsolationReceiptSha256,
    int GeneratedSourceCount, bool ZeroOutputObserved, string Evidence, string Execution,
    string AttachedCaptureSha256);

public sealed class CSharpHlsGeneratorRouteRun
{
    internal CSharpHlsGeneratorRouteRun(byte[] attachedCaptureBytes, string attachedCaptureSha256,
        byte[] finalRequestBytes, string finalRequestSha256, byte[] receiptBytes, string receiptSha256,
        CSharpHlsGeneratorRouteReceipt receipt)
    {
        AttachedCaptureBytes = attachedCaptureBytes; AttachedCaptureSha256 = attachedCaptureSha256;
        FinalRequestBytes = finalRequestBytes; FinalRequestSha256 = finalRequestSha256;
        ReceiptBytes = receiptBytes; ReceiptSha256 = receiptSha256; Receipt = receipt;
    }
    public byte[] AttachedCaptureBytes { get; }
    public string AttachedCaptureSha256 { get; }
    public byte[] FinalRequestBytes { get; }
    public string FinalRequestSha256 { get; }
    public byte[] ReceiptBytes { get; }
    public string ReceiptSha256 { get; }
    public CSharpHlsGeneratorRouteReceipt Receipt { get; }
}

public enum CSharpHlsGeneratorRouteNeed { NotRequired, RequiredForRoot, RequiredForProjectGraph, UnsupportedProjectReference }

/// <summary>Runs and validates Core's pinned child-first generator route after one-use approval.</summary>
public static class CSharpHlsGeneratorRouteHost
{
    public const string ProfileSchema = "circuitweave.studio.csharp-hls-generator-route-profile/v1";
    public const string LockSchema = "circuitweave.studio.csharp-hls-generator-route-runtime-lock/v1";
    public const string ReceiptSchema = "circuitweave.csharp-hls-generator-route-receipt/v2";
    public const int MaximumLockBytes = 8 * 1024 * 1024;
    public const int MaximumFileCount = 10_000;
    public const long MaximumFileBytes = 512L * 1024 * 1024;
    public const long MaximumRuntimeBytes = 8L * 1024 * 1024 * 1024;
    public const int MaximumCaptureBytes = 384 * 1024 * 1024;
    public const int MaximumContextBytes = 12 * 1024 * 1024;
    public const int MaximumHostPinsBytes = 64 * 1024;
    public const int MaximumPublicKeyBytes = 64 * 1024;
    public const int MaximumReceiptBytes = 128 * 1024;
    public const int MaximumOutputBytes = 1024 * 1024;
    private static readonly JsonSerializerOptions ProfileJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow,
        MaxDepth = 8
    };
    private const string RouteCommand = "tools/linux/run-csharp-hls-generator-route.py";
    private const string ObserverCommand = "tools/linux/run-csharp-hls-generator-observe.py";
    private static readonly string[] ReceiptFields =
    [
        "schema", "status", "captureSha256", "hostPinsSha256", "attestationKeyId",
        "trustedPublicKeySha256", "steps", "attachedCaptureSha256", "finalHlsRequestSha256",
        "producerImageSha256", "producerSourceSnapshotSha256"
    ];
    private static readonly string[] StepFields =
    [
        "projectId", "inputCaptureSha256", "generatorRequestSha256", "requestDigest",
        "inputSnapshotSha256", "manifestSha256", "attestationSha256", "hostBudgetAttestationSha256",
        "isolationReceiptSha256", "generatedSourceCount", "zeroOutputObserved", "evidence",
        "execution", "attachedCaptureSha256"
    ];

    public static async Task<CSharpHlsGeneratorRouteRun?> RunApprovedAsync(
        CSharpHlsGeneratorRouteProfile profile,
        CSharpHlsProducerRuntimeProfile producerProfile,
        ReadOnlyMemory<byte> captureBytes,
        ReadOnlyMemory<byte> semanticContextBytes,
        Func<CSharpHlsGeneratorRoutePreview, Task<CSharpHlsGeneratorRouteApproval?>> approve,
        CancellationToken cancellationToken = default,
        IToolProcessRunner? processRunner = null)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(producerProfile);
        ArgumentNullException.ThrowIfNull(approve);
        if (!OperatingSystem.IsWindows() || RuntimeInformation.ProcessArchitecture != Architecture.X64)
            throw new PlatformNotSupportedException("Core generator route currently supports Windows x64 to WSL x64 only.");
        if (captureBytes.Length is < 1 or > MaximumCaptureBytes ||
            semanticContextBytes.Length is < 1 or > MaximumContextBytes)
            throw new InvalidDataException("Generator route capture or semantic context exceeds its byte bound.");
        string captureSha = Sha(captureBytes.Span);
        string contextSha = Sha(semanticContextBytes.Span);
        string?[] expectedProjectIds = AnalyzerNodeOrder(captureBytes.Span);
        if (expectedProjectIds.Length == 0)
            throw new InvalidDataException("Core generator route requires at least one captured analyzer-bearing compilation node.");
        ValidateProfile(profile, producerProfile);
        CSharpHlsProducerRuntimeSnapshot producer = await CSharpHlsProducerRuntimeSnapshot.CaptureAsync(
            producerProfile, cancellationToken).ConfigureAwait(false);
        CSharpHlsGeneratorRouteRuntimeSnapshot runtime = await CSharpHlsGeneratorRouteRuntimeSnapshot.CaptureAsync(
            profile, cancellationToken).ConfigureAwait(false);
        foreach ((string relative, (long bytes, string sha)) in producer.Files)
        {
            string routeRelative = "core/" + relative;
            if (!runtime.Files.TryGetValue(routeRelative, out var routeFile) || routeFile.Bytes != bytes ||
                !EqualDigest(routeFile.Sha256, sha))
                throw new InvalidDataException("Composed generator route runtime Core file differs from the separately pinned producer image: " +
                    relative + " · producer=" + bytes.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" + sha +
                    " · route=" + (runtime.Files.TryGetValue(routeRelative, out routeFile)
                        ? routeFile.Bytes.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" + routeFile.Sha256
                        : "missing"));
        }
        byte[] hostPins = await ReadPinnedFileAsync(profile.HostPinsPath, profile.HostPinsSha256,
            MaximumHostPinsBytes, cancellationToken).ConfigureAwait(false);
        byte[] trustedKey = await ReadPinnedFileAsync(profile.TrustedPublicKeyPath, profile.TrustedPublicKeySha256,
            MaximumPublicKeyBytes, cancellationToken).ConfigureAwait(false);
        if (hostPins.Length == 0 || trustedKey.Length == 0)
            throw new InvalidDataException("Generator route host pins and trusted public key must be nonempty.");

        string previewDigest = HashText(string.Join('\n', captureSha, contextSha, runtime.IdentitySha256,
            profile.RuntimeLockSha256.ToLowerInvariant(),
            profile.HostPinsSha256.ToLowerInvariant(), profile.TrustedPublicKeySha256.ToLowerInvariant(),
            producer.ImageIdentitySha256, producer.SourceSnapshotSha256,
            profile.SigningKeyId, expectedProjectIds.Length.ToString(System.Globalization.CultureInfo.InvariantCulture),
            profile.Distribution, profile.CgroupRootWsl, profile.WorkRootWsl,
            profile.BudgetDirectoryWsl, profile.SigningKeyWsl, "multi-node-route-v2", "network-disabled"));
        CSharpHlsGeneratorRoutePreview preview = new(captureSha, contextSha, runtime.IdentitySha256,
            runtime.LockSha256,
            profile.HostPinsSha256.ToUpperInvariant(), profile.TrustedPublicKeySha256.ToUpperInvariant(),
            producer.ImageIdentitySha256, producer.SourceSnapshotSha256,
            profile.SigningKeyId, "WSL cgroup v2 · Core generator route · " +
                expectedProjectIds.Length.ToString(System.Globalization.CultureInfo.InvariantCulture) +
                " analyzer node(s) · pinned runtime · network disabled", previewDigest)
            { GeneratorProjectIds = Array.AsReadOnly(expectedProjectIds.ToArray()) };
        CSharpHlsGeneratorRouteApproval? approval = await approve(preview).ConfigureAwait(false);
        if (approval is null) return null;
        cancellationToken.ThrowIfCancellationRequested();
        if (!preview.Consume(approval))
            throw new UnauthorizedAccessException("One-use Core generator-route approval is invalid or already consumed.");

        long minimumFree = checked(runtime.TotalBytes + captureBytes.Length + semanticContextBytes.Length +
            hostPins.LongLength + trustedKey.LongLength + 128L * 1024 * 1024);
        DirectoryInfo stage = PrivateWindowsToolStage.Create("cw-generator-route-", compactPath: true);
        string stageRoot = stage.FullName;
        try
        {
            string runtimeRoot = Path.Combine(stageRoot, "runtime");
            string inputRoot = Path.Combine(stageRoot, "input");
            string outputRoot = Path.Combine(stageRoot, "output");
            string driveRoot = Path.GetPathRoot(stageRoot) ?? throw new InvalidDataException("Private route stage has no drive root.");
            if (new DriveInfo(driveRoot).AvailableFreeSpace < minimumFree)
                throw new IOException("Insufficient local disk space for the pinned generator route stage.");
            await runtime.CopyToAsync(runtimeRoot, cancellationToken).ConfigureAwait(false);
            Directory.CreateDirectory(inputRoot);
            Directory.CreateDirectory(outputRoot);
            string capturePath = Path.Combine(inputRoot, "capture.json");
            string contextPath = Path.Combine(inputRoot, "semantic-context-v1.json");
            string pinsPath = Path.Combine(inputRoot, "host-pins.json");
            string publicKeyPath = Path.Combine(inputRoot, "trusted-public-key.pem");
            await File.WriteAllBytesAsync(capturePath, captureBytes, cancellationToken).ConfigureAwait(false);
            await File.WriteAllBytesAsync(contextPath, semanticContextBytes, cancellationToken).ConfigureAwait(false);
            await File.WriteAllBytesAsync(pinsPath, hostPins, cancellationToken).ConfigureAwait(false);
            await File.WriteAllBytesAsync(publicKeyPath, trustedKey, cancellationToken).ConfigureAwait(false);
            string attachedPath = Path.Combine(outputRoot, "attached-capture.json");
            string requestPath = Path.Combine(outputRoot, "request.json");
            string receiptPath = Path.Combine(outputRoot, "route-receipt.json");

            Dictionary<string, string> runtimePins = runtime.Files.ToDictionary(row => row.Key,
                row => row.Value.Sha256, StringComparer.Ordinal);
            await using PinnedRuntimeLease runtimeLease = await PinnedRuntimeLease.OpenAsync(stageRoot,
                runtimeRoot, runtimePins, cancellationToken).ConfigureAwait(false);
            await using FileStream captureLease = OpenReadLease(capturePath, MaximumCaptureBytes);
            await using FileStream contextLease = OpenReadLease(contextPath, MaximumContextBytes);
            await using FileStream pinsLease = OpenReadLease(pinsPath, MaximumHostPinsBytes);
            await using FileStream keyLease = OpenReadLease(publicKeyPath, MaximumPublicKeyBytes);
            if (!EqualDigest(await ShaAsync(captureLease, cancellationToken).ConfigureAwait(false), captureSha) ||
                !EqualDigest(await ShaAsync(contextLease, cancellationToken).ConfigureAwait(false), contextSha) ||
                !EqualDigest(await ShaAsync(pinsLease, cancellationToken).ConfigureAwait(false), profile.HostPinsSha256) ||
                !EqualDigest(await ShaAsync(keyLease, cancellationToken).ConfigureAwait(false), profile.TrustedPublicKeySha256))
                throw new InvalidDataException("STALE: staged generator route input differs from its approved SHA pin.");

            string runtimeWsl = ToWslPath(runtimeRoot);
            string guestPath(string relative) => runtimeWsl + "/" + relative;
            string stageWsl = ToWslPath(stageRoot);
            string inputWsl = stageWsl + "/input";
            string systemRoot = Environment.GetEnvironmentVariable("SystemRoot") ??
                throw new InvalidDataException("Windows system root is unavailable.");
            string wslExe = Path.Combine(systemRoot, "System32", "wsl.exe");
            SafeToolPaths.CheckComponentsNoLinks(wslExe, directory: false);
            Dictionary<string, string> environment = new(StringComparer.OrdinalIgnoreCase)
            { ["SystemRoot"] = systemRoot, ["WINDIR"] = systemRoot, ["PATH"] = Path.Combine(systemRoot, "System32") };
            IToolProcessRunner runner = processRunner ?? new BoundedProcessRunner();
            await using WslPrivateOutputStage privateOutput = await WslPrivateOutputStage.CreateAsync(
                runner, wslExe, profile.Distribution, stageRoot, environment,
                allowSandboxWriter: false, cancellationToken).ConfigureAwait(false);
            string outputWsl = privateOutput.DirectoryWsl;
            string[] routeArgs =
            [
                "--capture", inputWsl + "/capture.json", "--capture-sha256", captureSha,
                "--context", inputWsl + "/semantic-context-v1.json",
                "--host-pins", inputWsl + "/host-pins.json", "--host-pins-sha256", profile.HostPinsSha256,
                "--dotnet", guestPath(profile.DotnetRelativePath), "--generator-runtime-root", guestPath("capture/dotnet"),
                "--core-cli", guestPath(profile.CoreCliRelativePath),
                "--core-cli-sha256", GetRuntimePin(runtime, profile.CoreCliRelativePath),
                "--observer-wrapper", guestPath(profile.ObserverRelativePath),
                "--runtime-root", runtimeWsl, "--driver-root", guestPath(profile.DriverRootRelativePath),
                "--bwrap", guestPath(profile.BwrapRelativePath), "--cgroup-root", profile.CgroupRootWsl,
                "--work-root", profile.WorkRootWsl, "--budget-directory", profile.BudgetDirectoryWsl,
                "--signing-key", profile.SigningKeyWsl, "--signing-key-id", profile.SigningKeyId,
                "--trusted-public-key", inputWsl + "/trusted-public-key.pem",
                "--trusted-public-key-sha256", profile.TrustedPublicKeySha256,
                "--producer-image-sha256", producer.ImageIdentitySha256,
                "--producer-source-snapshot-sha256", producer.SourceSnapshotSha256,
                "--attached-capture-output", outputWsl + "/attached-capture.json",
                "--request-output", outputWsl + "/request.json",
                "--receipt-output", outputWsl + "/route-receipt.json"
            ];
            ToolProcessResult process = await WslCgroupProcessRunner.RunRootGeneratorRouteAsync(
                runner, wslExe, profile.Distribution, runtimeWsl, guestPath(profile.LoaderRelativePath),
                guestPath(profile.LibraryRelativePath), guestPath(profile.DashRelativePath),
                guestPath(profile.PythonRelativePath), guestPath(profile.DriverRootRelativePath),
                guestPath(profile.CoordinatorRelativePath), routeArgs, stageRoot,
                runtime.ExecutableFiles.Order(StringComparer.Ordinal).ToArray(), environment,
                MaximumOutputBytes, TimeSpan.FromMinutes(checked(expectedProjectIds.Length * 60 + 40)), cancellationToken,
                // Project captures can contain the full SDK reference surface for every node.
                // Keep the route coordinator isolated but allow that exact, pinned input to be
                // materialized without the former 1 GiB host-side OOM ceiling.
                memoryLimitBytes: 16L * 1024 * 1024 * 1024,
                shellLoaderWsl: guestPath(profile.LoaderRelativePath),
                shellLibraryWsl: guestPath(profile.LibraryRelativePath)).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            if (process.OutputTruncated || process.ExitCode != 0)
                throw new InvalidDataException("Core generator route refused the approved input (exit " +
                    process.ExitCode.ToString(System.Globalization.CultureInfo.InvariantCulture) + "): " +
                    TrimDiagnostic(process.StderrText + " " + process.StdoutText));

            byte[] attached = await privateOutput.ReadFileAsync("attached-capture.json", MaximumCaptureBytes, cancellationToken).ConfigureAwait(false);
            byte[] request = await privateOutput.ReadFileAsync("request.json", MaximumCaptureBytes, cancellationToken).ConfigureAwait(false);
            byte[] receiptBytes = await privateOutput.ReadFileAsync("route-receipt.json", MaximumReceiptBytes, cancellationToken).ConfigureAwait(false);
            string attachedSha = Sha(attached);
            string requestSha = Sha(request);
            string receiptSha = Sha(receiptBytes);
            CSharpHlsGeneratorRouteReceipt receipt = ParseAndValidateReceipt(receiptBytes, captureSha,
                expectedProjectIds, profile, producer.ImageIdentitySha256, producer.SourceSnapshotSha256,
                attachedSha, requestSha);
            using JsonDocument response = JsonDocument.Parse(process.StandardOutput,
                new JsonDocumentOptions { MaxDepth = 8 });
            JsonElement responseRoot = response.RootElement;
            if (responseRoot.ValueKind != JsonValueKind.Object || Text(responseRoot, "status") != "Ready" ||
                Text(responseRoot, "code") != "CWHLS4000" ||
                !EqualDigest(Text(responseRoot, "attachedCaptureSha256"), attachedSha) ||
                !EqualDigest(Text(responseRoot, "finalHlsRequestSha256"), requestSha) ||
                !EqualDigest(Text(responseRoot, "receiptSha256"), receiptSha) ||
                Number(responseRoot, "generatedSourceCount") != receipt.GeneratedSourceCount ||
                Boolean(responseRoot, "zeroOutputObserved") != receipt.ZeroOutputObserved)
                throw new InvalidDataException("Core generator route stdout does not bind its receipt and output bytes.");
            return new(attached, attachedSha, request, requestSha, receiptBytes, receiptSha, receipt);
        }
        finally
        {
            CSharpHlsProducerHost.RemoveStage(stageRoot);
        }
    }

    public static async Task<CSharpHlsGeneratorRouteProfile> ReadProfileAsync(
        string path, string expectedSha256, CancellationToken cancellationToken = default)
    {
        byte[] bytes = await ReadPinnedFileAsync(path, expectedSha256, 64 * 1024, cancellationToken)
            .ConfigureAwait(false);
        using JsonDocument document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 8 });
        RequireUniqueProperties(document.RootElement);
        CSharpHlsGeneratorRouteProfile profile = JsonSerializer.Deserialize<CSharpHlsGeneratorRouteProfile>(
            bytes, ProfileJson) ?? throw new InvalidDataException("Generator route profile is empty.");
        if (profile.Schema != ProfileSchema || !IsSha(profile.RuntimeLockSha256) ||
            !IsSha(profile.RuntimeSourceSnapshotSha256) || !IsSha(profile.HostPinsSha256) ||
            !IsSha(profile.TrustedPublicKeySha256) || string.IsNullOrWhiteSpace(profile.SigningKeyId) ||
            profile.SigningKeyId.Length > 128)
            throw new InvalidDataException("Generator route profile schema or SHA pins are invalid.");
        foreach (string value in new[] { profile.CgroupRootWsl, profile.WorkRootWsl,
                     profile.BudgetDirectoryWsl, profile.SigningKeyWsl })
            ValidateWslAbsolutePath(value, "Generator route WSL host path");
        foreach (string value in new[] { profile.PythonRelativePath, profile.CoreCliRelativePath,
                     profile.DriverRootRelativePath, profile.CoordinatorRelativePath, profile.ObserverRelativePath,
                     profile.DotnetRelativePath, profile.BwrapRelativePath, profile.LoaderRelativePath,
                     profile.LibraryRelativePath, profile.DashRelativePath })
            ValidateRelativePath(value);
        if (profile.CoordinatorRelativePath != profile.DriverRootRelativePath.TrimEnd('/') + "/" + RouteCommand ||
            profile.ObserverRelativePath != profile.DriverRootRelativePath.TrimEnd('/') + "/" + ObserverCommand)
            throw new InvalidDataException("Generator route profile must select the locked Core route and observer entrypoints.");
        return profile;
    }

    internal static CSharpHlsGeneratorRouteReceipt ParseAndValidateReceipt(ReadOnlySpan<byte> bytes,
        string captureSha, IReadOnlyList<string?> expectedProjectIds,
        CSharpHlsGeneratorRouteProfile profile, string producerImageSha256, string producerSourceSnapshotSha256,
        string attachedSha, string requestSha)
    {
        using JsonDocument document = JsonDocument.Parse(bytes.ToArray(), new JsonDocumentOptions { MaxDepth = 8 });
        JsonElement root = document.RootElement;
        RequireUniqueProperties(root);
        if (root.ValueKind != JsonValueKind.Object || root.EnumerateObject().Count() != ReceiptFields.Length ||
            ReceiptFields.Any(field => !root.TryGetProperty(field, out _)))
            throw new InvalidDataException("Generator route receipt has missing or unknown fields.");
        if (!root.TryGetProperty("steps", out JsonElement stepsElement) ||
            stepsElement.ValueKind != JsonValueKind.Array || stepsElement.GetArrayLength() != expectedProjectIds.Count ||
            expectedProjectIds.Count is < 1 or > 65)
            throw new InvalidDataException("Generator route receipt steps do not match the captured analyzer graph.");
        List<CSharpHlsGeneratorRouteStepReceipt> steps = [];
        string expectedInputCaptureSha = captureSha;
        int totalGeneratedSources = 0;
        int stepIndex = 0;
        HashSet<string> projectIds = new(StringComparer.Ordinal);
        foreach (JsonElement item in stepsElement.EnumerateArray())
        {
            RequireExactFields(item, StepFields, "Generator route step");
            string? projectId = item.GetProperty("projectId").ValueKind switch
            {
                JsonValueKind.Null => null,
                JsonValueKind.String => item.GetProperty("projectId").GetString(),
                _ => throw new InvalidDataException("Generator route project ID must be a string or null for the root.")
            };
            if (!string.Equals(projectId, expectedProjectIds[stepIndex], StringComparison.Ordinal) ||
                projectId is not null && (projectId.Length > 256 || !projectIds.Add(projectId)))
                throw new InvalidDataException("Generator route step order or project IDs differ from the captured child-first graph.");
            CSharpHlsGeneratorRouteStepReceipt step = new(projectId,
                Text(item, "inputCaptureSha256"), Text(item, "generatorRequestSha256"), Text(item, "requestDigest"),
                Text(item, "inputSnapshotSha256"), Text(item, "manifestSha256"), Text(item, "attestationSha256"),
                Text(item, "hostBudgetAttestationSha256"), Text(item, "isolationReceiptSha256"),
                Number(item, "generatedSourceCount"), Boolean(item, "zeroOutputObserved"),
                Text(item, "evidence"), Text(item, "execution"), Text(item, "attachedCaptureSha256"));
            if (!EqualDigest(step.InputCaptureSha256, expectedInputCaptureSha) ||
                step.GeneratedSourceCount is < 0 or > 2048 ||
                step.ZeroOutputObserved != (step.GeneratedSourceCount == 0) ||
                step.Evidence != "StructuralOnly" || step.Execution != "NotEstablished")
                throw new InvalidDataException("Generator route step capture chain, output count or bounded evidence is invalid.");
            totalGeneratedSources = checked(totalGeneratedSources + step.GeneratedSourceCount);
            if (totalGeneratedSources > 8192)
                throw new InvalidDataException("Generator route aggregate output count exceeds the 8192-source bound.");
            foreach (string digest in new[] { step.GeneratorRequestSha256, step.RequestDigest,
                         step.InputSnapshotSha256, step.ManifestSha256, step.AttestationSha256,
                         step.HostBudgetAttestationSha256, step.IsolationReceiptSha256,
                         step.AttachedCaptureSha256 })
                RequireSha(digest, "generator route step digest");
            expectedInputCaptureSha = step.AttachedCaptureSha256;
            steps.Add(step);
            stepIndex++;
        }
        CSharpHlsGeneratorRouteReceipt receipt = new(
            Text(root, "schema"), Text(root, "status"), Text(root, "captureSha256"),
            Text(root, "hostPinsSha256"), Text(root, "attestationKeyId"),
            Text(root, "trustedPublicKeySha256"), steps, Text(root, "attachedCaptureSha256"),
            Text(root, "finalHlsRequestSha256"), Text(root, "producerImageSha256"),
            Text(root, "producerSourceSnapshotSha256"));
        if (receipt.Schema != ReceiptSchema || receipt.Status != "Ready" ||
            !EqualDigest(receipt.CaptureSha256, captureSha) ||
            !EqualDigest(receipt.HostPinsSha256, profile.HostPinsSha256) ||
            !EqualDigest(receipt.TrustedPublicKeySha256, profile.TrustedPublicKeySha256) ||
            !EqualDigest(receipt.AttachedCaptureSha256, attachedSha) ||
            !EqualDigest(receipt.AttachedCaptureSha256, expectedInputCaptureSha) ||
            !EqualDigest(receipt.FinalHlsRequestSha256, requestSha) ||
            !EqualDigest(receipt.ProducerImageSha256, producerImageSha256) ||
            !EqualDigest(receipt.ProducerSourceSnapshotSha256, producerSourceSnapshotSha256) ||
            !string.Equals(receipt.AttestationKeyId, profile.SigningKeyId, StringComparison.Ordinal) ||
            receipt.Steps.Count != expectedProjectIds.Count)
            throw new InvalidDataException("Generator route receipt does not bind approved inputs, output bytes, trust identity, or bounded evidence.");
        return receipt;
    }

    private static void RequireExactFields(JsonElement value, IReadOnlyCollection<string> expected, string subject)
    {
        if (value.ValueKind != JsonValueKind.Object || value.EnumerateObject().Count() != expected.Count ||
            expected.Any(name => !value.TryGetProperty(name, out _)))
            throw new InvalidDataException(subject + " has missing or unknown fields.");
    }

    private static void ValidateProfile(CSharpHlsGeneratorRouteProfile profile, CSharpHlsProducerRuntimeProfile producer)
    {
        if (profile.Schema != ProfileSchema || profile.Distribution is not ("Ubuntu" or "Ubuntu-24.04") ||
            !string.Equals(profile.Distribution, producer.Distribution, StringComparison.Ordinal) ||
            !IsSha(profile.RuntimeLockSha256) || !IsSha(profile.RuntimeSourceSnapshotSha256) ||
            !IsSha(profile.HostPinsSha256) || !IsSha(profile.TrustedPublicKeySha256) ||
            !IsSha(producer.LockFileSha256) || !IsSha(producer.SourceSnapshotSha256) ||
            string.IsNullOrWhiteSpace(profile.SigningKeyId) || profile.SigningKeyId.Length > 128)
            throw new InvalidDataException("Generator route profile distribution or external SHA pins are invalid.");
        foreach (string path in new[] { profile.CgroupRootWsl, profile.WorkRootWsl,
                     profile.BudgetDirectoryWsl, profile.SigningKeyWsl })
            ValidateWslAbsolutePath(path, "Generator route WSL host path");
        foreach (string relative in new[] { profile.PythonRelativePath, profile.CoreCliRelativePath,
                     profile.DriverRootRelativePath, profile.CoordinatorRelativePath, profile.ObserverRelativePath,
                     profile.DotnetRelativePath, profile.BwrapRelativePath, profile.LoaderRelativePath,
                     profile.LibraryRelativePath, profile.DashRelativePath })
            ValidateRelativePath(relative);
        if (profile.CoordinatorRelativePath != profile.DriverRootRelativePath.TrimEnd('/') + "/" + RouteCommand ||
            profile.ObserverRelativePath != profile.DriverRootRelativePath.TrimEnd('/') + "/" + ObserverCommand)
            throw new InvalidDataException("Generator route scripts must be the locked Core driver entrypoints.");
        foreach (string path in new[] { profile.RuntimeDirectory, profile.RuntimeLockFilePath,
                     profile.HostPinsPath, profile.TrustedPublicKeyPath })
            _ = SafeToolPaths.RequireCanonicalAbsolute(path);
        if (producer.GeneratorAttestationPublicKeyPath is not { } trustedPath ||
            producer.GeneratorAttestationPublicKeySha256 is not { } trustedSha ||
            producer.GeneratorAttestationKeyId is not { } keyId ||
            !string.Equals(Path.GetFullPath(trustedPath), Path.GetFullPath(profile.TrustedPublicKeyPath), StringComparison.OrdinalIgnoreCase) ||
            !EqualDigest(trustedSha, profile.TrustedPublicKeySha256) ||
            !string.Equals(keyId, profile.SigningKeyId, StringComparison.Ordinal))
            throw new InvalidDataException("Generator route trust pins differ from the producer host's trusted attestation key.");
    }

    public static CSharpHlsGeneratorRouteNeed ClassifyCapture(ReadOnlySpan<byte> captureBytes)
    {
        string?[] order = AnalyzerNodeOrder(captureBytes);
        if (order.Length == 0) return CSharpHlsGeneratorRouteNeed.NotRequired;
        return order.Any(projectId => projectId is not null)
            ? CSharpHlsGeneratorRouteNeed.RequiredForProjectGraph
            : CSharpHlsGeneratorRouteNeed.RequiredForRoot;
    }

    private static string?[] AnalyzerNodeOrder(ReadOnlySpan<byte> captureBytes)
    {
        using JsonDocument document = JsonDocument.Parse(captureBytes.ToArray(), new JsonDocumentOptions { MaxDepth = 32 });
        JsonElement root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("snapshot", out JsonElement snapshot) ||
            snapshot.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Core project capture is malformed for generator-route classification.");
        static bool HasAnalyzers(JsonElement owner)
        {
            if (owner.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Generator capture node is malformed.");
            if (!owner.TryGetProperty("generatorInputs", out JsonElement inputs) || inputs.ValueKind == JsonValueKind.Null)
                return false;
            if (inputs.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Generator inputs are malformed.");
            if (!inputs.TryGetProperty("analyzers", out JsonElement analyzers) || analyzers.ValueKind != JsonValueKind.Array)
                throw new InvalidDataException("Generator analyzer list is missing or malformed.");
            return analyzers.GetArrayLength() != 0;
        }
        static bool HasExistingObservation(JsonElement owner) =>
            HasNonNull(owner, "generatorObservation") || HasNonNull(owner, "generatorAttestation") ||
            HasNonNull(owner, "generatedSources");

        static bool HasNonNull(JsonElement owner, string property) =>
            owner.TryGetProperty(property, out JsonElement value) && value.ValueKind != JsonValueKind.Null;
        if (!snapshot.TryGetProperty("projectReferences", out JsonElement references) || references.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("Captured project references are malformed.");
        List<string?> order = [];
        HashSet<string> ids = new(StringComparer.Ordinal);
        int visited = 0;
        void Visit(JsonElement nodes, int depth)
        {
            if (depth > 6) throw new InvalidDataException("Captured project graph exceeds the Core route depth bound.");
            foreach (JsonElement node in nodes.EnumerateArray())
            {
                if (++visited > 64) throw new InvalidDataException("Captured project graph exceeds the Core route node bound.");
                if (node.ValueKind != JsonValueKind.Object || !node.TryGetProperty("projectId", out JsonElement idElement) ||
                    idElement.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(idElement.GetString()) ||
                    !ids.Add(idElement.GetString()!))
                    throw new InvalidDataException("Captured project IDs are missing or duplicated.");
                if (!node.TryGetProperty("projectReferences", out JsonElement children) || children.ValueKind != JsonValueKind.Array)
                    throw new InvalidDataException("Captured project-reference children are malformed.");
                Visit(children, depth + 1);
                if (HasAnalyzers(node))
                {
                    if (HasExistingObservation(node))
                        throw new InvalidDataException("Analyzer-bearing ProjectReference already has generator output or observation; route requires a fresh node.");
                    order.Add(idElement.GetString());
                }
            }
        }
        Visit(references, 1);
        if (HasAnalyzers(snapshot))
        {
            if (HasExistingObservation(snapshot))
                throw new InvalidDataException("Root analyzer inputs already have generator output or observation; route requires a fresh capture.");
            order.Add(null);
        }
        return order.ToArray();
    }

    private static string GetRuntimePin(CSharpHlsGeneratorRouteRuntimeSnapshot snapshot, string relative) =>
        snapshot.Files.TryGetValue(relative, out var file) ? file.Sha256 :
            throw new InvalidDataException("Generator route runtime lock does not include the Core CLI.");

    private static async Task<byte[]> ReadPinnedFileAsync(string path, string expectedSha, int maximumBytes,
        CancellationToken token)
    {
        string absolute = SafeToolPaths.RequireCanonicalAbsolute(path);
        SafeToolPaths.CheckComponentsNoLinks(absolute, directory: false);
        await using FileStream stream = new(absolute, FileMode.Open, FileAccess.Read, FileShare.Read,
            65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
        if (stream.Length is < 1 || stream.Length > maximumBytes)
            throw new InvalidDataException("Pinned generator route input exceeds its byte bound.");
        byte[] bytes = new byte[checked((int)stream.Length)];
        await stream.ReadExactlyAsync(bytes, token).ConfigureAwait(false);
        if (!EqualDigest(Sha(bytes), expectedSha)) throw new InvalidDataException("STALE: generator route file differs from its external SHA pin.");
        return bytes;
    }

    private static FileStream OpenReadLease(string path, int maxBytes)
    {
        SafeToolPaths.CheckComponentsNoLinks(path, directory: false);
        FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
        if (stream.Length is < 1 || stream.Length > maxBytes)
        { stream.Dispose(); throw new InvalidDataException("Staged generator route input exceeds its byte bound."); }
        return stream;
    }

    private static async Task<byte[]> ReadBoundedFileAsync(string path, int maximumBytes, CancellationToken token)
    {
        SafeToolPaths.CheckComponentsNoLinks(path, directory: false);
        await using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
        if (stream.Length is < 1 || stream.Length > maximumBytes)
            throw new InvalidDataException("Core generator route output is outside its byte bound.");
        byte[] bytes = new byte[checked((int)stream.Length)];
        await stream.ReadExactlyAsync(bytes, token).ConfigureAwait(false);
        return bytes;
    }

    private static string ToWslPath(string path)
    {
        string full = SafeToolPaths.RequireCanonicalAbsolute(path);
        string? drive = Path.GetPathRoot(full);
        if (drive is null || drive.Length != 3 || drive[1] != ':' || new DriveInfo(drive).DriveType != DriveType.Fixed)
            throw new InvalidDataException("Pinned generator route staging requires a local fixed Windows drive.");
        SafeToolPaths.CheckComponentsNoLinks(full, directory: true);
        return "/mnt/" + char.ToLowerInvariant(drive[0]) + "/" + full[3..].Replace('\\', '/');
    }

    private static void ValidateWslAbsolutePath(string value, string context)
    {
        if (value.Length is < 2 or > 4096 || value[0] != '/' || value.Any(char.IsControl) ||
            value.Split('/').Any(part => part is "." or ".."))
            throw new InvalidDataException(context + " is not canonical.");
    }

    private static void ValidateRelativePath(string value)
    {
        if (value.Length is < 1 or > 1024 || value[0] == '/' || value.Contains('\\') ||
            !Regex.IsMatch(value, @"\A[A-Za-z0-9._+/-]+\z", RegexOptions.CultureInvariant) ||
            value.Split('/').Any(part => part.Length == 0 || part is "." or ".."))
            throw new InvalidDataException("Generator route runtime path is unsafe or non-canonical.");
    }

    private static void RequireUniqueProperties(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Object)
        {
            HashSet<string> names = new(StringComparer.Ordinal);
            foreach (JsonProperty property in value.EnumerateObject())
            {
                if (!names.Add(property.Name)) throw new InvalidDataException("Generator route receipt contains a duplicate property.");
                RequireUniqueProperties(property.Value);
            }
        }
        else if (value.ValueKind == JsonValueKind.Array)
            foreach (JsonElement item in value.EnumerateArray()) RequireUniqueProperties(item);
    }

    private static string Text(JsonElement owner, string name) => owner.ValueKind == JsonValueKind.Object &&
        owner.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String && value.GetString() is { } text
        ? text : throw new InvalidDataException("Generator route field is missing or not a string: " + name);
    private static int Number(JsonElement owner, string name) => owner.ValueKind == JsonValueKind.Object &&
        owner.TryGetProperty(name, out JsonElement value) && value.TryGetInt32(out int number)
        ? number : throw new InvalidDataException("Generator route field is missing or not an integer: " + name);
    private static bool Boolean(JsonElement owner, string name) => owner.ValueKind == JsonValueKind.Object &&
        owner.TryGetProperty(name, out JsonElement value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False
        ? value.GetBoolean() : throw new InvalidDataException("Generator route field is missing or not boolean: " + name);
    private static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    private static async Task<string> ShaAsync(Stream stream, CancellationToken token) =>
        Convert.ToHexString(await SHA256.HashDataAsync(stream, token).ConfigureAwait(false)).ToLowerInvariant();
    private static string HashText(string value) => Sha(Encoding.UTF8.GetBytes(value));
    private static bool IsSha(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);
    private static void RequireSha(string? value, string field)
    { if (!IsSha(value)) throw new InvalidDataException(field + " is malformed."); }
    private static bool EqualDigest(string? left, string? right) => IsSha(left) && IsSha(right) &&
        CryptographicOperations.FixedTimeEquals(Convert.FromHexString(left!), Convert.FromHexString(right!));
    private static string TrimDiagnostic(string value)
    { value = value.Trim(); return value.Length <= 768 ? value : value[..768]; }
}

/// <summary>SHA-locked, complete runtime root needed by the Core multi-node generator coordinator.</summary>
public sealed class CSharpHlsGeneratorRouteRuntimeSnapshot
{
    public const int MaximumLockBytes = CSharpHlsGeneratorRouteHost.MaximumLockBytes;
    public const int MaximumFileCount = CSharpHlsGeneratorRouteHost.MaximumFileCount;
    public const long MaximumFileBytes = CSharpHlsGeneratorRouteHost.MaximumFileBytes;
    public const long MaximumTotalBytes = CSharpHlsGeneratorRouteHost.MaximumRuntimeBytes;
    public string RuntimeDirectory { get; }
    public string LockFilePath { get; }
    public string LockSha256 { get; }
    public string IdentitySha256 { get; }
    public IReadOnlySet<string> ExecutableFiles { get; }
    public long TotalBytes { get; }
    public IReadOnlyDictionary<string, (long Bytes, string Sha256)> Files { get; }

    private CSharpHlsGeneratorRouteRuntimeSnapshot(string runtimeDirectory, string lockFilePath,
        string lockSha256, long totalBytes, IReadOnlyDictionary<string, (long, string)> files,
        IReadOnlySet<string> executableFiles)
    {
        RuntimeDirectory = runtimeDirectory; LockFilePath = lockFilePath; LockSha256 = lockSha256;
        TotalBytes = totalBytes; Files = files; ExecutableFiles = executableFiles;
        IdentitySha256 = ComputeRuntimeIdentity(files, executableFiles);
    }

    public static async Task<CSharpHlsGeneratorRouteRuntimeSnapshot> CaptureAsync(
        CSharpHlsGeneratorRouteProfile profile, CancellationToken cancellationToken = default)
    {
        string root = SafeToolPaths.RequireCanonicalAbsolute(profile.RuntimeDirectory);
        string lockPath = SafeToolPaths.RequireCanonicalAbsolute(profile.RuntimeLockFilePath);
        SafeToolPaths.CheckComponentsNoLinks(root, directory: true);
        SafeToolPaths.CheckComponentsNoLinks(lockPath, directory: false);
        await using FileStream lockStream = new(lockPath, FileMode.Open, FileAccess.Read, FileShare.Read,
            65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
        if (lockStream.Length is < 1 || lockStream.Length > MaximumLockBytes ||
            !await MatchesAsync(lockStream, profile.RuntimeLockSha256, cancellationToken).ConfigureAwait(false))
            throw new InvalidDataException("Generator route runtime lock is absent, oversized, or differs from its SHA pin.");
        lockStream.Position = 0;
        byte[] bytes = new byte[checked((int)lockStream.Length)];
        await lockStream.ReadExactlyAsync(bytes, cancellationToken).ConfigureAwait(false);
        using JsonDocument document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 12 });
        JsonElement documentRoot = document.RootElement;
        RequireUnique(documentRoot);
        if (documentRoot.ValueKind != JsonValueKind.Object ||
            documentRoot.GetProperty("schema").GetString() != CSharpHlsGeneratorRouteHost.LockSchema ||
            RequiredText(documentRoot, "runtime") != "csharp-hls-generator-route-runtime" ||
            RequiredText(documentRoot, "rid") != "linux-x64" ||
            documentRoot.EnumerateObject().Count() != 7)
            throw new InvalidDataException("Generator route runtime lock schema or fields are unsupported.");
        string sourceSnapshot = RequiredText(documentRoot, "sourceSnapshotSha256");
        if (!Equal(sourceSnapshot, profile.RuntimeSourceSnapshotSha256))
            throw new InvalidDataException("Generator route runtime source snapshot differs from its profile pin.");
        JsonElement fileArray = documentRoot.GetProperty("files");
        if (fileArray.ValueKind != JsonValueKind.Array || fileArray.GetArrayLength() is < 1 or > MaximumFileCount ||
            documentRoot.GetProperty("fileCount").GetInt32() != fileArray.GetArrayLength())
            throw new InvalidDataException("Generator route runtime lock file count is invalid.");
        SortedDictionary<string, (long Bytes, string Sha256)> files = new(StringComparer.Ordinal);
        HashSet<string> executableFiles = new(StringComparer.Ordinal);
        HashSet<string> folded = new(StringComparer.OrdinalIgnoreCase);
        string previous = "";
        long total = 0;
        foreach (JsonElement entry in fileArray.EnumerateArray())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (entry.ValueKind != JsonValueKind.Object || entry.EnumerateObject().Count() != 4)
                throw new InvalidDataException("Generator route runtime lock entry fields are invalid.");
            string relative = RequiredText(entry, "path");
            ValidateRuntimeRelative(relative);
            long count = entry.GetProperty("bytes").GetInt64();
            string sha = RequiredText(entry, "sha256");
            bool executable = entry.GetProperty("executable").ValueKind == JsonValueKind.True;
            if (entry.GetProperty("executable").ValueKind is not (JsonValueKind.True or JsonValueKind.False) ||
                count is < 0 or > MaximumFileBytes || !IsSha(sha) ||
                (previous.Length > 0 && string.CompareOrdinal(previous, relative) >= 0) ||
                !files.TryAdd(relative, (count, sha)) || !folded.Add(relative))
                throw new InvalidDataException("Generator route runtime lock contains an invalid or duplicate entry.");
            if (executable) executableFiles.Add(relative);
            previous = relative;
            total = checked(total + count);
            if (total > MaximumTotalBytes) throw new InvalidDataException("Generator route runtime exceeds its aggregate byte bound.");
            string path = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
            SafeToolPaths.CheckComponentsNoLinks(path, directory: false);
            await using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read,
                65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
            if (stream.Length != count || !await FileMatchesAsync(stream, count, sha, cancellationToken).ConfigureAwait(false))
                throw new InvalidDataException("STALE: generator route runtime differs from its locked file: " + relative);
        }
        if (total != documentRoot.GetProperty("totalBytes").GetInt64())
            throw new InvalidDataException("Generator route runtime lock total does not match its files.");
        ValidateCompleteClosure(root, files.Keys.ToHashSet(StringComparer.Ordinal));
        foreach (string required in new[] { profile.PythonRelativePath, profile.CoreCliRelativePath,
                     profile.CoordinatorRelativePath, profile.ObserverRelativePath, profile.DotnetRelativePath,
                     profile.BwrapRelativePath, profile.LoaderRelativePath, profile.DashRelativePath,
                     "usr/bin/cw-cgroup-dir" })
            if (!files.ContainsKey(required)) throw new InvalidDataException("Generator route runtime lock omits required file: " + required);
        foreach (string executable in new[] { profile.PythonRelativePath, profile.DotnetRelativePath,
                     profile.BwrapRelativePath, profile.LoaderRelativePath, profile.DashRelativePath,
                     "usr/bin/cw-cgroup-dir" })
            if (!executableFiles.Contains(executable))
                throw new InvalidDataException("Generator route runtime lock does not mark an invoked Linux binary executable: " + executable);
        foreach (string elf in new[] { profile.PythonRelativePath, profile.DotnetRelativePath,
                     profile.BwrapRelativePath, profile.LoaderRelativePath, profile.DashRelativePath })
            await ValidateLinuxX64ElfAsync(Path.Combine(root, elf.Replace('/', Path.DirectorySeparatorChar)),
                cancellationToken).ConfigureAwait(false);
        return new(root, lockPath, profile.RuntimeLockSha256.ToUpperInvariant(), total, files, executableFiles);
    }

    public async Task CopyToAsync(string destinationDirectory, CancellationToken cancellationToken)
    {
        string destination = SafeToolPaths.RequireCanonicalAbsolute(destinationDirectory);
        if (Directory.Exists(destination) || File.Exists(destination))
            throw new IOException("Generator route runtime destination must be new.");
        Directory.CreateDirectory(destination);
        foreach ((string relative, (long size, string sha)) in Files)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string source = Path.Combine(RuntimeDirectory, relative.Replace('/', Path.DirectorySeparatorChar));
            string target = Path.Combine(destination, relative.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            await using FileStream input = new(source, FileMode.Open, FileAccess.Read, FileShare.Read,
                65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
            await using FileStream output = new(target, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
            using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            byte[] buffer = new byte[65536]; long copied = 0; int read;
            while ((read = await input.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) != 0)
            {
                copied = checked(copied + read);
                if (copied > size) throw new InvalidDataException("Generator route runtime grew while being staged.");
                hash.AppendData(buffer, 0, read);
                await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
            }
            await output.FlushAsync(cancellationToken).ConfigureAwait(false);
            if (copied != size || !CryptographicOperations.FixedTimeEquals(hash.GetHashAndReset(), Convert.FromHexString(sha)))
                throw new InvalidDataException("STALE: generator route runtime changed while being staged: " + relative);
        }
    }

    private static async Task<bool> MatchesAsync(Stream stream, string expected, CancellationToken token)
    {
        byte[] digest = await SHA256.HashDataAsync(stream, token).ConfigureAwait(false);
        return IsSha(expected) && CryptographicOperations.FixedTimeEquals(digest, Convert.FromHexString(expected));
    }
    private static async Task<bool> FileMatchesAsync(Stream stream, long size, string expected, CancellationToken token)
    {
        byte[] digest = await SHA256.HashDataAsync(stream, token).ConfigureAwait(false);
        return stream.Length == size && CryptographicOperations.FixedTimeEquals(digest, Convert.FromHexString(expected));
    }
    private static async Task ValidateLinuxX64ElfAsync(string path, CancellationToken token)
    {
        await using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            64, FileOptions.Asynchronous | FileOptions.SequentialScan);
        byte[] header = new byte[20];
        if (await stream.ReadAsync(header.AsMemory(), token).ConfigureAwait(false) != header.Length ||
            header[0] != 0x7f || header[1] != (byte)'E' || header[2] != (byte)'L' || header[3] != (byte)'F' ||
            BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(18, 2)) != 62)
            throw new InvalidDataException("Generator route executable is not a Linux x86_64 ELF image: " + Path.GetFileName(path));
    }
    private static void ValidateCompleteClosure(string root, HashSet<string> expected)
    {
        HashSet<string> actual = new(StringComparer.Ordinal); Stack<string> directories = new(); directories.Push(root);
        int count = 0;
        while (directories.TryPop(out string? directory))
            foreach (string path in Directory.EnumerateFileSystemEntries(directory))
            {
                if (++count > MaximumFileCount * 4) throw new InvalidDataException("Generator route runtime tree exceeds its entry bound.");
                if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException("Generator route runtime tree contains a link or reparse point.");
                if (Directory.Exists(path)) directories.Push(path);
                else if (!actual.Add(Path.GetRelativePath(root, path).Replace('\\', '/')))
                    throw new InvalidDataException("Generator route runtime tree contains duplicate normalized paths.");
            }
        if (!actual.SetEquals(expected)) throw new InvalidDataException("Generator route runtime lock does not describe the complete file closure.");
    }
    private static void RequireUnique(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Object)
        { HashSet<string> names = new(StringComparer.Ordinal); foreach (JsonProperty p in value.EnumerateObject())
          { if (!names.Add(p.Name)) throw new InvalidDataException("Generator route lock contains duplicate properties."); RequireUnique(p.Value); } }
        else if (value.ValueKind == JsonValueKind.Array) foreach (JsonElement child in value.EnumerateArray()) RequireUnique(child);
    }
    private static string RequiredText(JsonElement value, string name) => value.TryGetProperty(name, out JsonElement field) &&
        field.ValueKind == JsonValueKind.String && field.GetString() is { } text ? text :
        throw new InvalidDataException("Generator route lock field is missing or not text: " + name);
    private static void ValidateRuntimeRelative(string path)
    { if (path.Length is < 1 or > 1024 || path[0] == '/' || path.Contains('\\') ||
          !Regex.IsMatch(path, @"\A[A-Za-z0-9._+/-]+\z", RegexOptions.CultureInvariant) ||
          path.Split('/').Any(x => x.Length == 0 || x is "." or ".."))
          throw new InvalidDataException("Generator route runtime contains an unsafe relative path."); }
    internal static string ComputeRuntimeIdentity(IReadOnlyDictionary<string, (long Bytes, string Sha256)> files,
        IReadOnlySet<string> executableFiles) =>
        Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(string.Join('\n', files.OrderBy(x => x.Key, StringComparer.Ordinal)
            .Select(x => x.Key + ":" + x.Value.Sha256.ToUpperInvariant() + ":" +
                (executableFiles.Contains(x.Key) ? "x" : "-"))) + "\n")));
    private static bool IsSha(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);
    private static bool Equal(string? left, string? right) => IsSha(left) && IsSha(right) &&
        CryptographicOperations.FixedTimeEquals(Convert.FromHexString(left!), Convert.FromHexString(right!));
}
