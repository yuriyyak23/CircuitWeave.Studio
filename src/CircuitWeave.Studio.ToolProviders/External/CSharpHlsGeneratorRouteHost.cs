using System.Runtime.InteropServices;
using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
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
    string DashRelativePath = "usr/bin/dash")
{
    public string? SourceHead { get; init; }
    public string? ProducerImageSha256 { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? WslDistributionName { get; init; }
}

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
        return new(this, Guid.NewGuid().ToString("N"));
    }

    internal bool Consume(CSharpHlsGeneratorRouteApproval approval) => approval.Consume(this);
}

public sealed class CSharpHlsGeneratorRouteApproval
{
    private readonly CSharpHlsGeneratorRoutePreview _preview;
    private int _consumed;
    internal CSharpHlsGeneratorRouteApproval(CSharpHlsGeneratorRoutePreview preview, string nonce)
    { _preview = preview; Nonce = nonce; }
    public string Nonce { get; }
    internal bool Consume(CSharpHlsGeneratorRoutePreview preview) =>
        ReferenceEquals(_preview, preview) &&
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
        Steps = Array.AsReadOnly(steps.ToArray());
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
        byte[] observationBundleBytes, string observationBundleSha256,
        CSharpHlsGeneratorRouteReceipt receipt)
    {
        AttachedCaptureBytes = attachedCaptureBytes; AttachedCaptureSha256 = attachedCaptureSha256;
        FinalRequestBytes = finalRequestBytes; FinalRequestSha256 = finalRequestSha256;
        ReceiptBytes = receiptBytes; ReceiptSha256 = receiptSha256;
        ObservationBundleBytes = observationBundleBytes; ObservationBundleSha256 = observationBundleSha256;
        Receipt = receipt;
    }
    public byte[] AttachedCaptureBytes { get; }
    public string AttachedCaptureSha256 { get; }
    public byte[] FinalRequestBytes { get; }
    public string FinalRequestSha256 { get; }
    public byte[] ReceiptBytes { get; }
    public string ReceiptSha256 { get; }
    internal byte[]? RequestInventory { get; init; }
    public byte[] ObservationBundleBytes { get; }
    public string ObservationBundleSha256 { get; }
    public CSharpHlsGeneratorRouteReceipt Receipt { get; }
}

public enum CSharpHlsGeneratorRouteNeed { NotRequired, RequiredForRoot, RequiredForProjectGraph, UnsupportedProjectReference }

/// <summary>Runs and validates Core's pinned child-first generator route after one-use approval.</summary>
public static class CSharpHlsGeneratorRouteHost
{
    public const string ProfileSchema = "circuitweave.studio.csharp-hls-generator-route-profile/v1";
    public const string ProfileSchemaV2 = "circuitweave.studio.csharp-hls-generator-route-profile/v2";
    public const string ProfileSchemaV3 = "circuitweave.studio.csharp-hls-generator-route-profile/v3";
    public const string LockSchema = "circuitweave.studio.csharp-hls-generator-route-runtime-lock/v1";
    public const string LockSchemaV2 = "circuitweave.studio.csharp-hls-generator-route-runtime-lock/v2";
    public const string LockSchemaV3 = "circuitweave.studio.csharp-hls-generator-route-runtime-lock/v3";
    public const string LockSchemaV4 = "circuitweave.studio.csharp-hls-generator-route-runtime-lock/v4";
    public const string LockSchemaV5 = "circuitweave.studio.csharp-hls-generator-route-runtime-lock/v5";
    public const string LockSchemaV6 = "circuitweave.studio.csharp-hls-generator-route-runtime-lock/v6";
    public const string LockSchemaV7 = "circuitweave.studio.csharp-hls-generator-route-runtime-lock/v7";
    public const string LockSchemaV8 = "circuitweave.studio.csharp-hls-generator-route-runtime-lock/v8";
    public const string LockSchemaV9 = "circuitweave.studio.csharp-hls-generator-route-runtime-lock/v9";
    public const string ReceiptSchema = "circuitweave.csharp-hls-generator-route-receipt/v2";
    public const int MaximumLockBytes = 8 * 1024 * 1024;
    public const int MaximumFileCount = 10_000;
    public const int MaximumEncodedFileCount = 30_000;
    public const long MaximumFileBytes = 512L * 1024 * 1024;
    public const long MaximumRuntimeBytes = 8L * 1024 * 1024 * 1024;
    public const int MaximumCaptureBytes = 384 * 1024 * 1024;
    public const int MaximumContextBytes = 12 * 1024 * 1024;
    public const int MaximumHostPinsBytes = 64 * 1024;
    public const int MaximumPublicKeyBytes = 16 * 1024;
    public const int MaximumReceiptBytes = 128 * 1024;
    public const int MaximumOutputBytes = 1024 * 1024;
    public const int MaximumObservationBundleBytes = 1024 * 1024 * 1024;
    public const int MaximumObservationRequestBytes = 768 * 1024 * 1024;
    public const int MaximumObservationManifestBytes = 24 * 1024 * 1024;
    public const int MaximumObservationAttestationBytes = 1024 * 1024;
    private const string ObservationBundleSchema = "circuitweave.csharp-hls-generator-observation-bundle/v1";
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
    internal static readonly string[] ProfileRequiredV1Fields =
    [
        "schema", "distribution", "runtimeDirectory", "runtimeLockFilePath", "runtimeLockSha256",
        "runtimeSourceSnapshotSha256", "hostPinsPath", "hostPinsSha256", "trustedPublicKeyPath",
        "trustedPublicKeySha256", "signingKeyId", "cgroupRootWsl", "workRootWsl", "budgetDirectoryWsl",
        "signingKeyWsl"
    ];
    internal static readonly string[] ProfileOptionalPathFields =
    [
        "pythonRelativePath", "coreCliRelativePath", "driverRootRelativePath",
        "coordinatorRelativePath", "observerRelativePath", "dotnetRelativePath", "bwrapRelativePath",
        "loaderRelativePath", "libraryRelativePath", "dashRelativePath"
    ];
    internal static readonly string[] ProfileV2Fields =
    [.. ProfileRequiredV1Fields, .. ProfileOptionalPathFields, "sourceHead", "producerImageSha256"];
    internal static readonly string[] ProfileV3Fields =
    [.. ProfileRequiredV1Fields, "sourceHead", "producerImageSha256", "wslDistributionName"];
    internal static readonly string[] LockV1Fields =
    ["schema", "runtime", "rid", "sourceSnapshotSha256", "fileCount", "totalBytes", "files"];
    internal static readonly string[] LockV2Fields =
    [.. LockV1Fields, "sourceHead", "producerImageSha256", "components"];
    internal static readonly string[] LockV3Fields = LockV2Fields;
    internal static readonly string[] LockV4Fields = LockV2Fields;
    internal static readonly string[] LockV5Fields = LockV2Fields;
    internal static readonly string[] LockV6Fields = LockV2Fields;
    internal static readonly string[] LockV7Fields = [.. LockV6Fields, "pathEncoding"];
    internal static readonly string[] LockV8Fields = LockV7Fields;
    internal static readonly string[] LockV9Fields = LockV8Fields;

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
        IToolProcessRunner runner = processRunner ?? new BoundedProcessRunner();
        string systemRoot = Environment.GetEnvironmentVariable("SystemRoot") ??
            throw new InvalidDataException("Windows system root is unavailable.");
        string wslExe = Path.Combine(systemRoot, "System32", "wsl.exe");
        SafeToolPaths.CheckComponentsNoLinks(wslExe, directory: false);
        Dictionary<string, string> environment = new(StringComparer.OrdinalIgnoreCase)
        { ["SystemRoot"] = systemRoot, ["WINDIR"] = systemRoot, ["PATH"] = Path.Combine(systemRoot, "System32") };
        CSharpHlsProducerRuntimeSnapshot producer = await CSharpHlsProducerRuntimeSnapshot.CaptureAsync(
            producerProfile, cancellationToken).ConfigureAwait(false);
        CSharpHlsGeneratorRouteRuntimeSnapshot runtime = await CSharpHlsGeneratorRouteRuntimeSnapshot.CaptureAsync(
            profile, cancellationToken).ConfigureAwait(false);
        if (profile.Schema is ProfileSchemaV2 or ProfileSchemaV3 && !EqualDigest(runtime.CoreLockSha256, producerProfile.LockFileSha256))
            throw new InvalidDataException("Generator route v2 Core lock provenance pin differs from the producer profile's exact lock bytes.");
        if (profile.Schema == ProfileSchemaV3 && runtime.SystemRelease is null)
            throw new InvalidDataException("Generator route profile v3 requires a locked Ubuntu system release.");
        await VerifyWslTargetDistributionAsync(runner, wslExe, profile.WslDistributionName ?? profile.Distribution,
            runtime.SystemRelease, environment, cancellationToken).ConfigureAwait(false);
        foreach ((string relative, (long bytes, string sha)) in producer.Files)
        {
            string routeRelative = "core/" + relative;
            if (!runtime.Files.TryGetValue(routeRelative, out (long Bytes, string Sha256) routeFile) || routeFile.Bytes != bytes ||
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

        IEnumerable<string> previewComponents = [captureSha, contextSha, runtime.IdentitySha256,
            profile.RuntimeLockSha256.ToLowerInvariant(),
            profile.HostPinsSha256.ToLowerInvariant(), profile.TrustedPublicKeySha256.ToLowerInvariant(),
            producer.ImageIdentitySha256, producer.SourceSnapshotSha256,
            profile.SigningKeyId, expectedProjectIds.Length.ToString(System.Globalization.CultureInfo.InvariantCulture),
            profile.Distribution, profile.CgroupRootWsl, profile.WorkRootWsl,
            profile.BudgetDirectoryWsl, profile.SigningKeyWsl];
        if (profile.Schema == ProfileSchemaV3)
            previewComponents = previewComponents.Append(profile.WslDistributionName!);
        string previewDigest = HashText(string.Join('\n', previewComponents.Concat(["multi-node-route-v2", "network-disabled"])));
        CSharpHlsGeneratorRoutePreview preview = new(captureSha, contextSha, runtime.IdentitySha256,
            runtime.LockSha256,
            profile.HostPinsSha256.ToUpperInvariant(), profile.TrustedPublicKeySha256.ToUpperInvariant(),
            producer.ImageIdentitySha256, producer.SourceSnapshotSha256,
            profile.SigningKeyId, "WSL cgroup v2 · Core generator route · " +
                expectedProjectIds.Length.ToString(System.Globalization.CultureInfo.InvariantCulture) +
                " analyzer node(s) · pinned runtime · network disabled", previewDigest)
            { GeneratorProjectIds = Array.AsReadOnly(expectedProjectIds.ToArray()) };
        CSharpHlsGeneratorRouteApproval? approval = await approve(preview).WaitAsync(cancellationToken).ConfigureAwait(false);
        if (approval is null) return null;
        cancellationToken.ThrowIfCancellationRequested();
        if (!preview.Consume(approval))
            throw new UnauthorizedAccessException("One-use Core generator-route approval is invalid or already consumed.");

        long minimumFree = checked(runtime.TotalBytes + captureBytes.Length + semanticContextBytes.Length +
            hostPins.LongLength + trustedKey.LongLength + 128L * 1024 * 1024);
        DirectoryInfo stage = PrivateWindowsToolStage.CreateOwned("cw-generator-route-", compactPath: true);
        string stageRoot = stage.FullName;
        bool cleanupConfirmed = true;
        try
        {
            string runtimeRoot = Path.Combine(stageRoot, "runtime");
            string inputRoot = Path.Combine(stageRoot, "input");
            string outputRoot = Path.Combine(stageRoot, "output");
            string driveRoot = Path.GetPathRoot(stageRoot) ?? throw new InvalidDataException("Private route stage has no drive root.");
            if (new DriveInfo(driveRoot).AvailableFreeSpace < minimumFree)
                throw new IOException("Insufficient local disk space for the pinned generator route stage.");
            await runtime.CopyToOwnedStageAsync(runtimeRoot, cancellationToken).ConfigureAwait(false);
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
            string observationBundlePath = Path.Combine(outputRoot, "observation-bundle.zip");

            Dictionary<string, string> runtimePins = runtime.Files.ToDictionary(row => row.Key,
                row => row.Value.Sha256, StringComparer.Ordinal);
            await using PinnedRuntimeLease runtimeLease = await PinnedRuntimeLease.OpenAsync(stageRoot,
                runtimeRoot, runtimePins, cancellationToken, expectedLength: path => runtime.Files[path].Bytes)
                .ConfigureAwait(false);
            using var inputOwner = PinnedRuntimeLease.HoldStageRoot(inputRoot);
            void CheckGuestInputs()
            {
                PinnedRuntimeLease.RequireExactTree(runtimeRoot, runtimePins.Keys, MaximumFileCount * 4, cancellationToken);
                PinnedRuntimeLease.RequireExactTree(inputRoot,
                    ["capture.json", "semantic-context-v1.json", "host-pins.json", "trusted-public-key.pem"],
                    4, cancellationToken);
            }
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
            await using WslPrivateOutputStage privateOutput = await WslPrivateOutputStage.CreateAsync(
                runner, wslExe, profile.WslDistributionName ?? profile.Distribution, stageRoot, environment,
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
                "--receipt-output", outputWsl + "/route-receipt.json",
                "--observation-bundle-output", outputWsl + "/observation-bundle.zip"
            ];
            CheckGuestInputs();
            ToolProcessResult process = await WslCgroupProcessRunner.RunRootGeneratorRouteAsync(
                runner, wslExe, profile.WslDistributionName ?? profile.Distribution, runtimeWsl, guestPath(profile.LoaderRelativePath),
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
            if (process.ExitCode == 130)
                throw new CSharpHlsHostException(CSharpHlsHostFailure.Cancelled, "Generator route cancelled.");
            if (!process.OutputTruncated && process.ExitCode == 2)
                CSharpHlsProducerHost.ThrowIfCoreRefusal(process.StandardError);
            if (process.OutputTruncated || process.ExitCode != 0)
                throw new InvalidDataException("Core generator route refused the approved input (exit " +
                    process.ExitCode.ToString(System.Globalization.CultureInfo.InvariantCulture) + "): " +
                    TrimDiagnostic(process.StderrText + " " + process.StdoutText));

            CheckGuestInputs();
            byte[] attached = await privateOutput.ReadFileAsync("attached-capture.json", MaximumCaptureBytes, cancellationToken).ConfigureAwait(false);
            byte[] request = await privateOutput.ReadFileAsync("request.json", MaximumCaptureBytes, cancellationToken).ConfigureAwait(false);
            byte[] receiptBytes = await privateOutput.ReadFileAsync("route-receipt.json", MaximumReceiptBytes, cancellationToken).ConfigureAwait(false);
            byte[] observationBundle = await privateOutput.ReadFileAsync("observation-bundle.zip", MaximumObservationBundleBytes, cancellationToken).ConfigureAwait(false);
            string attachedSha = Sha(attached);
            string requestSha = Sha(request);
            string receiptSha = Sha(receiptBytes);
            CSharpHlsGeneratorRouteReceipt receipt = ParseAndValidateReceipt(receiptBytes, captureSha,
                expectedProjectIds, profile, producer.ImageIdentitySha256, producer.SourceSnapshotSha256,
                attachedSha, requestSha);
            string observationBundleSha = Sha(observationBundle);
            byte[] inventory = BuildRequestInventory(observationBundle, receiptBytes, observationBundleSha, receipt, cancellationToken);
            using JsonDocument response = JsonDocument.Parse(process.StandardOutput,
                new JsonDocumentOptions { MaxDepth = 8, AllowDuplicateProperties = false });
            JsonElement responseRoot = response.RootElement;
            if (responseRoot.ValueKind != JsonValueKind.Object || responseRoot.EnumerateObject().Count() != 9 ||
                Text(responseRoot, "status") != "Ready" ||
                Text(responseRoot, "code") != "CWHLS4000" ||
                !EqualDigest(Text(responseRoot, "attachedCaptureSha256"), attachedSha) ||
                !EqualDigest(Text(responseRoot, "finalHlsRequestSha256"), requestSha) ||
                !EqualDigest(Text(responseRoot, "receiptSha256"), receiptSha) ||
                !EqualDigest(Text(responseRoot, "observationBundleSha256"), observationBundleSha) ||
                Number(responseRoot, "observationBundleBytes") != observationBundle.LongLength ||
                Number(responseRoot, "generatedSourceCount") != receipt.GeneratedSourceCount ||
                Boolean(responseRoot, "zeroOutputObserved") != receipt.ZeroOutputObserved)
                throw new InvalidDataException("Core generator route stdout does not bind its receipt and output bytes.");
            return new(attached, attachedSha, request, requestSha, receiptBytes, receiptSha,
                observationBundle, observationBundleSha, receipt) { RequestInventory = inventory };
        }
        catch (Exception ex) when (ex is WslCleanupUnconfirmedException or ToolCleanupUnconfirmedException)
        {
            cleanupConfirmed = false;
            PrivateWindowsToolStage.AbandonOwned(stageRoot);
            throw;
        }
        finally
        {
            if (cleanupConfirmed) CSharpHlsProducerHost.RemoveStage(stageRoot);
        }
    }

    public static async Task<CSharpHlsGeneratorRouteProfile> ReadProfileAsync(
        string path, string expectedSha256, CancellationToken cancellationToken = default)
    {
        byte[] bytes = await ReadPinnedFileAsync(path, expectedSha256, 64 * 1024, cancellationToken)
            .ConfigureAwait(false);
        using JsonDocument document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 8 });
        RequireUniqueProperties(document.RootElement);
        JsonElement root = document.RootElement;
        string schema = Text(root, "schema");
        if (schema is not (ProfileSchema or ProfileSchemaV2 or ProfileSchemaV3))
            throw new InvalidDataException("Generator route profile schema is unsupported.");
        RequireProfileFields(root, schema);
        CSharpHlsGeneratorRouteProfile profile = JsonSerializer.Deserialize<CSharpHlsGeneratorRouteProfile>(
            bytes, ProfileJson) ?? throw new InvalidDataException("Generator route profile is empty.");
        bool v2Profile = profile.Schema is ProfileSchemaV2 or ProfileSchemaV3;
        if (profile.Schema is not (ProfileSchema or ProfileSchemaV2 or ProfileSchemaV3) || !IsSha(profile.RuntimeLockSha256) ||
            !IsSha(profile.RuntimeSourceSnapshotSha256) || !IsSha(profile.HostPinsSha256) ||
            !IsSha(profile.TrustedPublicKeySha256) || string.IsNullOrWhiteSpace(profile.SigningKeyId) ||
            profile.SigningKeyId.Length > 128 ||
            v2Profile && (!IsGitHead(profile.SourceHead) || !IsSha(profile.ProducerImageSha256)) ||
            profile.Schema == ProfileSchemaV3 && !IsWslDistributionName(profile.WslDistributionName))
            throw new InvalidDataException("Generator route profile schema or SHA pins are invalid.");
        foreach (string value in new[] { profile.CgroupRootWsl, profile.WorkRootWsl,
                     profile.BudgetDirectoryWsl, profile.SigningKeyWsl })
            ValidateWslAbsolutePath(value, "Generator route WSL host path");
        ValidateCgroupRoot(profile.CgroupRootWsl);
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
        if (bytes.Length is < 1 or > MaximumReceiptBytes)
            throw new InvalidDataException("Generator route receipt exceeds its byte bound or is empty.");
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
        HashSet<string> isolationReceipts = new(StringComparer.OrdinalIgnoreCase);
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
            // Match Core HasExactReceiptCoverage across the whole child-first
            // route, including the root and analyzers that produced no sources.
            if (!isolationReceipts.Add(step.IsolationReceiptSha256))
                throw new InvalidDataException("Generator route steps must have distinct isolation receipts.");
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

    // Only the route host supplies these documents. Never derive request pins
    // from a semantic snapshot or from the signed claims being verified.
    private static byte[] BuildRequestInventory(byte[] bundle, byte[] receiptBytes, string bundleSha,
        CSharpHlsGeneratorRouteReceipt receipt, CancellationToken token)
    {
        const int limit = 32 * 1024 * 1024;
        using MemoryStream output = new();
        using Utf8JsonWriter writer = new(output);
        writer.WriteStartObject();
        writer.WriteString("schema", "circuitweave.csharp-hls-generator-request-pins/v1");
        writer.WriteStartArray("requests");
        HashSet<string> pins = new(StringComparer.OrdinalIgnoreCase);
        ValidateObservationBundle(bundle, receiptBytes, bundleSha, receipt, (step, bytes) =>
        {
            token.ThrowIfCancellationRequested();
            string pin = step.GeneratorRequestSha256.ToLowerInvariant();
            if (!pins.Add(pin) || bytes.Length is < 2 or > 16 * 1024 * 1024)
                throw new InvalidDataException("Duplicate or oversized generator request for Core admission.");
            writer.WriteStartObject();
            writer.WriteString("sha256", pin);
            writer.WritePropertyName("base64");
            // Two quotes, the row terminator and the final array/object terminators.
            if (writer.BytesCommitted + writer.BytesPending + 4L * ((bytes.Length + 2) / 3) + 5 > limit)
                throw new InvalidDataException("Generator request inventory exceeds the Core admission bound.");
            writer.WriteBase64StringValue(bytes);
            writer.WriteEndObject();
            writer.Flush();
        }, token);
        writer.WriteEndArray();
        writer.WriteEndObject();
        writer.Flush();
        if (pins.Count is < 1 or > 256 || output.Length > limit)
            throw new InvalidDataException("Invalid generator request inventory.");
        return output.ToArray();
    }

    internal static void ValidateObservationBundle(ReadOnlySpan<byte> bundleBytes,
        ReadOnlySpan<byte> routeReceiptBytes, string expectedBundleSha256,
        CSharpHlsGeneratorRouteReceipt receipt) =>
        ValidateObservationBundle(bundleBytes, routeReceiptBytes, expectedBundleSha256, receipt, null, default);

    private static void ValidateObservationBundle(ReadOnlySpan<byte> bundleBytes,
        ReadOnlySpan<byte> routeReceiptBytes, string expectedBundleSha256,
        CSharpHlsGeneratorRouteReceipt receipt, Action<CSharpHlsGeneratorRouteStepReceipt, byte[]>? collect,
        CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(receipt);
        if (bundleBytes.Length is < 22 or > MaximumObservationBundleBytes ||
            !IsSha(expectedBundleSha256) || !EqualDigest(Sha(bundleBytes), expectedBundleSha256))
            throw new InvalidDataException("Generator observation bundle is empty, oversized, or differs from its pinned SHA-256.");
        string routeReceiptSha = Sha(routeReceiptBytes);
        using MemoryStream archiveStream = new(bundleBytes.ToArray(), writable: false);
        using ZipArchive archive = new(archiveStream, ZipArchiveMode.Read, leaveOpen: false);
        int expectedEntryCount = checked(1 + receipt.Steps.Count * 3);
        if (archive.Entries.Count != expectedEntryCount || expectedEntryCount > 196)
            throw new InvalidDataException("Generator observation bundle entry count does not match the route steps.");

        HashSet<string> seen = new(StringComparer.Ordinal);
        long totalUncompressedBytes = 0;
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            string name = entry.FullName;
            if (string.IsNullOrEmpty(name) || name.Contains('\\') || name.Contains('\0') || name.StartsWith('/') ||
                name.Split('/').Any(part => part is "" or "." or "..") || name.EndsWith('/') ||
                !seen.Add(name) || entry.CompressedLength != entry.Length || entry.Length < 1 ||
                entry.Length > MaximumObservationRequestBytes ||
                (totalUncompressedBytes = checked(totalUncompressedBytes + entry.Length)) > MaximumObservationBundleBytes)
                throw new InvalidDataException("Generator observation bundle has an unsafe, duplicate, compressed, or over-limit entry.");
            int unixMode = (entry.ExternalAttributes >> 16) & 0xF000;
            if (unixMode == 0xA000 || (entry.ExternalAttributes & (int)FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Generator observation bundle contains a link entry.");
        }

        ZipArchiveEntry bundleMetadataEntry = archive.GetEntry("bundle.json") ??
            throw new InvalidDataException("Generator observation bundle has no bundle.json.");
        byte[] bundleMetadataBytes = ReadZipEntry(bundleMetadataEntry, 4 * 1024 * 1024);
        using JsonDocument metadataDocument = JsonDocument.Parse(bundleMetadataBytes, new JsonDocumentOptions { MaxDepth = 16 });
        JsonElement metadata = metadataDocument.RootElement;
        RequireUniqueProperties(metadata);
        RequireExactFields(metadata, ["schema", "routeReceiptSha256", "steps"], "Generator observation bundle metadata");
        if (Text(metadata, "schema") != ObservationBundleSchema ||
            !EqualDigest(Text(metadata, "routeReceiptSha256"), routeReceiptSha) ||
            !metadata.TryGetProperty("steps", out JsonElement bundleSteps) ||
            bundleSteps.ValueKind != JsonValueKind.Array || bundleSteps.GetArrayLength() != receipt.Steps.Count)
            throw new InvalidDataException("Generator observation bundle metadata does not bind the exact route receipt and steps.");

        string[] bundleFields = ["index", "projectId", "inputCaptureSha256", "generatorRequestSha256", "requestDigest",
            "inputSnapshotSha256", "manifestSha256", "attestationSha256", "generatedSourceCount", "zeroOutputObserved",
            "attachedCaptureSha256", "files"];
        string[] fileFields = ["path", "byteLength", "sha256"];
        string[] fileKinds = ["generatorRequest", "manifest", "attestation"];
        string[] suffixes = ["generator-request.json", "manifest.json", "attestation.json"];
        JsonElement[] bundleStepRows = bundleSteps.EnumerateArray().ToArray();
        HashSet<string> expectedNames = new(StringComparer.Ordinal) { "bundle.json" };
        for (int index = 0; index < receipt.Steps.Count; index++)
        {
            token.ThrowIfCancellationRequested();
            CSharpHlsGeneratorRouteStepReceipt step = receipt.Steps[index];
            JsonElement row = bundleStepRows[index];
            RequireUniqueProperties(row);
            RequireExactFields(row, bundleFields, "Generator observation bundle step");
            if (!row.TryGetProperty("projectId", out JsonElement projectNode))
                throw new InvalidDataException("Generator observation bundle projectId is missing.");
            string? projectId = projectNode.ValueKind switch
            {
                JsonValueKind.Null => null,
                JsonValueKind.String => projectNode.GetString(),
                _ => throw new InvalidDataException("Generator observation bundle projectId is invalid.")
            };
            if (Number(row, "index") != index || !string.Equals(projectId, step.ProjectId, StringComparison.Ordinal) ||
                !EqualDigest(Text(row, "inputCaptureSha256"), step.InputCaptureSha256) ||
                !EqualDigest(Text(row, "generatorRequestSha256"), step.GeneratorRequestSha256) ||
                !EqualDigest(Text(row, "requestDigest"), step.RequestDigest) ||
                !EqualDigest(Text(row, "inputSnapshotSha256"), step.InputSnapshotSha256) ||
                !EqualDigest(Text(row, "manifestSha256"), step.ManifestSha256) ||
                !EqualDigest(Text(row, "attestationSha256"), step.AttestationSha256) ||
                Number(row, "generatedSourceCount") != step.GeneratedSourceCount ||
                Boolean(row, "zeroOutputObserved") != step.ZeroOutputObserved ||
                !EqualDigest(Text(row, "attachedCaptureSha256"), step.AttachedCaptureSha256))
                throw new InvalidDataException("Generator observation bundle step differs from the validated route receipt.");

            JsonElement files = row.GetProperty("files");
            RequireUniqueProperties(files);
            RequireExactFields(files, fileKinds, "Generator observation bundle files");
            byte[][] content = new byte[3][];
            for (int fileIndex = 0; fileIndex < fileKinds.Length; fileIndex++)
            {
                string kind = fileKinds[fileIndex];
                JsonElement descriptor = files.GetProperty(kind);
                RequireUniqueProperties(descriptor);
                RequireExactFields(descriptor, fileFields, "Generator observation bundle file descriptor");
                string expectedPath = $"nodes/{index:00}/{suffixes[fileIndex]}";
                string path = Text(descriptor, "path");
                if (path != expectedPath || !expectedNames.Add(path))
                    throw new InvalidDataException("Generator observation bundle file path is non-canonical or duplicated.");
                ZipArchiveEntry evidenceEntry = archive.GetEntry(path) ??
                    throw new InvalidDataException("Generator observation bundle is missing a receipt-pinned entry: " + path);
                long maximumLength = fileIndex switch
                {
                    0 => collect is null ? MaximumObservationRequestBytes : 16 * 1024 * 1024,
                    1 => MaximumObservationManifestBytes,
                    _ => MaximumObservationAttestationBytes
                };
                long declaredLength = LongNumber(descriptor, "byteLength");
                string declaredSha = Text(descriptor, "sha256");
                if (declaredLength != evidenceEntry.Length || declaredLength > maximumLength ||
                    !IsSha(declaredSha))
                    throw new InvalidDataException("Generator observation bundle file length or SHA declaration is invalid.");
                content[fileIndex] = ReadZipEntry(evidenceEntry, checked((int)maximumLength));
                if (!EqualDigest(Sha(content[fileIndex]), declaredSha))
                    throw new InvalidDataException("Generator observation bundle entry differs from its bundle metadata pin.");
                string receiptSha = fileIndex switch
                {
                    0 => step.GeneratorRequestSha256,
                    1 => step.ManifestSha256,
                    _ => step.AttestationSha256
                };
                if (!EqualDigest(declaredSha, receiptSha))
                    throw new InvalidDataException("Generator observation bundle entry differs from its route receipt pin.");
            }
            ValidateObservationDocuments(content[0], content[1], content[2], step, receipt.AttestationKeyId);
            collect?.Invoke(step, content[0]);
        }
        if (!seen.SetEquals(expectedNames))
            throw new InvalidDataException("Generator observation bundle contains unexpected or unreferenced entries.");
    }

    private static void ValidateObservationDocuments(byte[] requestBytes, byte[] manifestBytes,
        byte[] attestationBytes, CSharpHlsGeneratorRouteStepReceipt step, string expectedKeyId)
    {
        using JsonDocument requestDoc = JsonDocument.Parse(requestBytes, new JsonDocumentOptions { MaxDepth = 16 });
        using JsonDocument manifestDoc = JsonDocument.Parse(manifestBytes, new JsonDocumentOptions { MaxDepth = 16 });
        using JsonDocument attestationDoc = JsonDocument.Parse(attestationBytes, new JsonDocumentOptions { MaxDepth = 16 });
        JsonElement request = requestDoc.RootElement;
        JsonElement manifest = manifestDoc.RootElement;
        JsonElement attestation = attestationDoc.RootElement;
        RequireUniqueProperties(request); RequireUniqueProperties(manifest); RequireUniqueProperties(attestation);
        if (request.ValueKind != JsonValueKind.Object ||
            Text(request, "schema") is not ("circuitweave.roslyn-generator-sandbox-request-document/v1" or
                "circuitweave.roslyn-generator-sandbox-request-document/v2") ||
            !EqualDigest(Text(request, "requestDigest"), step.RequestDigest))
            throw new InvalidDataException("Frozen generator request does not match its route step digest.");
        if (manifest.ValueKind != JsonValueKind.Object ||
            Text(manifest, "schema") != "circuitweave.csharp-hls-generated-source-manifest/v1" ||
            !EqualDigest(Text(manifest, "inputSnapshotSha256"), step.InputSnapshotSha256) ||
            !EqualDigest(Text(manifest, "sandboxRequestSha256"), step.RequestDigest) ||
            Text(manifest, "evidence") != step.Evidence || Text(manifest, "execution") != step.Execution ||
            !manifest.TryGetProperty("sources", out JsonElement sources) || sources.ValueKind != JsonValueKind.Array ||
            sources.GetArrayLength() != step.GeneratedSourceCount)
            throw new InvalidDataException("Generator manifest contents differ from its route step claims.");
        if (attestation.ValueKind != JsonValueKind.Object ||
            Text(attestation, "schema") != "circuitweave.roslyn-generator-execution-attestation/v1" ||
            !EqualDigest(Text(attestation, "requestDocumentSha256"), step.GeneratorRequestSha256) ||
            !EqualDigest(Text(attestation, "requestDigest"), step.RequestDigest) ||
            !EqualDigest(Text(attestation, "inputSnapshotSha256"), step.InputSnapshotSha256) ||
            !EqualDigest(Text(attestation, "manifestSha256"), step.ManifestSha256) ||
            !EqualDigest(Text(attestation, "hostBudgetAttestationSha256"), step.HostBudgetAttestationSha256) ||
            !EqualDigest(Text(attestation, "isolationReceiptSha256"), step.IsolationReceiptSha256) ||
            Text(attestation, "keyId") != expectedKeyId ||
            Number(attestation, "generatedSourceCount") != step.GeneratedSourceCount)
            throw new InvalidDataException("Signed generator attestation contents differ from its route step claims.");
    }

    private static byte[] ReadZipEntry(ZipArchiveEntry entry, int maximumBytes)
    {
        if (entry.Length is < 1 || entry.Length > maximumBytes)
            throw new InvalidDataException("Generator observation bundle entry is outside its size bound.");
        using Stream source = entry.Open();
        using MemoryStream output = new();
        byte[] buffer = new byte[64 * 1024];
        int read;
        while ((read = source.Read(buffer, 0, buffer.Length)) != 0)
        {
            if (output.Length + read > maximumBytes || output.Length + read > entry.Length)
                throw new InvalidDataException("Generator observation bundle entry expanded beyond its declared length.");
            output.Write(buffer, 0, read);
        }
        if (output.Length != entry.Length)
            throw new InvalidDataException("Generator observation bundle entry is truncated.");
        return output.ToArray();
    }

    private static long LongNumber(JsonElement owner, string name) => owner.ValueKind == JsonValueKind.Object &&
        owner.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out long number)
            ? number : throw new InvalidDataException("Generator observation bundle numeric field is invalid: " + name);

    internal static void RequireExactFields(JsonElement value, IReadOnlyCollection<string> expected, string subject)
    {
        string actualFields = value.ValueKind == JsonValueKind.Object
            ? string.Join(",", value.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal))
            : value.ValueKind.ToString();
        if (value.ValueKind != JsonValueKind.Object || value.EnumerateObject().Count() != expected.Count ||
            expected.Any(name => !value.TryGetProperty(name, out _)))
            throw new InvalidDataException(subject + " has missing or unknown fields: " + actualFields);
    }

    private static void RequireProfileFields(JsonElement value, string schema)
    {
        if (value.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Generator route profile must be an object.");
        string[] required = schema == ProfileSchemaV3 ? ProfileV3Fields :
            schema == ProfileSchemaV2 ? [.. ProfileRequiredV1Fields, "sourceHead", "producerImageSha256"] : ProfileRequiredV1Fields;
        HashSet<string> allowed = [.. required, .. ProfileOptionalPathFields];
        HashSet<string> actual = value.EnumerateObject().Select(property => property.Name).ToHashSet(StringComparer.Ordinal);
        if (actual.Count != value.EnumerateObject().Count() || required.Any(name => !actual.Contains(name)) ||
            actual.Any(name => !allowed.Contains(name)))
            throw new InvalidDataException("Generator route profile has missing required fields or unknown properties.");
    }

    private static void ValidateProfile(CSharpHlsGeneratorRouteProfile profile, CSharpHlsProducerRuntimeProfile producer)
    {
        bool v2 = profile.Schema is ProfileSchemaV2 or ProfileSchemaV3;
        bool v3 = profile.Schema == ProfileSchemaV3;
        string wslDistributionName = profile.WslDistributionName ?? profile.Distribution;
        if (profile.Schema is not (ProfileSchema or ProfileSchemaV2 or ProfileSchemaV3) ||
            profile.Distribution is not ("Ubuntu" or "Ubuntu-24.04" or "Ubuntu-26.04") ||
            v3 && (profile.Distribution is not ("Ubuntu-24.04" or "Ubuntu-26.04") ||
                !IsWslDistributionName(profile.WslDistributionName) ||
                !string.Equals(wslDistributionName, producer.Distribution, StringComparison.Ordinal)) ||
            !v3 && !string.Equals(profile.Distribution, producer.Distribution, StringComparison.Ordinal) ||
            !IsSha(profile.RuntimeLockSha256) || !IsSha(profile.RuntimeSourceSnapshotSha256) ||
            !IsSha(profile.HostPinsSha256) || !IsSha(profile.TrustedPublicKeySha256) ||
            !IsSha(producer.LockFileSha256) || !IsSha(producer.SourceSnapshotSha256) ||
            v2 && (!IsGitHead(profile.SourceHead) || !IsSha(profile.ProducerImageSha256) ||
                !string.Equals(profile.SourceHead, producer.SourceHead, StringComparison.OrdinalIgnoreCase) ||
                !EqualDigest(profile.RuntimeSourceSnapshotSha256, producer.SourceSnapshotSha256)) ||
            !v2 && (profile.SourceHead is not null || profile.ProducerImageSha256 is not null) ||
            string.IsNullOrWhiteSpace(profile.SigningKeyId) || profile.SigningKeyId.Length > 128)
            throw new InvalidDataException("Generator route profile distribution or external SHA pins are invalid.");
        foreach (string path in new[] { profile.CgroupRootWsl, profile.WorkRootWsl,
                     profile.BudgetDirectoryWsl, profile.SigningKeyWsl })
            ValidateWslAbsolutePath(path, "Generator route WSL host path");
        ValidateCgroupRoot(profile.CgroupRootWsl);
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

    internal static async Task VerifyWslTargetDistributionAsync(IToolProcessRunner runner, string wslExe,
        string wslDistributionName, string? expectedRelease, IReadOnlyDictionary<string, string> environment,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(runner);
        if (!IsWslDistributionName(wslDistributionName))
            throw new InvalidDataException("Generator route WSL distribution name is unsupported.");
        if (expectedRelease is not (null or "24.04" or "26.04"))
            throw new InvalidDataException("Generator route system release is unsupported.");
        string workingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.System);
        if (string.IsNullOrWhiteSpace(workingDirectory) || !Directory.Exists(workingDirectory))
            throw new InvalidDataException("Windows system directory is unavailable for WSL distribution verification.");
        ToolLaunchSpec launch = new(wslExe, workingDirectory,
            ["--distribution", wslDistributionName, "--user", "root", "--exec", "/usr/bin/cat", "--", "/etc/os-release"],
            environment, 16 * 1024, "", 0);
        ToolProcessResult result = await runner.RunAsync(launch, cancellationToken).ConfigureAwait(false);
        if (result.ExitCode != 0 || result.OutputTruncated || result.StandardError.Length != 0 || result.StandardOutput.Length is < 1 or > 16 * 1024)
            throw new InvalidDataException("Selected WSL distribution could not provide bounded /etc/os-release evidence.");
        string osRelease;
        try { osRelease = new UTF8Encoding(false, true).GetString(result.StandardOutput).TrimStart('\uFEFF'); }
        catch (DecoderFallbackException error)
        { throw new InvalidDataException("Selected WSL distribution /etc/os-release is not UTF-8.", error); }
        string? id = null;
        string? versionId = null;
        foreach (string line in osRelease.Split('\n'))
        {
            string valueLine = line.TrimEnd('\r');
            if (valueLine.StartsWith("ID=", StringComparison.Ordinal))
            {
                if (id is not null) throw new InvalidDataException("Selected WSL distribution has duplicate ID fields.");
                id = ParseOsReleaseValue(valueLine[3..]);
            }
            else if (valueLine.StartsWith("VERSION_ID=", StringComparison.Ordinal))
            {
                if (versionId is not null) throw new InvalidDataException("Selected WSL distribution has duplicate VERSION_ID fields.");
                versionId = ParseOsReleaseValue(valueLine[11..]);
            }
        }
        if (!string.Equals(id, "ubuntu", StringComparison.Ordinal) ||
            expectedRelease is not null && !string.Equals(versionId, expectedRelease, StringComparison.Ordinal))
            throw new InvalidDataException("Selected WSL distribution does not match the route's locked Ubuntu release.");
    }

    private static string ParseOsReleaseValue(string value)
    {
        value = value.Trim();
        if (value.Length >= 2 && value[0] == '"' && value[^1] == '"') value = value[1..^1];
        if (value.Length is < 1 or > 128 || value.Any(character => char.IsControl(character) || character is '"' or '\'' or '`' or '$'))
            throw new InvalidDataException("Selected WSL distribution /etc/os-release contains a malformed identity value.");
        return value;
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
        if (captureBytes.Length is < 1 or > MaximumCaptureBytes)
            throw new InvalidDataException("Generator capture exceeds its byte bound or is empty.");
        using JsonDocument document = JsonDocument.Parse(captureBytes.ToArray(),
            new JsonDocumentOptions { MaxDepth = 32, AllowDuplicateProperties = false });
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
            foreach (JsonElement node in nodes.EnumerateArray())
            {
                if (depth > 6) throw new InvalidDataException("Captured project graph exceeds the Core route depth bound.");
                if (++visited > 64) throw new InvalidDataException("Captured project graph exceeds the Core route node bound.");
                if (node.ValueKind != JsonValueKind.Object || !node.TryGetProperty("projectId", out JsonElement idElement) ||
                    idElement.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(idElement.GetString()) ||
                    idElement.GetString()!.Length > 256 || !ids.Add(idElement.GetString()!))
                    throw new InvalidDataException("Captured project IDs are missing, oversized or duplicated.");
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
        snapshot.Files.TryGetValue(relative, out (long Bytes, string Sha256) file) ? file.Sha256 :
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
        long expectedLength = stream.Length;
        byte[] bytes = new byte[checked((int)expectedLength)];
        await stream.ReadExactlyAsync(bytes, token).ConfigureAwait(false);
        if (stream.Length != expectedLength || await stream.ReadAsync(new byte[1], token).ConfigureAwait(false) != 0)
            throw new InvalidDataException("Pinned generator route input changed length while it was read.");
        if (!EqualDigest(Sha(bytes), expectedSha)) throw new InvalidDataException("STALE: generator route file differs from its external SHA pin.");
        return bytes;
    }

    private static FileStream OpenReadLease(string path, int maxBytes)
    {
        SafeToolPaths.CheckComponentsNoLinks(path, directory: false);
        FileStream stream = PinnedRuntimeLease.OpenPinnedInput(path);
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

    internal static bool IsWslDistributionName(string? value) =>
        value is "Ubuntu" or "Ubuntu-24.04" or "Ubuntu-26.04";

    private static void ValidateCgroupRoot(string value)
    {
        if (!value.StartsWith("/sys/fs/cgroup/", StringComparison.Ordinal))
            throw new InvalidDataException("Generator route cgroup root must be beneath /sys/fs/cgroup.");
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
    internal static bool IsGitHead(string? value) => value is { Length: 40 } && value.All(Uri.IsHexDigit);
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
    private static readonly JsonSerializerOptions CanonicalEvidenceJson = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };
    private static readonly string[] ComponentFields = ["core", "capture", "system", "python"];
    private static readonly string[] ComponentV9Fields = [.. ComponentFields, "cgroupHelper"];
    private static readonly string[] CoreComponentFields = ["lockSha256", "sourceHead", "sourceSnapshotSha256"];
    private static readonly string[] CoreComponentV3Fields = [.. CoreComponentFields, "buildToolchain"];
    private static readonly string[] BuildToolchainFields =
    ["schema", "sdkVersion", "sdkTreeSha256", "sdkFileCount", "sdkTotalBytes",
        "sdkArchiveSha512Expected", "acquisitionManifestSha256Expected", "globalJsonSha256", "publishProfile"];
    private static readonly string[] BuildToolchainV2Fields = [.. BuildToolchainFields, "captureAcquisition"];
    private static readonly string[] CaptureComponentFields =
        ["lockSha256", "sdkVersion", "acquisitionReceiptSha256", "manifestSha256", "treeSha256"];
    private static readonly string[] CaptureComponentV8Fields =
        [.. CaptureComponentFields, "fileCount", "totalBytes"];
    private static readonly string[] SingleHashComponentFields = ["lockSha256"];
    private static readonly string[] SystemComponentV4Fields =
    ["lockSha256", "lockPath", "manifestSha256", "manifestPath", "receiptSha256", "receiptPath",
        "treeSha256", "distribution", "release", "architecture"];
    private static readonly string[] SystemComponentV5Fields =
    [.. SystemComponentV4Fields, "sourceEvidenceSha256", "sourceEvidencePath", "sourceSnapshotSha256",
     "repositorySignerFingerprint"];
    private static readonly string[] SystemComponentV6Fields =
    [.. SystemComponentV5Fields, "packageFileInventoryPath", "packageFileInventorySha256"];
    private static readonly string[] PythonComponentFields = ["closureSha256", "filePaths"];
    private const string CgroupHelperLockPath = "provenance/cw-cgroup-dir/csharp-hls-cgroup-helper-runtime-lock.v1.json";
    private const string CgroupHelperBuildReceiptPath = "provenance/cw-cgroup-dir/build-receipt.v1.json";
    private const string CgroupHelperSourceRuntimePath = "provenance/cw-cgroup-dir/source.c";
    private const string CgroupHelperLicenseRuntimePath = "provenance/cw-cgroup-dir/LICENSE";
    private const string CgroupHelperBinaryPath = "usr/bin/cw-cgroup-dir";
    private const string CgroupHelperBinaryBuildIdSha1 = "699966887768f64d8fd16c7832a58e0eea885287";
    private static readonly string[] CgroupHelperComponentFields =
    ["lockSha256", "lockPath", "sourceCommit", "sourceSnapshotSha256", "sourceSha256", "licenseSha256",
        "buildReceiptSha256", "toolchainIdentitySha256", "binaryPath", "binarySha256", "binaryBytes", "fileCount", "totalBytes"];
    private static readonly string[] CgroupHelperLockFields =
    ["schema", "component", "sourceRepository", "sourceCommit", "sourcePath", "sourceSha256", "sourceSnapshotSha256",
        "licensePath", "licenseSha256", "buildReceiptPath", "buildReceiptSha256", "toolchainIdentitySha256",
        "binaryPath", "binaryBytes", "binarySha256", "fileCount", "totalBytes", "files"];
    private static readonly string[] CgroupHelperFileFields = ["path", "bytes", "sha256"];
    private static readonly string[] CgroupHelperReceiptFields =
    ["schema", "sourceRepository", "sourceCommit", "sourcePath", "sourceSha256", "sourceSnapshotSha256",
        "licensePath", "licenseSha256", "target", "toolchain", "toolchainIdentitySha256", "buildArguments",
        "buildCommand", "environment", "reproducibility", "binaryPath", "binaryBytes", "binarySha256", "binaryBuildIdSha1"];
    public string RuntimeDirectory { get; }
    public string LockFilePath { get; }
    public string LockSha256 { get; }
    public string IdentitySha256 { get; }
    public IReadOnlySet<string> ExecutableFiles { get; }
    public long TotalBytes { get; }
    public IReadOnlyDictionary<string, (long Bytes, string Sha256)> Files { get; }
    public string? CoreLockSha256 { get; }
    public string? SystemRelease { get; }

    private CSharpHlsGeneratorRouteRuntimeSnapshot(string runtimeDirectory, string lockFilePath,
        string lockSha256, long totalBytes, IReadOnlyDictionary<string, (long, string)> files,
        IReadOnlySet<string> executableFiles, string? coreLockSha256, string? systemRelease)
    {
        RuntimeDirectory = runtimeDirectory; LockFilePath = lockFilePath; LockSha256 = lockSha256;
        TotalBytes = totalBytes; Files = files; ExecutableFiles = executableFiles;
        CoreLockSha256 = coreLockSha256; SystemRelease = systemRelease;
        IdentitySha256 = ComputeRuntimeIdentity(files, executableFiles);
    }

    internal static string ComputeProducerImageIdentity(string sourceSnapshotSha256,
        IReadOnlyDictionary<string, (long Bytes, string Sha256)> coreFiles)
    {
        if (!IsSha(sourceSnapshotSha256) || coreFiles.Count == 0)
            throw new InvalidDataException("Core producer image identity inputs are empty or malformed.");
        string inventory = string.Join('\n', coreFiles.OrderBy(row => row.Key, StringComparer.Ordinal)
            .Select(row => row.Key + "\t" + row.Value.Bytes.ToString(System.Globalization.CultureInfo.InvariantCulture) +
                "\t" + row.Value.Sha256.ToLowerInvariant()));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            "circuitweave-csharp-hls-producer-image/v1\n" + sourceSnapshotSha256.ToUpperInvariant() +
            "\n" + inventory + "\n"))).ToLowerInvariant();
    }

    private static string ValidateComponents(JsonElement components, string sourceHead, string sourceSnapshot,
        IReadOnlyDictionary<string, (long Bytes, string Sha256)> files, IReadOnlySet<string> executableFiles,
        bool encodedPaths, bool routeLockV3, bool routeLockV4, bool routeLockV5, bool routeLockV6,
        bool routeLockV8, bool routeLockV9, string runtimeDirectory)
    {
        CSharpHlsGeneratorRouteHost.RequireExactFields(components,
            routeLockV9 ? ComponentV9Fields : ComponentFields,
            "Generator route v2 components");
        JsonElement core = components.GetProperty("core");
        JsonElement capture = components.GetProperty("capture");
        JsonElement system = components.GetProperty("system");
        JsonElement python = components.GetProperty("python");
        JsonElement cgroupHelper = routeLockV9 ? components.GetProperty("cgroupHelper") : default;
        bool hasSystemAcquisition = system.TryGetProperty("manifestSha256", out _);
        bool hasSystemSourceEvidence = system.TryGetProperty("sourceEvidenceSha256", out _);
        bool hasSystemPackageInventory = system.TryGetProperty("packageFileInventorySha256", out _);
        CSharpHlsGeneratorRouteHost.RequireExactFields(core,
            routeLockV3 ? CoreComponentV3Fields : CoreComponentFields, "Generator route Core component");
        CSharpHlsGeneratorRouteHost.RequireExactFields(capture,
            routeLockV8 ? CaptureComponentV8Fields : CaptureComponentFields,
            "Generator route capture component");
        CSharpHlsGeneratorRouteHost.RequireExactFields(system,
            hasSystemPackageInventory ? SystemComponentV6Fields : hasSystemSourceEvidence ? SystemComponentV5Fields :
                hasSystemAcquisition ? SystemComponentV4Fields : SingleHashComponentFields,
            "Generator route system component");
        CSharpHlsGeneratorRouteHost.RequireExactFields(python, PythonComponentFields, "Generator route Python component");
        List<string> hashes = new()
                 {
                     RequiredText(core, "lockSha256"), RequiredText(core, "sourceSnapshotSha256"),
                     RequiredText(capture, "lockSha256"), RequiredText(capture, "acquisitionReceiptSha256"),
                     RequiredText(capture, "manifestSha256"), RequiredText(capture, "treeSha256"),
                     RequiredText(system, "lockSha256"), RequiredText(python, "closureSha256")
                 };
        if (hasSystemAcquisition)
            hashes.AddRange([RequiredText(system, "manifestSha256"), RequiredText(system, "receiptSha256"),
                RequiredText(system, "treeSha256")]);
        if (hasSystemSourceEvidence)
            hashes.AddRange([RequiredText(system, "sourceEvidenceSha256"), RequiredText(system, "sourceSnapshotSha256")]);
        if (hasSystemPackageInventory) hashes.Add(RequiredText(system, "packageFileInventorySha256"));
        foreach (string hash in hashes)
            if (!IsSha(hash)) throw new InvalidDataException("Generator route v2 component contains a malformed SHA-256 pin.");
        string coreHead = RequiredText(core, "sourceHead");
        if (!CSharpHlsGeneratorRouteHost.IsGitHead(coreHead) ||
            !string.Equals(coreHead, sourceHead, StringComparison.OrdinalIgnoreCase) ||
            !Equal(RequiredText(core, "sourceSnapshotSha256"), sourceSnapshot))
            throw new InvalidDataException("Generator route v2 nested Core identity differs from the top-level source identity.");
        if (routeLockV3 || routeLockV4 || routeLockV8)
            ValidateBuildToolchain(core.GetProperty("buildToolchain"), routeLockV8);
        if (routeLockV8)
            ValidateCaptureAcquisitionBinding(core.GetProperty("buildToolchain"), capture,
                files, executableFiles, encodedPaths);
        if (routeLockV9 && (!hasSystemSourceEvidence || !hasSystemPackageInventory))
            throw new InvalidDataException("Generator route v9 requires acquisition-backed system package inventory.");
        if (routeLockV4 || routeLockV5 || routeLockV6 || hasSystemAcquisition)
        {
            ValidateSystemAcquisition(system, files, runtimeDirectory,
                hasSystemSourceEvidence, hasSystemPackageInventory, routeLockV9);
        }
        if (routeLockV9)
            ValidateCgroupHelper(cgroupHelper, files, executableFiles, runtimeDirectory);
        string sdkVersion = RequiredText(capture, "sdkVersion");
        if (sdkVersion.Length is < 1 or > 128 || sdkVersion.Any(char.IsControl))
            throw new InvalidDataException("Generator route v2 capture SDK version is malformed.");
        JsonElement pythonPaths = python.GetProperty("filePaths");
        if (pythonPaths.ValueKind != JsonValueKind.Array || pythonPaths.GetArrayLength() is < 1 ||
            pythonPaths.GetArrayLength() > (encodedPaths ? CSharpHlsGeneratorRouteHost.MaximumEncodedFileCount : CSharpHlsGeneratorRouteHost.MaximumFileCount))
            throw new InvalidDataException("Generator route v2 Python closure file paths are malformed.");
        List<object> pythonInventory = [];
        HashSet<string> seenPaths = new(StringComparer.Ordinal);
        string priorPath = "";
        foreach (JsonElement pathElement in pythonPaths.EnumerateArray())
        {
            if (pathElement.ValueKind != JsonValueKind.String || pathElement.GetString() is not { } path)
                throw new InvalidDataException("Generator route v2 Python closure path is not text.");
            string runtimePath = encodedPaths ? DecodePortablePosixPath(path) : path;
            if (encodedPaths) ValidateDecodedRuntimeRelative(runtimePath);
            else ValidateRuntimeRelative(runtimePath);
            if ((priorPath.Length > 0 && string.CompareOrdinal(priorPath, path) >= 0) ||
                !seenPaths.Add(path) || !files.TryGetValue(runtimePath, out (long Bytes, string Sha256) row))
                throw new InvalidDataException("Generator route v2 Python closure paths must be unique, sorted, and present in the file lock.");
            pythonInventory.Add(new { path, bytes = row.Bytes, sha256 = row.Sha256.ToLowerInvariant() });
            priorPath = path;
        }
        byte[] canonicalPython = JsonSerializer.SerializeToUtf8Bytes(pythonInventory);
        string computedPythonClosure = Convert.ToHexString(SHA256.HashData(canonicalPython)).ToLowerInvariant();
        if (!Equal(computedPythonClosure, RequiredText(python, "closureSha256")))
            throw new InvalidDataException("Generator route v2 Python closure SHA does not match its locked file rows.");
        return RequiredText(core, "lockSha256");
    }

    private static void ValidateCgroupHelper(JsonElement component,
        IReadOnlyDictionary<string, (long Bytes, string Sha256)> files,
        IReadOnlySet<string> executableFiles, string runtimeDirectory)
    {
        CSharpHlsGeneratorRouteHost.RequireExactFields(component, CgroupHelperComponentFields,
            "Generator route v9 cgroup-helper component");
        string lockPath = RequiredText(component, "lockPath");
        if (lockPath != CgroupHelperLockPath || RequiredText(component, "binaryPath") != CgroupHelperBinaryPath)
            throw new InvalidDataException("Generator route v9 cgroup-helper paths are not canonical.");
        string lockSha = RequiredText(component, "lockSha256");
        string sourceSnapshot = RequiredText(component, "sourceSnapshotSha256");
        string sourceSha = RequiredText(component, "sourceSha256");
        string licenseSha = RequiredText(component, "licenseSha256");
        string receiptSha = RequiredText(component, "buildReceiptSha256");
        string toolchainSha = RequiredText(component, "toolchainIdentitySha256");
        string binarySha = RequiredText(component, "binarySha256");
        string sourceCommit = RequiredText(component, "sourceCommit");
        long binaryBytes = component.GetProperty("binaryBytes").GetInt64();
        int componentFileCount = component.GetProperty("fileCount").GetInt32();
        long componentTotalBytes = component.GetProperty("totalBytes").GetInt64();
        if (!IsSha(lockSha) || !IsSha(sourceSnapshot) || !IsSha(sourceSha) || !IsSha(licenseSha) ||
            !IsSha(receiptSha) || !IsSha(toolchainSha) || !IsSha(binarySha) ||
            !CSharpHlsGeneratorRouteHost.IsGitHead(sourceCommit) || binaryBytes is < 1 or > MaximumFileBytes ||
            componentFileCount != 4 || componentTotalBytes is < 1 or > MaximumTotalBytes)
            throw new InvalidDataException("Generator route v9 cgroup-helper component pins or counters are malformed.");

        byte[] lockBytes = ReadProvenanceFile(runtimeDirectory, files, lockPath, lockSha, MaximumLockBytes);
        using JsonDocument lockDocument = JsonDocument.Parse(lockBytes, new JsonDocumentOptions { MaxDepth = 12 });
        RequireUnique(lockDocument.RootElement);
        JsonElement helperLock = lockDocument.RootElement;
        CSharpHlsGeneratorRouteHost.RequireExactFields(helperLock, CgroupHelperLockFields,
            "Generator route cgroup-helper runtime lock");
        if (RequiredText(helperLock, "schema") != "circuitweave.csharp-hls-route-cgroup-helper-runtime-lock/v1" ||
            RequiredText(helperLock, "component") != "cw-cgroup-dir" ||
            RequiredText(helperLock, "sourceRepository") != "CircuitWeave-Studio" ||
            RequiredText(helperLock, "sourcePath") != "samples/HybridCPU/wsl-cgroup-dir.c" ||
            RequiredText(helperLock, "licensePath") != "LICENSE" ||
            RequiredText(helperLock, "buildReceiptPath") != CgroupHelperBuildReceiptPath ||
            RequiredText(helperLock, "binaryPath") != CgroupHelperBinaryPath ||
            !string.Equals(RequiredText(helperLock, "sourceCommit"), sourceCommit, StringComparison.OrdinalIgnoreCase) ||
            !Equal(RequiredText(helperLock, "sourceSnapshotSha256"), sourceSnapshot) ||
            !Equal(RequiredText(helperLock, "sourceSha256"), sourceSha) ||
            !Equal(RequiredText(helperLock, "licenseSha256"), licenseSha) ||
            !Equal(RequiredText(helperLock, "buildReceiptSha256"), receiptSha) ||
            !Equal(RequiredText(helperLock, "toolchainIdentitySha256"), toolchainSha) ||
            !Equal(RequiredText(helperLock, "binarySha256"), binarySha) ||
            helperLock.GetProperty("binaryBytes").GetInt64() != binaryBytes ||
            helperLock.GetProperty("fileCount").GetInt32() != componentFileCount ||
            helperLock.GetProperty("totalBytes").GetInt64() != componentTotalBytes)
            throw new InvalidDataException("Generator route v9 cgroup-helper component differs from its embedded runtime lock.");

        JsonElement helperFiles = helperLock.GetProperty("files");
        string[] expectedPaths =
        [CgroupHelperLicenseRuntimePath, CgroupHelperBuildReceiptPath, CgroupHelperSourceRuntimePath, CgroupHelperBinaryPath];
        if (helperFiles.ValueKind != JsonValueKind.Array || helperFiles.GetArrayLength() != componentFileCount)
            throw new InvalidDataException("Generator route cgroup-helper runtime lock file rows are malformed.");
        long totalBytes = 0;
        string previous = "";
        Dictionary<string, (long Bytes, string Sha256)> helperRows = new(StringComparer.Ordinal);
        foreach (JsonElement row in helperFiles.EnumerateArray())
        {
            CSharpHlsGeneratorRouteHost.RequireExactFields(row, CgroupHelperFileFields,
                "Generator route cgroup-helper file row");
            string path = RequiredText(row, "path");
            long bytes = row.GetProperty("bytes").GetInt64();
            string sha = RequiredText(row, "sha256");
            if (bytes is < 1 or > MaximumFileBytes || !IsSha(sha) ||
                (previous.Length > 0 && CompareUtf8Path(previous, path) >= 0) ||
                !helperRows.TryAdd(path, (bytes, sha.ToLowerInvariant())))
                throw new InvalidDataException("Generator route cgroup-helper runtime lock rows are invalid, duplicated or unsorted.");
            totalBytes = checked(totalBytes + bytes);
            if (!files.TryGetValue(path, out (long Bytes, string Sha256) routeRow) || routeRow.Bytes != bytes || !Equal(routeRow.Sha256, sha))
                throw new InvalidDataException("Generator route cgroup-helper lock row differs from the composed runtime file row: " + path);
            previous = path;
        }
        if (expectedPaths.Length != helperRows.Count || expectedPaths.Any(path => !helperRows.ContainsKey(path)) ||
            totalBytes != componentTotalBytes || helperRows[CgroupHelperBinaryPath].Bytes != binaryBytes ||
            !Equal(helperRows[CgroupHelperBinaryPath].Sha256, binarySha) ||
            !Equal(helperRows[CgroupHelperSourceRuntimePath].Sha256, sourceSha) ||
            !Equal(helperRows[CgroupHelperLicenseRuntimePath].Sha256, licenseSha) ||
            !Equal(helperRows[CgroupHelperBuildReceiptPath].Sha256, receiptSha) ||
            !executableFiles.Contains(CgroupHelperBinaryPath))
            throw new InvalidDataException("Generator route cgroup-helper inventory does not match its source/build/binary pins.");

        byte[] receiptBytes = ReadProvenanceFile(runtimeDirectory, files, CgroupHelperBuildReceiptPath,
            receiptSha, 1024 * 1024);
        using JsonDocument receiptDocument = JsonDocument.Parse(receiptBytes, new JsonDocumentOptions { MaxDepth = 12 });
        RequireUnique(receiptDocument.RootElement);
        JsonElement receipt = receiptDocument.RootElement;
        CSharpHlsGeneratorRouteHost.RequireExactFields(receipt, CgroupHelperReceiptFields,
            "Generator route cgroup-helper build receipt");
        if (RequiredText(receipt, "schema") != "circuitweave.csharp-hls-route-cgroup-helper-build-receipt/v1" ||
            RequiredText(receipt, "sourceRepository") != "CircuitWeave-Studio" ||
            RequiredText(receipt, "sourcePath") != "samples/HybridCPU/wsl-cgroup-dir.c" ||
            RequiredText(receipt, "licensePath") != "LICENSE" ||
            RequiredText(receipt, "binaryPath") != CgroupHelperBinaryPath ||
            !string.Equals(RequiredText(receipt, "sourceCommit"), sourceCommit, StringComparison.OrdinalIgnoreCase) ||
            !Equal(RequiredText(receipt, "sourceSha256"), sourceSha) ||
            !Equal(RequiredText(receipt, "sourceSnapshotSha256"), sourceSnapshot) ||
            !Equal(RequiredText(receipt, "licenseSha256"), licenseSha) ||
            !Equal(RequiredText(receipt, "toolchainIdentitySha256"), toolchainSha) ||
            !Equal(RequiredText(receipt, "binarySha256"), binarySha) ||
            receipt.GetProperty("binaryBytes").GetInt64() != binaryBytes ||
            RequiredText(receipt, "binaryBuildIdSha1") != CgroupHelperBinaryBuildIdSha1 ||
            RequiredText(receipt, "reproducibility") != "two-clean-builds-byte-identical")
            throw new InvalidDataException("Generator route cgroup-helper build receipt differs from the helper lock.");
        string computedToolchainSha = Convert.ToHexString(SHA256.HashData(
            CanonicalizeJson(receipt.GetProperty("toolchain")).Append((byte)'\n').ToArray())).ToLowerInvariant();
        if (!Equal(computedToolchainSha, toolchainSha))
            throw new InvalidDataException("Generator route cgroup-helper toolchain digest does not match canonical receipt toolchain JSON.");
        JsonElement target = receipt.GetProperty("target");
        CSharpHlsGeneratorRouteHost.RequireExactFields(target, ["distribution", "release", "architecture"],
            "Generator route cgroup-helper target");
        if (RequiredText(target, "distribution") != "Ubuntu" || RequiredText(target, "release") != "24.04" ||
            RequiredText(target, "architecture") != "x86_64")
            throw new InvalidDataException("Generator route cgroup-helper build target is not the pinned Ubuntu 24.04 x86_64 host.");
        JsonElement buildArguments = receipt.GetProperty("buildArguments");
        if (buildArguments.ValueKind != JsonValueKind.Array || buildArguments.GetArrayLength() != 2 ||
            buildArguments[0].GetString() != "-static-pie" || buildArguments[1].GetString() != "-O2")
            throw new InvalidDataException("Generator route cgroup-helper build flags differ from the pinned recipe.");
        JsonElement buildCommand = receipt.GetProperty("buildCommand");
        string[] expectedCommand = ["/usr/bin/gcc-13", "-static-pie", "-O2", "-o",
            "<output>/usr/bin/cw-cgroup-dir", "<source>/wsl-cgroup-dir.c"];
        if (buildCommand.ValueKind != JsonValueKind.Array || buildCommand.GetArrayLength() != expectedCommand.Length ||
            !buildCommand.EnumerateArray().Select(value => value.GetString()).SequenceEqual(expectedCommand))
            throw new InvalidDataException("Generator route cgroup-helper build command differs from the pinned recipe.");
    }

    private static byte[] CanonicalizeJson(JsonElement element)
    {
        using MemoryStream output = new();
        using (Utf8JsonWriter writer = new(output, new JsonWriterOptions { Encoder = CanonicalEvidenceJson.Encoder }))
            WriteCanonicalJsonElement(writer, element);
        return output.ToArray();
    }

    private static void WriteCanonicalJsonElement(Utf8JsonWriter writer, JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach (JsonProperty property in element.EnumerateObject().OrderBy(item => item.Name, StringComparer.Ordinal))
                {
                    writer.WritePropertyName(property.Name);
                    WriteCanonicalJsonElement(writer, property.Value);
                }
                writer.WriteEndObject();
                break;
            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (JsonElement value in element.EnumerateArray()) WriteCanonicalJsonElement(writer, value);
                writer.WriteEndArray();
                break;
            case JsonValueKind.String:
                writer.WriteStringValue(element.GetString());
                break;
            case JsonValueKind.Number:
                writer.WriteRawValue(element.GetRawText(), skipInputValidation: false);
                break;
            case JsonValueKind.True:
                writer.WriteBooleanValue(true);
                break;
            case JsonValueKind.False:
                writer.WriteBooleanValue(false);
                break;
            case JsonValueKind.Null:
                writer.WriteNullValue();
                break;
            default:
                throw new InvalidDataException("Generator route cgroup-helper toolchain contains an unsupported JSON value.");
        }
    }

    private static void ValidateSystemAcquisition(JsonElement system,
        IReadOnlyDictionary<string, (long Bytes, string Sha256)> files, string runtimeDirectory,
        bool routeLockV5, bool routeLockV6, bool routeLockV9)
    {
        const string lockPath = "provenance/system-runtime/system-lock.json";
        const string manifestPath = "provenance/system-runtime/inputs.v1.json";
        const string receiptPath = "provenance/system-runtime/acquisition-receipt.json";
        if (RequiredText(system, "lockPath") != lockPath || RequiredText(system, "manifestPath") != manifestPath ||
            RequiredText(system, "receiptPath") != receiptPath)
            throw new InvalidDataException("Generator route v4 system provenance paths are not canonical.");
        string distribution = RequiredText(system, "distribution");
        string release = RequiredText(system, "release");
        string architecture = RequiredText(system, "architecture");
        if (distribution.Length is < 2 or > 32 || !Regex.IsMatch(distribution, @"\A[a-z][a-z0-9-]+\z", RegexOptions.CultureInvariant) ||
            release.Length is < 1 or > 32 || !Regex.IsMatch(release, @"\A[0-9][A-Za-z0-9.~-]*\z", RegexOptions.CultureInvariant) ||
            architecture.Length is < 1 or > 32 || !Regex.IsMatch(architecture, @"\A[a-z0-9][a-z0-9-]*\z", RegexOptions.CultureInvariant))
            throw new InvalidDataException("Generator route v4 system distribution identity is malformed.");

        byte[] systemLockBytes = ReadProvenanceFile(runtimeDirectory, files, lockPath,
            RequiredText(system, "lockSha256"), MaximumLockBytes);
        byte[] manifestBytes = ReadProvenanceFile(runtimeDirectory, files, manifestPath,
            RequiredText(system, "manifestSha256"), 1024 * 1024);
        byte[] receiptBytes = ReadProvenanceFile(runtimeDirectory, files, receiptPath,
            RequiredText(system, "receiptSha256"), 1024 * 1024);
        if (routeLockV5)
        {
            const string sourceEvidencePath = "provenance/system-runtime/source-evidence.tar.gz";
            if (RequiredText(system, "sourceEvidencePath") != sourceEvidencePath ||
                RequiredText(system, "repositorySignerFingerprint") != "F6ECB3762474EDA9D21B7022871920D1991BC93C" ||
                !IsSha(RequiredText(system, "sourceSnapshotSha256")))
                throw new InvalidDataException("Generator route v5 system source-evidence identity or path is malformed.");
            _ = ReadProvenanceFile(runtimeDirectory, files, sourceEvidencePath,
                RequiredText(system, "sourceEvidenceSha256"), 256 * 1024 * 1024);
        }
        if (routeLockV6)
        {
            const string inventoryPath = "provenance/system-runtime/package-file-inventory.v1.json";
            if (RequiredText(system, "packageFileInventoryPath") != inventoryPath)
                throw new InvalidDataException("Generator route v6 package-file inventory path is not canonical.");
            byte[] inventoryBytes = ReadProvenanceFile(runtimeDirectory, files, inventoryPath,
                RequiredText(system, "packageFileInventorySha256"), 16 * 1024 * 1024);
            ValidateSystemPackageFileInventory(inventoryBytes, systemLockBytes, files, distribution, release, architecture,
                RequiredText(system, "treeSha256"), routeLockV9);
        }
        ValidateSystemFileLock(systemLockBytes, files, routeLockV9);
        ValidateSystemManifestAndReceipt(manifestBytes, receiptBytes, system, distribution, release, architecture,
            routeLockV5);
    }

    private static void ValidateSystemPackageFileInventory(byte[] inventoryBytes, byte[] systemLockBytes,
        IReadOnlyDictionary<string, (long Bytes, string Sha256)> routeFiles, string distribution, string release,
        string architecture, string expectedTreeSha, bool routeLockV9)
    {
        using JsonDocument document = JsonDocument.Parse(inventoryBytes, new JsonDocumentOptions { MaxDepth = 8 });
        RequireUnique(document.RootElement);
        JsonElement root = document.RootElement;
        CSharpHlsGeneratorRouteHost.RequireExactFields(root, ["schema", "distribution", "release", "architecture", "files"],
            "System package-file inventory");
        if (RequiredText(root, "schema") != "circuitweave.csharp-hls-route-system-runtime-file-inventory/v1" ||
            RequiredText(root, "distribution") != distribution || RequiredText(root, "release") != release ||
            RequiredText(root, "architecture") != architecture)
            throw new InvalidDataException("System package-file inventory schema or target identity differs from the route component.");
        JsonElement rows = root.GetProperty("files");
        if (rows.ValueKind != JsonValueKind.Array || rows.GetArrayLength() is < 1 or > 30_000)
            throw new InvalidDataException("System package-file inventory rows exceed their bound or are empty.");
        List<object> canonicalRows = new(rows.GetArrayLength());
        Dictionary<string, (long Bytes, string Sha256)> inventoryFiles = new(StringComparer.Ordinal);
        string previous = "";
        long totalBytes = 0;
        foreach (JsonElement row in rows.EnumerateArray())
        {
            CSharpHlsGeneratorRouteHost.RequireExactFields(row, ["path", "bytes", "sha256", "executable"],
                "System package-file inventory row");
            string path = RequiredText(row, "path");
            long count = row.GetProperty("bytes").GetInt64();
            string sha = RequiredText(row, "sha256");
            JsonElement executableElement = row.GetProperty("executable");
            if (executableElement.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                throw new InvalidDataException("System package-file inventory executable flag is not Boolean.");
            bool executable = executableElement.GetBoolean();
            ValidateSystemPackageRelative(path);
            if (routeLockV9 && path == CgroupHelperBinaryPath)
                throw new InvalidDataException("Generator route v9 cgroup-helper binary must be supplied by its separately pinned component.");
            if (count is < 0 or > MaximumFileBytes || !IsSha(sha) ||
                (previous.Length > 0 && CompareUtf8Path(previous, path) >= 0) ||
                !inventoryFiles.TryAdd(path, (count, sha.ToLowerInvariant())))
                throw new InvalidDataException("System package-file inventory rows are malformed, duplicated, or unsorted.");
            totalBytes = checked(totalBytes + count);
            if (totalBytes > MaximumTotalBytes)
                throw new InvalidDataException("System package-file inventory exceeds the total byte bound.");
            canonicalRows.Add(new { path, bytes = count, sha256 = sha.ToLowerInvariant(), executable });
            previous = path;
        }
        byte[] canonicalInventory = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = "circuitweave.csharp-hls-route-system-runtime-file-inventory/v1",
            distribution, release, architecture, files = canonicalRows
        }, CanonicalEvidenceJson);
        if (!inventoryBytes.AsSpan().SequenceEqual(canonicalInventory))
            throw new InvalidDataException("System package-file inventory is not canonical compact UTF-8 JSON.");
        string treeSha = Convert.ToHexString(SHA256.HashData(
            JsonSerializer.SerializeToUtf8Bytes(canonicalRows, CanonicalEvidenceJson))).ToLowerInvariant();
        if (!Equal(treeSha, expectedTreeSha))
            throw new InvalidDataException("System package-file inventory tree SHA does not match the route component.");

        using JsonDocument systemLock = JsonDocument.Parse(systemLockBytes, new JsonDocumentOptions { MaxDepth = 8 });
        foreach (JsonElement entry in systemLock.RootElement.EnumerateArray())
        {
            string path = RequiredText(entry, "path");
            long length = entry.GetProperty("length").GetInt64();
            string sha = RequiredText(entry, "sha256");
            if (!inventoryFiles.TryGetValue(path, out (long Bytes, string Sha256) row) || row.Bytes != length || !Equal(row.Sha256, sha))
                throw new InvalidDataException("System package-file inventory does not cover a system-lock row: " + path);
        }
    }

    private static int CompareUtf8Path(string left, string right) =>
        Encoding.UTF8.GetBytes(left).AsSpan().SequenceCompareTo(Encoding.UTF8.GetBytes(right));

    private static byte[] ReadProvenanceFile(string runtimeDirectory,
        IReadOnlyDictionary<string, (long Bytes, string Sha256)> files, string relative, string expectedSha, int maximumBytes)
    {
        if (!files.TryGetValue(relative, out (long Bytes, string Sha256) row) || row.Bytes is < 1 || row.Bytes > maximumBytes || !IsSha(expectedSha) ||
            !Equal(row.Sha256, expectedSha))
            throw new InvalidDataException("Generator route v4 system provenance row is absent, oversized or has a mismatched SHA: " + relative);
        string path = Path.Combine(runtimeDirectory, relative.Replace('/', Path.DirectorySeparatorChar));
        byte[] bytes = File.ReadAllBytes(path);
        string actualSha = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        if (bytes.LongLength != row.Bytes || !Equal(actualSha, expectedSha))
            throw new InvalidDataException("Generator route v4 system provenance bytes differ from the locked row: " + relative);
        return bytes;
    }

    private static void ValidateSystemFileLock(byte[] bytes,
        IReadOnlyDictionary<string, (long Bytes, string Sha256)> files, bool routeLockV9)
    {
        using JsonDocument document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 8 });
        RequireUnique(document.RootElement);
        if (document.RootElement.ValueKind != JsonValueKind.Array || document.RootElement.GetArrayLength() is < 1 or > MaximumFileCount)
            throw new InvalidDataException("Generator route v4 system lock must be a bounded file-entry array.");
        string previous = "";
        foreach (JsonElement entry in document.RootElement.EnumerateArray())
        {
            CSharpHlsGeneratorRouteHost.RequireExactFields(entry, ["path", "length", "sha256"], "Generator route v4 system lock row");
            string path = RequiredText(entry, "path");
            long length = entry.GetProperty("length").GetInt64();
            string sha = RequiredText(entry, "sha256");
            ValidateSystemPackageRelative(path);
            if (routeLockV9 && path == CgroupHelperBinaryPath)
                throw new InvalidDataException("Generator route v9 cgroup-helper binary must not be part of the system package lock.");
            if (length is < 0 or > MaximumFileBytes || !IsSha(sha) ||
                (previous.Length > 0 && string.CompareOrdinal(previous, path) >= 0) ||
                !files.TryGetValue(path, out (long Bytes, string Sha256) runtimeRow) || runtimeRow.Bytes != length || !Equal(runtimeRow.Sha256, sha))
                throw new InvalidDataException("Generator route v4 system lock row is unsorted or differs from locked runtime bytes: " + path);
            previous = path;
        }
    }

    private static void ValidateSystemManifestAndReceipt(byte[] manifestBytes, byte[] receiptBytes,
        JsonElement system, string distribution, string release, string architecture, bool routeLockV5)
    {
        using JsonDocument manifestDocument = JsonDocument.Parse(manifestBytes, new JsonDocumentOptions { MaxDepth = 12 });
        using JsonDocument receiptDocument = JsonDocument.Parse(receiptBytes, new JsonDocumentOptions { MaxDepth = 12 });
        RequireUnique(manifestDocument.RootElement);
        RequireUnique(receiptDocument.RootElement);
        JsonElement manifest = manifestDocument.RootElement;
        JsonElement receipt = receiptDocument.RootElement;
        CSharpHlsGeneratorRouteHost.RequireExactFields(manifest,
            ["schema", "distribution", "release", "architecture", "packages"], "System acquisition manifest");
        string receiptSchema = RequiredText(receipt, "schema");
        const string receiptPrefix = "circuitweave.csharp-hls-route-system-runtime-acquisition/v";
        if (!receiptSchema.StartsWith(receiptPrefix, StringComparison.Ordinal) ||
            !int.TryParse(receiptSchema.AsSpan(receiptPrefix.Length), out int receiptVersion) || receiptVersion is < 1 or > 9 ||
            (routeLockV5 ? receiptVersion != 9 : receiptVersion > 8) ||
            receiptSchema != receiptPrefix + receiptVersion.ToString(System.Globalization.CultureInfo.InvariantCulture))
            throw new InvalidDataException("Generator route v4 system acquisition receipt schema is unsupported.");
        string[] receiptFields = ["schema", "manifestSha256", "distribution", "release", "architecture", "dpkgDebVersion",
            "treeSha256", "fileCount", "totalBytes", "packages"];
        if (receiptVersion == 2)
            receiptFields = [.. receiptFields, "omittedDanglingManSymlinkCount", "omittedDanglingManSymlinks"];
        else if (receiptVersion >= 3)
            receiptFields = [.. receiptFields, "omittedSymlinkCount", "omittedSymlinks"];
        if (receiptVersion == 9)
            receiptFields = [.. receiptFields, "sourceEvidenceSha256", "sourceSnapshotSha256", "repositorySignerFingerprint"];
        CSharpHlsGeneratorRouteHost.RequireExactFields(receipt, receiptFields, "System acquisition receipt");
        if (RequiredText(manifest, "schema") != "circuitweave.csharp-hls-route-system-runtime-inputs/v1" ||
            RequiredText(receipt, "schema") != receiptSchema ||
            RequiredText(manifest, "distribution") != distribution || RequiredText(receipt, "distribution") != distribution ||
            RequiredText(manifest, "release") != release || RequiredText(receipt, "release") != release ||
            RequiredText(manifest, "architecture") != architecture || RequiredText(receipt, "architecture") != architecture ||
            !Equal(Convert.ToHexString(SHA256.HashData(manifestBytes)).ToLowerInvariant(), RequiredText(system, "manifestSha256")) ||
            !Equal(RequiredText(receipt, "manifestSha256"), RequiredText(system, "manifestSha256")) ||
            !Equal(RequiredText(receipt, "treeSha256"), RequiredText(system, "treeSha256")))
            throw new InvalidDataException("Generator route v4 system manifest/receipt identity differs from the component pins.");
        if (receiptVersion == 9 &&
            (!Equal(RequiredText(receipt, "sourceEvidenceSha256"), RequiredText(system, "sourceEvidenceSha256")) ||
             !Equal(RequiredText(receipt, "sourceSnapshotSha256"), RequiredText(system, "sourceSnapshotSha256")) ||
             RequiredText(receipt, "repositorySignerFingerprint") != RequiredText(system, "repositorySignerFingerprint")))
            throw new InvalidDataException("Generator route v5 source-evidence receipt identity differs from the component pins.");

        JsonElement manifestPackages = manifest.GetProperty("packages");
        JsonElement receiptPackages = receipt.GetProperty("packages");
        if (manifestPackages.ValueKind != JsonValueKind.Array || receiptPackages.ValueKind != JsonValueKind.Array ||
            manifestPackages.GetArrayLength() is < 1 or > 256 || manifestPackages.GetArrayLength() != receiptPackages.GetArrayLength())
            throw new InvalidDataException("Generator route v4 system package manifest/receipt rows are malformed.");
        long totalFiles = 0, totalBytes = 0;
        HashSet<string> packagePins = new(StringComparer.Ordinal);
        using JsonElement.ArrayEnumerator manifestEnumerator = manifestPackages.EnumerateArray();
        using JsonElement.ArrayEnumerator receiptEnumerator = receiptPackages.EnumerateArray();
        while (manifestEnumerator.MoveNext() && receiptEnumerator.MoveNext())
        {
            JsonElement expected = manifestEnumerator.Current;
            JsonElement observed = receiptEnumerator.Current;
            CSharpHlsGeneratorRouteHost.RequireExactFields(expected,
                ["name", "version", "architecture", "fileName", "url", "sha256"], "System acquisition package pin");
            CSharpHlsGeneratorRouteHost.RequireExactFields(observed,
                ["name", "version", "architecture", "fileName", "archiveSha256", "fileCount", "expandedBytes"],
                "System acquisition package receipt row");
            foreach (string field in new[] { "name", "version", "architecture", "fileName" })
                if (RequiredText(expected, field) != RequiredText(observed, field))
                    throw new InvalidDataException("Generator route v4 package receipt differs from its manifest: " + field);
            string packageSha = RequiredText(expected, "sha256");
            if (!IsSha(packageSha) || !Equal(packageSha, RequiredText(observed, "archiveSha256")))
                throw new InvalidDataException("Generator route v4 package archive SHA differs from its manifest.");
            packagePins.Add(string.Join("\0", RequiredText(observed, "name"), RequiredText(observed, "version"),
                RequiredText(observed, "architecture"), RequiredText(observed, "fileName"), packageSha));
            string url = RequiredText(expected, "url");
            if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? parsed) || parsed.Scheme != Uri.UriSchemeHttps ||
                parsed.UserInfo.Length != 0 || parsed.Fragment.Length != 0)
                throw new InvalidDataException("Generator route v4 package URL is not an absolute HTTPS URL.");
            int count = observed.GetProperty("fileCount").GetInt32();
            long expanded = observed.GetProperty("expandedBytes").GetInt64();
            if (count < 0 || expanded < 0 || expanded > MaximumTotalBytes)
                throw new InvalidDataException("Generator route v4 package receipt counters are outside their bounds.");
            totalFiles = checked(totalFiles + count);
            totalBytes = checked(totalBytes + expanded);
        }
        if (manifestEnumerator.MoveNext() || receiptEnumerator.MoveNext() ||
            receipt.GetProperty("fileCount").GetInt32() != totalFiles ||
            receipt.GetProperty("totalBytes").GetInt64() != totalBytes ||
            totalFiles > 30_000 || totalBytes > MaximumTotalBytes)
            throw new InvalidDataException("Generator route v4 system acquisition receipt counters do not match its package rows.");
        string dpkgVersion = RequiredText(receipt, "dpkgDebVersion");
        if (dpkgVersion.Length is < 1 or > 256 || dpkgVersion.Any(char.IsControl))
            throw new InvalidDataException("Generator route v4 dpkg-deb tool identity is malformed.");
        ValidateSystemReceiptOmissions(receipt, receiptVersion, packagePins);
    }

    private static void ValidateSystemReceiptOmissions(JsonElement receipt, int version,
        IReadOnlySet<string> packagePins)
    {
        if (version == 1) return;
        string countName = version == 2 ? "omittedDanglingManSymlinkCount" : "omittedSymlinkCount";
        string rowsName = version == 2 ? "omittedDanglingManSymlinks" : "omittedSymlinks";
        JsonElement countElement = receipt.GetProperty(countName);
        JsonElement rows = receipt.GetProperty(rowsName);
        if (countElement.ValueKind != JsonValueKind.Number || !countElement.TryGetInt32(out int count) ||
            count < (version == 9 ? 0 : 1) || count > 4096 ||
            rows.ValueKind != JsonValueKind.Array || rows.GetArrayLength() != count)
            throw new InvalidDataException("System acquisition receipt omission count does not match its bounded row list.");

        string previousPath = "";
        foreach (JsonElement row in rows.EnumerateArray())
        {
            string[] expectedFields = version == 2 ? ["path", "target", "package"] : ["path", "target", "reason", "package"];
            CSharpHlsGeneratorRouteHost.RequireExactFields(row, expectedFields, "System acquisition omitted-link row");
            string path = RequiredText(row, "path");
            string target = RequiredText(row, "target");
            if (path.Length > 4096 || !(path.StartsWith("usr/", StringComparison.Ordinal) ||
                path.StartsWith("etc/", StringComparison.Ordinal)) ||
                path.Contains('\\') || path.Split('/').Any(part => part.Length == 0 || part is "." or "..") ||
                target.Length > 4096 || StringComparer.Ordinal.Compare(previousPath, path) >= 0)
                throw new InvalidDataException("System acquisition receipt omission path, target, or ordering is malformed.");
            previousPath = path;
            if (version >= 3)
            {
                string reason = RequiredText(row, "reason");
                int minimumReasonVersion = reason switch
                {
                    "dangling-target" or "directory-alias" => 3,
                    "unowned-system-config-alias" => 4,
                    "masked-device-alias" => 5,
                    "systemd-user-directory-alias" => 6,
                    "systemd-environment-alias" => 7,
                    "locale-catalog-alias" => 8,
                    _ => 0
                };
                if (minimumReasonVersion == 0 || version < minimumReasonVersion)
                    throw new InvalidDataException("System acquisition receipt omission reason is not valid for its schema version.");
            }
            JsonElement package = row.GetProperty("package");
            CSharpHlsGeneratorRouteHost.RequireExactFields(package,
                ["name", "version", "architecture", "fileName", "archiveSha256"],
                "System acquisition omitted-link package identity");
            string packagePin = string.Join("\0", RequiredText(package, "name"), RequiredText(package, "version"),
                RequiredText(package, "architecture"), RequiredText(package, "fileName"), RequiredText(package, "archiveSha256"));
            if (!packagePins.Contains(packagePin))
                throw new InvalidDataException("System acquisition omission package identity is absent from the receipt package list.");
        }
    }

    private static void ValidateBuildToolchain(JsonElement toolchain, bool captureLinked = false)
    {
        CSharpHlsGeneratorRouteHost.RequireExactFields(toolchain,
            captureLinked ? BuildToolchainV2Fields : BuildToolchainFields,
            "Generator route Core build toolchain");
        string sdkVersion = RequiredText(toolchain, "sdkVersion");
        string sdkTreeSha = RequiredText(toolchain, "sdkTreeSha256");
        string archiveSha = RequiredText(toolchain, "sdkArchiveSha512Expected");
        string manifestSha = RequiredText(toolchain, "acquisitionManifestSha256Expected");
        string globalJsonSha = RequiredText(toolchain, "globalJsonSha256");
        string profile = RequiredText(toolchain, "publishProfile");
        JsonElement sdkFileCountElement = toolchain.GetProperty("sdkFileCount");
        JsonElement sdkTotalBytesElement = toolchain.GetProperty("sdkTotalBytes");
        if (sdkFileCountElement.ValueKind != JsonValueKind.Number || !sdkFileCountElement.TryGetInt32(out int sdkFileCount) ||
            sdkTotalBytesElement.ValueKind != JsonValueKind.Number || !sdkTotalBytesElement.TryGetInt64(out long sdkTotalBytes))
            throw new InvalidDataException("Generator route Core build toolchain counters must be integers.");
        if (RequiredText(toolchain, "schema") != (captureLinked
                ? "circuitweave.csharp-hls-build-toolchain/v2"
                : "circuitweave.csharp-hls-build-toolchain/v1") ||
            sdkVersion != "11.0.100" || !IsSha(sdkTreeSha) ||
            sdkFileCount is < 1 or > 30_000 || sdkTotalBytes is < 1 or > 4L * 1024 * 1024 * 1024 ||
            archiveSha.Length != 128 || archiveSha.Any(ch => !Uri.IsHexDigit(ch) || char.IsUpper(ch)) ||
            !IsSha(manifestSha) || !IsSha(globalJsonSha) ||
            profile != "release-linux-x64-self-contained-v1")
            throw new InvalidDataException("Generator route Core build toolchain metadata is malformed or outside its pinned bounds.");
        if (captureLinked)
        {
            JsonElement binding = toolchain.GetProperty("captureAcquisition");
            CSharpHlsGeneratorRouteHost.RequireExactFields(binding,
                ["lockSha256", "receiptSha256", "manifestSha256", "treeSha256", "fileCount", "totalBytes"],
                "Generator route Core capture-acquisition binding");
            foreach (string field in new[] { "lockSha256", "receiptSha256", "manifestSha256", "treeSha256" })
                if (!IsSha(RequiredText(binding, field)))
                    throw new InvalidDataException("Generator route Core capture-acquisition SHA is malformed: " + field);
            if (binding.GetProperty("fileCount").ValueKind != JsonValueKind.Number ||
                !binding.GetProperty("fileCount").TryGetInt32(out int fileCount) || fileCount is < 1 or > 20_000 ||
                binding.GetProperty("totalBytes").ValueKind != JsonValueKind.Number ||
                !binding.GetProperty("totalBytes").TryGetInt64(out long totalBytes) || totalBytes is < 1 or > CSharpHlsGeneratorRouteHost.MaximumRuntimeBytes)
                throw new InvalidDataException("Generator route Core capture-acquisition counts are malformed.");
        }
    }

    private static void ValidateCaptureAcquisitionBinding(JsonElement toolchain, JsonElement capture,
        IReadOnlyDictionary<string, (long Bytes, string Sha256)> files,
        IReadOnlySet<string> executableFiles, bool encodedPaths)
    {
        JsonElement binding = toolchain.GetProperty("captureAcquisition");
        string[] fields = ["lockSha256", "receiptSha256", "manifestSha256", "treeSha256", "fileCount", "totalBytes"];
        string[] captureFields = ["lockSha256", "acquisitionReceiptSha256", "manifestSha256", "treeSha256", "fileCount", "totalBytes"];
        for (int i = 0; i < fields.Length; i++)
        {
            JsonElement expected = binding.GetProperty(fields[i]);
            JsonElement observed = capture.GetProperty(captureFields[i]);
            bool matches = i < 4
                ? Equal(expected.GetString(), observed.GetString())
                : expected.ValueKind == JsonValueKind.Number && observed.ValueKind == JsonValueKind.Number &&
                  expected.GetInt64() == observed.GetInt64();
            if (!matches)
                throw new InvalidDataException("Generator route v8 Core capture-acquisition pin differs from the capture component: " + fields[i]);
        }

        const string sdkPrefix = "capture/dotnet/sdk/11.0.100/";
        List<(string Path, object Row)> sdkRows = [];
        long sdkTotalBytes = 0;
        foreach ((string routePath, (long bytes, string sha)) in files)
        {
            string path = routePath;
            if (encodedPaths) path = DecodePortablePosixPath(routePath);
            if (!path.StartsWith(sdkPrefix, StringComparison.Ordinal)) continue;
            string relative = path[sdkPrefix.Length..];
            if (relative.Length == 0)
                throw new InvalidDataException("Generator route v8 SDK subtree contains an empty relative path.");
            sdkRows.Add((relative, new
            {
                path = relative,
                kind = "file",
                bytes,
                sha256 = sha.ToLowerInvariant(),
                executable = executableFiles.Contains(routePath)
            }));
            sdkTotalBytes = checked(sdkTotalBytes + bytes);
        }
        sdkRows.Sort((left, right) => CompareUtf8(left.Path, right.Path));
        JsonElement toolchainSdkTree = toolchain.GetProperty("sdkTreeSha256");
        int expectedSdkCount = toolchain.GetProperty("sdkFileCount").GetInt32();
        long expectedSdkBytes = toolchain.GetProperty("sdkTotalBytes").GetInt64();
        byte[] sdkTreeBytes = JsonSerializer.SerializeToUtf8Bytes(sdkRows.Select(row => row.Row).ToArray(),
            CanonicalEvidenceJson);
        string sdkTreeSha = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            "circuitweave-csharp-hls-sdk-tree/v1\n").Concat(sdkTreeBytes).ToArray())).ToLowerInvariant();
        if (!Equal(sdkTreeSha, toolchainSdkTree.GetString()) || sdkRows.Count != expectedSdkCount ||
            sdkTotalBytes != expectedSdkBytes)
            throw new InvalidDataException("Generator route v8 capture component SDK subtree differs from the Core build toolchain pin.");
    }

    private static int CompareUtf8(string left, string right)
    {
        byte[] leftBytes = Encoding.UTF8.GetBytes(left);
        byte[] rightBytes = Encoding.UTF8.GetBytes(right);
        int count = Math.Min(leftBytes.Length, rightBytes.Length);
        for (int index = 0; index < count; index++)
        {
            int difference = leftBytes[index] - rightBytes[index];
            if (difference != 0) return difference;
        }
        return leftBytes.Length.CompareTo(rightBytes.Length);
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
        string schema = RequiredText(documentRoot, "schema");
        bool v2 = schema == CSharpHlsGeneratorRouteHost.LockSchemaV2;
        bool v3 = schema == CSharpHlsGeneratorRouteHost.LockSchemaV3;
        bool v4 = schema == CSharpHlsGeneratorRouteHost.LockSchemaV4;
        bool v5 = schema == CSharpHlsGeneratorRouteHost.LockSchemaV5;
        bool v6 = schema == CSharpHlsGeneratorRouteHost.LockSchemaV6;
        bool v7 = schema == CSharpHlsGeneratorRouteHost.LockSchemaV7;
        bool v8 = schema == CSharpHlsGeneratorRouteHost.LockSchemaV8;
        bool v9 = schema == CSharpHlsGeneratorRouteHost.LockSchemaV9;
        bool encodedPaths = v7 || v8 || v9;
        bool provenanceLock = v2 || v3 || v4 || v5 || v6 || v7 || v8 || v9;
        if (documentRoot.ValueKind != JsonValueKind.Object ||
            schema is not (CSharpHlsGeneratorRouteHost.LockSchema or CSharpHlsGeneratorRouteHost.LockSchemaV2 or
                CSharpHlsGeneratorRouteHost.LockSchemaV3 or CSharpHlsGeneratorRouteHost.LockSchemaV4 or
                CSharpHlsGeneratorRouteHost.LockSchemaV5 or CSharpHlsGeneratorRouteHost.LockSchemaV6 or
                CSharpHlsGeneratorRouteHost.LockSchemaV7 or CSharpHlsGeneratorRouteHost.LockSchemaV8 or
                CSharpHlsGeneratorRouteHost.LockSchemaV9) ||
            RequiredText(documentRoot, "runtime") != "csharp-hls-generator-route-runtime" ||
            RequiredText(documentRoot, "rid") != "linux-x64")
            throw new InvalidDataException("Generator route runtime lock schema or fields are unsupported.");
        CSharpHlsGeneratorRouteHost.RequireExactFields(documentRoot,
            v9 ? CSharpHlsGeneratorRouteHost.LockV9Fields : v8 ? CSharpHlsGeneratorRouteHost.LockV8Fields : v7 ? CSharpHlsGeneratorRouteHost.LockV7Fields :
                v6 ? CSharpHlsGeneratorRouteHost.LockV6Fields : v5 ? CSharpHlsGeneratorRouteHost.LockV5Fields : v4 ? CSharpHlsGeneratorRouteHost.LockV4Fields :
                v3 ? CSharpHlsGeneratorRouteHost.LockV3Fields :
                v2 ? CSharpHlsGeneratorRouteHost.LockV2Fields :
                CSharpHlsGeneratorRouteHost.LockV1Fields,
            "Generator route runtime lock");
        if (encodedPaths && RequiredText(documentRoot, "pathEncoding") != "percent-utf8-upper-hex-v1")
            throw new InvalidDataException("Generator route v7/v8/v9 path encoding is unsupported.");
        bool v2Profile = profile.Schema is CSharpHlsGeneratorRouteHost.ProfileSchemaV2 or
            CSharpHlsGeneratorRouteHost.ProfileSchemaV3;
        if (provenanceLock != v2Profile)
            throw new InvalidDataException("Generator route profile and runtime lock versions must match.");
        string sourceSnapshot = RequiredText(documentRoot, "sourceSnapshotSha256");
        if (!Equal(sourceSnapshot, profile.RuntimeSourceSnapshotSha256))
            throw new InvalidDataException("Generator route runtime source snapshot differs from its profile pin.");
        string? sourceHead = null;
        string? producerImageSha256 = null;
        if (provenanceLock)
        {
            sourceHead = RequiredText(documentRoot, "sourceHead");
            producerImageSha256 = RequiredText(documentRoot, "producerImageSha256");
            if (!CSharpHlsGeneratorRouteHost.IsGitHead(sourceHead) || !IsSha(producerImageSha256) ||
                !string.Equals(sourceHead, profile.SourceHead, StringComparison.OrdinalIgnoreCase) ||
                !Equal(producerImageSha256, profile.ProducerImageSha256))
                throw new InvalidDataException("Generator route lock source revision or producer image differs from the v2 profile pins.");
        }
        JsonElement fileArray = documentRoot.GetProperty("files");
        if (fileArray.ValueKind != JsonValueKind.Array || fileArray.GetArrayLength() is < 1 ||
            fileArray.GetArrayLength() > (encodedPaths ? CSharpHlsGeneratorRouteHost.MaximumEncodedFileCount : CSharpHlsGeneratorRouteHost.MaximumFileCount) ||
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
            string lockedRelative = RequiredText(entry, "path");
            string relative = encodedPaths ? DecodePortablePosixPath(lockedRelative) : lockedRelative;
            if (encodedPaths) ValidateDecodedRuntimeRelative(relative);
            else ValidateRuntimeRelative(relative);
            long count = entry.GetProperty("bytes").GetInt64();
            string sha = RequiredText(entry, "sha256");
            bool executable = entry.GetProperty("executable").ValueKind == JsonValueKind.True;
            if (entry.GetProperty("executable").ValueKind is not (JsonValueKind.True or JsonValueKind.False) ||
                count is < 0 or > MaximumFileBytes || !IsSha(sha) ||
                (previous.Length > 0 && string.CompareOrdinal(previous, lockedRelative) >= 0) ||
                !files.TryAdd(relative, (count, sha)) || !folded.Add(relative))
                throw new InvalidDataException("Generator route runtime lock contains an invalid or duplicate entry.");
            if (executable) executableFiles.Add(relative);
            previous = lockedRelative;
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
        string? coreLockSha256 = null;
        string? systemRelease = null;
        if (provenanceLock)
        {
            coreLockSha256 = ValidateComponents(documentRoot.GetProperty("components"), sourceHead!, sourceSnapshot,
                files, executableFiles, encodedPaths, v3 || v4 || v5 || v6 || v7 || v8 || v9,
                v4, v5, v6 || v9, v8 || v9, v9, root);
            JsonElement systemComponent = documentRoot.GetProperty("components").GetProperty("system");
            if (v4 || v5 || v6 || v7 && systemComponent.TryGetProperty("release", out _) ||
                v8 && systemComponent.TryGetProperty("release", out _) || v9)
            {
                JsonElement system = systemComponent;
                string lockedRelease = RequiredText(system, "release");
                string? expectedRelease = profile.Distribution switch
                {
                    "Ubuntu-24.04" => "24.04",
                    "Ubuntu-26.04" => "26.04",
                    // Legacy v1/v2 profiles used "Ubuntu" for the WSL registration name.
                    // The v9 system component already pins the canonical release.
                    "Ubuntu" when profile.Schema != CSharpHlsGeneratorRouteHost.ProfileSchemaV3 => lockedRelease,
                    _ => null
                };
                if (expectedRelease is null || RequiredText(system, "distribution") != "ubuntu" ||
                    lockedRelease != expectedRelease ||
                    RequiredText(system, "architecture") != "amd64")
                    throw new InvalidDataException("Generator route v4/v5 host distribution differs from the pinned system runtime identity.");
                systemRelease = expectedRelease;
            }
            SortedDictionary<string, (long Bytes, string Sha256)> coreFiles = new(StringComparer.Ordinal);
            foreach ((string relative, (long fileBytes, string sha)) in files)
            {
                if (!relative.StartsWith("core/", StringComparison.Ordinal)) continue;
                string coreRelative = relative["core/".Length..];
                if (coreRelative.Length == 0 || !coreFiles.TryAdd(coreRelative, (fileBytes, sha.ToLowerInvariant())))
                    throw new InvalidDataException("Generator route v2 lock contains a duplicate or empty Core runtime row.");
            }
            string computedImage = ComputeProducerImageIdentity(sourceSnapshot, coreFiles);
            if (!Equal(computedImage, producerImageSha256) || !Equal(computedImage, profile.ProducerImageSha256))
                throw new InvalidDataException("Generator route v2 producer image SHA does not match the locked core/ rows.");
        }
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
        return new(root, lockPath, profile.RuntimeLockSha256.ToUpperInvariant(), total, files, executableFiles,
            coreLockSha256, systemRelease);
    }

    internal async Task CopyToOwnedStageAsync(string destinationDirectory, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        string destination = SafeToolPaths.RequireCanonicalAbsolute(destinationDirectory);
        string parent = Path.GetDirectoryName(destination) ?? throw new IOException("Missing generator stage parent.");
        SafeToolPaths.CheckComponentsNoLinks(parent, directory: true);
        using var owner = PinnedRuntimeLease.HoldStageRoot(parent);
        using var lease = PrivateWindowsToolStage.CreateCatalogStage(owner, destination);
        await PinnedRuntimeLease.CopyLockedRuntimeAsync(RuntimeDirectory, Files, destination, token).ConfigureAwait(false);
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

    private static void ValidateSystemPackageRelative(string path)
    {
        bool invalidUtf8;
        try { _ = new UTF8Encoding(false, true).GetByteCount(path); invalidUtf8 = false; }
        catch (EncoderFallbackException) { invalidUtf8 = true; }
        // This is an opaque key from a POSIX package inventory, not a path resolved by the
        // Windows host. Backslash is a legal POSIX filename character (systemd escapes unit
        // names with literal "\\xNN"); traversal is still blocked by slash components below.
        if (invalidUtf8 || path.Length is < 1 or > 1024 || path[0] == '/' ||
            path.Contains('\0') || path.Any(char.IsControl) ||
            path.Split('/').Any(component => component.Length == 0 || component is "." or ".."))
            throw new InvalidDataException("Generator route system package path is unsafe.");
    }

    private static string DecodePortablePosixPath(string encoded)
    {
        if (encoded.Length is < 1 or > 4096 || encoded[0] == '/' || encoded.Contains('\\') || encoded.Contains('\0'))
            throw new InvalidDataException("Generator route encoded path is empty, absolute, or contains a raw backslash.");
        List<string> components = [];
        foreach (string component in encoded.Split('/'))
        {
            if (component.Length == 0) throw new InvalidDataException("Generator route encoded path contains an empty component.");
            List<byte> bytes = [];
            for (int index = 0; index < component.Length; index++)
            {
                char ch = component[index];
                if (ch == '%')
                {
                    if (index + 2 >= component.Length || !UpperHex(component[index + 1]) || !UpperHex(component[index + 2]))
                        throw new InvalidDataException("Generator route path percent escapes must use uppercase hexadecimal.");
                    bytes.Add((byte)((Hex(component[index + 1]) << 4) | Hex(component[index + 2])));
                    index += 2;
                }
                else if (ch <= 0x7f && PortablePathByte(ch))
                    bytes.Add((byte)ch);
                else
                    throw new InvalidDataException("Generator route path contains a noncanonical raw byte.");
            }
            string decoded;
            try { decoded = new UTF8Encoding(false, true).GetString(bytes.ToArray()); }
            catch (DecoderFallbackException error)
            { throw new InvalidDataException("Generator route encoded path is not valid UTF-8.", error); }
            if (decoded is "" or "." or ".." || decoded.Contains('/') || decoded.Contains('\\') || decoded.Contains('\0') ||
                decoded.Any(char.IsControl) || decoded.IndexOfAny(['<', '>', ':', '"', '|', '?', '*']) >= 0 ||
                decoded.EndsWith(' ') || decoded.EndsWith('.') || IsWindowsDeviceName(decoded))
                throw new InvalidDataException("Generator route encoded path decodes to an unsafe component.");
            if (!string.Equals(EncodePortablePathComponent(decoded), component, StringComparison.Ordinal))
                throw new InvalidDataException("Generator route path encoding is not canonical.");
            components.Add(decoded);
        }
        string path = string.Join('/', components);
        if (path.Length > 1024 || Path.IsPathRooted(path))
            throw new InvalidDataException("Generator route decoded path exceeds its bound or is rooted.");
        return path;
    }

    private static string EncodePortablePathComponent(string component)
    {
        StringBuilder encoded = new();
        foreach (byte value in Encoding.UTF8.GetBytes(component))
        {
            if (PortablePathByte((char)value)) encoded.Append((char)value);
            else encoded.Append('%').Append(value.ToString("X2", System.Globalization.CultureInfo.InvariantCulture));
        }
        return encoded.ToString();
    }

    private static bool PortablePathByte(char ch) =>
        ch is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '.' or '_' or '+' or '-';
    private static bool UpperHex(char ch) => ch is >= '0' and <= '9' or >= 'A' and <= 'F';
    private static int Hex(char ch) => ch <= '9' ? ch - '0' : ch - 'A' + 10;

    private static bool IsWindowsDeviceName(string component)
    {
        string basename = component.Split('.')[0];
        return basename.Equals("CON", StringComparison.OrdinalIgnoreCase) ||
               basename.Equals("PRN", StringComparison.OrdinalIgnoreCase) ||
               basename.Equals("AUX", StringComparison.OrdinalIgnoreCase) ||
               basename.Equals("NUL", StringComparison.OrdinalIgnoreCase) ||
               Regex.IsMatch(basename, @"\A(?:COM|LPT)[1-9]\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    private static void ValidateDecodedRuntimeRelative(string path)
    {
        if (path.Length is < 1 or > 1024 || path[0] == '/' || Path.IsPathRooted(path) || path.Contains('\\') ||
            path.Contains('\0') || path.Any(char.IsControl) || path.IndexOfAny(['<', '>', ':', '"', '|', '?', '*']) >= 0 ||
            path.Split('/').Any(part => part.Length == 0 || part is "." or ".." || part.EndsWith(' ') ||
                part.EndsWith('.') || IsWindowsDeviceName(part)))
            throw new InvalidDataException("Generator route runtime contains an unsafe decoded relative path.");
    }
    internal static string ComputeRuntimeIdentity(IReadOnlyDictionary<string, (long Bytes, string Sha256)> files,
        IReadOnlySet<string> executableFiles) =>
        Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(string.Join('\n', files.OrderBy(x => x.Key, StringComparer.Ordinal)
            .Select(x => x.Key + ":" + x.Value.Sha256.ToUpperInvariant() + ":" +
                (executableFiles.Contains(x.Key) ? "x" : "-"))) + "\n")));
    private static bool IsSha(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);
    private static bool Equal(string? left, string? right) => IsSha(left) && IsSha(right) &&
        CryptographicOperations.FixedTimeEquals(Convert.FromHexString(left!), Convert.FromHexString(right!));
}
