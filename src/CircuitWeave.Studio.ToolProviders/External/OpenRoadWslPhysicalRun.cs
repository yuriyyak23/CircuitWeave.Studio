// SPDX-License-Identifier: GPL-3.0-only
using System.Runtime.InteropServices;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;

namespace CircuitWeave.Studio.ToolProviders.External;

public sealed record OpenRoadWslPhysicalResult(ToolRunStatus Status, string Message,
    string? ArtifactId = null, string? Top = null, string? SourceSha256 = null,
    string? NetlistSha256 = null, string? YosysSha256 = null, string? YosysRuntimeIdentitySha256 = null,
    string? OpenRoadVersion = null, string? OpenRoadSha256 = null, string? OpenRoadRuntimeIdentitySha256 = null,
    string? LibertySha256 = null, string? TechnologyLefSha256 = null, string? CellLefSha256 = null,
    string? MetricsSha256 = null, string? MetricsJson = null, double? CellAreaUm2 = null,
    double? CoreAreaUm2 = null, double? UtilizationPercent = null, int? CellCount = null,
    int? PlacedCellCount = null, int? PlacementFailures = null,
    string? TimingConstraintsSha256 = null, string? TimingReportSha256 = null,
    string? TimingReport = null, double? ExperimentalWorstPathSlackNs = null,
    string? ExperimentalStartpoint = null, string? ExperimentalEndpoint = null,
    string? ActivityVcdSha256 = null, string? ActivityAnnotationReport = null,
    string? PowerReport = null, int? DirectVcdAnnotatedPinCount = null,
    int? UnannotatedCellPinCount = null, string? ActivityReceiptSha256 = null,
    string? RoutingReport = null, string? RoutingReportSha256 = null,
    string? RoutingDrcReport = null, string? RoutingDrcReportSha256 = null,
    string? RoutingDrcMetricSummary = null, string? RoutingDrcMetricSummarySha256 = null,
    string? RoutingGuideCoverage = null, string? RoutingGuideCoverageSha256 = null,
    string? RoutingWireLengthReport = null, string? RoutingWireLengthReportSha256 = null,
    string? RoutingDefText = null, string? RoutingDefSha256 = null,
    int? TapCellCount = null, string? TapCellMaster = null,
    double? TapCellDistanceMicrons = null, string? PhysicalRecipeSha256 = null,
    int? WellContinuityFillerCellCount = null, string? WellContinuityFillerCellMasters = null,
    int? PdnSpecialNetCount = null, int? PdnStripeSegmentCount = null,
    int? TapCellPowerGroundConnectionCount = null, int? TapCellSpecialNetDefReferenceCount = null,
    int? TapCellSpecialNetDefWildcardMappingCount = null)
{
    public string? GuestDistribution { get; init; }
    public string? OpenRoadLockSha256 { get; init; }
    public ReadOnlyMemory<byte> MappedNetlistBytes { get; internal init; }
    public ReadOnlyMemory<byte> TimingConstraintsBytes { get; internal init; }
    public ReadOnlyMemory<byte> LibertyBytes { get; internal init; }
    public ReadOnlyMemory<byte> TechnologyLefBytes { get; internal init; }
    public ReadOnlyMemory<byte> CellLefBytes { get; internal init; }
    public ReadOnlyMemory<byte> ActivityVcdBytes { get; internal init; }
    public ReadOnlyMemory<byte> ActivityReceiptBytes { get; internal init; }
    public ReadOnlyMemory<byte> SourceRtlBytes { get; internal init; }
    public ReadOnlyMemory<byte> OpenRoadRecipeBytes { get; internal init; }
    public ReadOnlyMemory<byte> YosysScriptBytes { get; internal init; }
    public ReadOnlyMemory<byte> AbcWrapperBytes { get; internal init; }
    public ReadOnlyMemory<byte> ExecutionRecipeBytes { get; internal init; }
    public string? ExecutionRecipeSha256 { get; internal init; }
    public string? YosysStatisticsJson { get; init; }
    public string? YosysStatisticsSha256 { get; init; }
    public ReadOnlyMemory<byte> RunProvenanceBytes { get; internal init; }
    public string? RunProvenanceSha256 { get; internal init; }
    public RamTargetEvidenceV1? RamTargetEvidence { get; internal init; }
    public RamTargetObservationV1? RamTargetObservation { get; internal init; }
    public ReadOnlyMemory<byte> OpenRoadRuntimeLockBytes { get; internal init; }
    public ReadOnlyMemory<byte> YosysRuntimeInventoryBytes { get; internal init; }
}

/// <summary>One explicit Yosys-to-OpenROAD experimental placement/routing run from exact accepted RTL bytes.</summary>
public sealed class OpenRoadWslPhysicalRun
{
    public const int MaximumCollateralBytes = OpenRoadWslRuntimeSnapshot.MaximumCollateralBytes;
    public const int MaximumInputBytes = 1024 * 1024;
    public const int MaximumExecutionRecipeInputBytes = 16 * 1024;
    private const int MaximumCapturedBytes = 1024 * 1024;
    public const int MaximumOutputArtifactBytes = 256 * 1024;
    private const int MaximumRoutingDefBytes = 512 * 1024;
    private const long MaximumGuestTmpfsBytes = 64L * 1024 * 1024;
    private const string TapCellMaster = "sky130_fd_sc_hd__tapvpwrvgnd_1";
    private const double TapCellDistanceMicrons = 14;
    private const string WellContinuityFillerMasters =
        "sky130_fd_sc_hd__fill_1 sky130_fd_sc_hd__fill_2 sky130_fd_sc_hd__fill_4 sky130_fd_sc_hd__fill_8";
    private const string Loader = "/lib64/ld-linux-x86-64.so.2";
    private const string NetlistFrame = "CW_MAPPED_NETLIST_BASE64";
    private const string StatisticsFrame = "CW_YOSYS_STATS_BASE64";
    private const string TimingFrame = "CW_OPENROAD_TIMING_BASE64";
    private const string MetricsFrame = "CW_OPENROAD_METRICS_BASE64";
    private const string ActivityMarker = "CW_OPENROAD_ACTIVITY_BEGIN\n";
    private const string PowerMarker = "CW_OPENROAD_POWER_BEGIN\n";
    private const string RoutingMarker = "CW_OPENROAD_ROUTING_BEGIN\n";
    private const string RoutingDrcMarker = "CW_OPENROAD_ROUTING_DRC_BEGIN\n";
    private const string RoutingCoverageMarker = "CW_OPENROAD_ROUTING_COVERAGE_BEGIN\n";
    private const string RoutingWireLengthMarker = "CW_OPENROAD_ROUTING_WIRELENGTH_BEGIN\n";
    private const string RoutingDefMarker = "CW_OPENROAD_ROUTED_DEF_BEGIN\n";
    private const string RoutingDefEndMarker = "CW_OPENROAD_ROUTED_DEF_END\n";
    private const string ExperimentalSdc = "# Sample-only virtual-clock timing assumptions; not target constraints.\n" +
        "create_clock -name CW_EXPERIMENTAL_VIRTUAL -period 10.0\n" +
        "set_input_delay -clock CW_EXPERIMENTAL_VIRTUAL -max 1.0 [all_inputs]\n" +
        "set_output_delay -clock CW_EXPERIMENTAL_VIRTUAL -max 1.0 [all_outputs]\n" +
        "set_input_transition 0.10 [all_inputs]\n" +
        "set_load 0.005 [all_outputs]\n";
    private static readonly TimeSpan WallBudget = TimeSpan.FromSeconds(180);
    private readonly IToolProcessRunner _processRunner;
    private readonly bool _enforceGuestCgroup;

    public OpenRoadWslPhysicalRun() : this(new BoundedProcessRunner(), enforceGuestCgroup: true) { }

    internal OpenRoadWslPhysicalRun(IToolProcessRunner processRunner, bool enforceGuestCgroup = false)
    {
        _processRunner = processRunner ?? throw new ArgumentNullException(nameof(processRunner));
        _enforceGuestCgroup = enforceGuestCgroup;
    }

    public Task<OpenRoadWslPhysicalResult> RunAsync(YosysWslRuntimeProfile yosysProfile,
        OpenRoadWslRuntimeProfile openRoadProfile, string artifactId, string top,
        ReadOnlyMemory<byte> source, string expectedSourceSha256, bool userApproved,
        CancellationToken cancellationToken = default) => RunCoreAsync(yosysProfile, openRoadProfile,
            artifactId, top, source, expectedSourceSha256, userApproved, null, null, cancellationToken);

    public Task<OpenRoadWslPhysicalResult> RunRamCandidateAsync(YosysWslRuntimeProfile yosysProfile,
        OpenRoadWslRuntimeProfile openRoadProfile, string artifactId, string top,
        ReadOnlyMemory<byte> source, string expectedSourceSha256, bool userApproved,
        StudioRamTargetSubject ramCandidate, CancellationToken cancellationToken = default)
        => RunRamCandidateAsync(yosysProfile, openRoadProfile, artifactId, top, source, expectedSourceSha256,
            userApproved, ramCandidate, cancellationToken, null);

    public Task<OpenRoadWslPhysicalResult> RunRamCandidateAsync(YosysWslRuntimeProfile yosysProfile,
        OpenRoadWslRuntimeProfile openRoadProfile, string artifactId, string top,
        ReadOnlyMemory<byte> source, string expectedSourceSha256, bool userApproved,
        StudioRamTargetSubject ramCandidate, CancellationToken cancellationToken, StudioRamCandidateReviewPin? candidatePin)
    {
        ArgumentNullException.ThrowIfNull(ramCandidate);
        return RunCoreAsync(yosysProfile, openRoadProfile, artifactId, top, source, expectedSourceSha256,
            userApproved, null, null, cancellationToken, ramCandidate, candidatePin);
    }

    /// <summary>Reconstructs a diagnostic observation from the exact reports retained for export.</summary>
    public static RamTargetObservationV1 RebindRamTargetObservation(OpenRoadWslPhysicalResult result,
        RamTargetEvidenceV1 evidence, ReadOnlyMemory<byte> statistics, ReadOnlyMemory<byte> metrics,
        ReadOnlyMemory<byte> timing)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(evidence);
        if (result.Status != ToolRunStatus.CompletedUnqualified || result.RamTargetEvidence != evidence ||
            result.RamTargetObservation is not { } observation || result.Top != evidence.Provenance.Top)
            throw new InvalidDataException("OpenROAD result differs from the admitted RAM observation.");

        static byte[] OwnReport(ReadOnlyMemory<byte> bytes, string expected, string label)
        {
            if (bytes.Length is < 1 or > MaximumOutputArtifactBytes)
                throw new InvalidDataException("OpenROAD report exceeds its captured byte bounds: " + label);
            byte[] owned = bytes.ToArray();
            if (Convert.ToHexStringLower(SHA256.HashData(owned)) != expected)
                throw new InvalidDataException("OpenROAD report differs from the pinned run: " + label);
            return owned;
        }

        OpenRoadRunProvenanceV1 provenance = evidence.Provenance;
        byte[] statsBytes = OwnReport(statistics, provenance.YosysStatisticsSha256, "Yosys statistics");
        byte[] metricsBytes = OwnReport(metrics, provenance.OpenRoadMetricsSha256, "OpenROAD metrics");
        byte[] timingBytes = OwnReport(timing, provenance.TimingReportSha256, "timing report");
        try
        {
            UTF8Encoding utf8 = new UTF8Encoding(false, true);
            (double area, int cells) = ValidateYosysStatistics(utf8.GetString(statsBytes), provenance.Top);
            double utilization = ValidateMetrics(metricsBytes);
            (double slack, string? startpoint, string? endpoint) = ValidateTimingReport(utf8.GetString(timingBytes).Trim());
            if (area != result.CellAreaUm2 || cells != result.CellCount || utilization != result.UtilizationPercent ||
                slack != result.ExperimentalWorstPathSlackNs || startpoint != result.ExperimentalStartpoint ||
                endpoint != result.ExperimentalEndpoint)
                throw new InvalidDataException("OpenROAD result metrics differ from the pinned reports.");
            RamTargetObservationV1 exact = RamTargetObservationV1.Bind(evidence, observation.Candidate, area, utilization, cells, slack);
            if (exact.ObservationId != observation.ObservationId)
                throw new InvalidDataException("RAM target observation differs from the pinned reports.");
            return exact;
        }
        catch (Exception error) when (error is JsonException or DecoderFallbackException or FormatException or
            OverflowException or KeyNotFoundException or InvalidOperationException)
        {
            throw new InvalidDataException("OpenROAD report is invalid for RAM target export.", error);
        }
    }

    public async Task<OpenRoadWslPhysicalResult> RunVerifiedPowerExperimentAsync(
        YosysWslRuntimeProfile yosysProfile, OpenRoadWslRuntimeProfile openRoadProfile,
        ReadOnlyMemory<byte> source, string expectedSourceSha256, OpenRoadPowerActivitySnapshot activity,
        bool userApproved, CancellationToken cancellationToken = default)
    {
        if (!userApproved) return new(ToolRunStatus.Blocked, "No explicit user approval for the OpenROAD experiment.");
        if (cancellationToken.IsCancellationRequested) return new(ToolRunStatus.Cancelled, "OpenROAD experiment cancelled.");
        if (activity is null || activity.ActivityVcd is not { Length: > 0 and <= 128 * 1024 } ||
            activity.VerifiedReceipt.IsEmpty ||
            activity.IcarusTestbenchSha256 != CorePowerActivityExperimentPins.IcarusTestbenchSha256 ||
            Convert.ToHexString(SHA256.HashData(activity.VerifiedReceipt.Span)) != CorePowerActivityExperimentPins.ActivityReceiptSha256)
            return new(ToolRunStatus.Blocked, "Verified Icarus activity receipt required.");

        // The public snapshot exposes a mutable byte array. Validate and stage one private copy.
        OpenRoadWslPhysicalResult result = await RunCoreCandidatePowerExperimentAsync(yosysProfile,
            openRoadProfile, source, expectedSourceSha256, activity.ActivityVcd.ToArray(), activity.ActivityVcdSha256,
            activity.ActivityReceiptSha256, userApproved, cancellationToken).ConfigureAwait(false);
        return result.Status == ToolRunStatus.CompletedUnqualified
            ? result with { ActivityReceiptBytes = activity.VerifiedReceipt }
            : result;
    }

    public async Task<OpenRoadWslPhysicalResult> RunCoreCandidatePowerExperimentAsync(YosysWslRuntimeProfile yosysProfile,
        OpenRoadWslRuntimeProfile openRoadProfile, ReadOnlyMemory<byte> source, string expectedSourceSha256,
        ReadOnlyMemory<byte> activityVcd, string expectedActivityVcdSha256,
        string expectedActivityReceiptSha256, bool userApproved,
        CancellationToken cancellationToken = default)
    {
        const string expectedSource = CorePowerActivityExperimentPins.SourceSha256;
        const string expectedVcd = CorePowerActivityExperimentPins.ActivityVcdSha256;
        const string expectedReceipt = CorePowerActivityExperimentPins.ActivityReceiptSha256;
        if (source.Length is < 1 or > MaximumInputBytes || activityVcd.Length is < 1 or > 128 * 1024 ||
            !Convert.ToHexString(SHA256.HashData(source.Span)).Equals(expectedSource, StringComparison.Ordinal) ||
            !string.Equals(expectedSourceSha256, expectedSource, StringComparison.OrdinalIgnoreCase) ||
            !Convert.ToHexString(SHA256.HashData(activityVcd.Span)).Equals(expectedVcd, StringComparison.Ordinal) ||
            !string.Equals(expectedActivityVcdSha256, expectedVcd, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(expectedActivityReceiptSha256, expectedReceipt, StringComparison.OrdinalIgnoreCase))
            return new OpenRoadWslPhysicalResult(ToolRunStatus.Blocked,
                "Power experiment accepts only the fixed Core rtl-000 candidate and its recorded Icarus activity VCD/receipt.");
        OpenRoadWslPhysicalResult result = await RunCoreAsync(yosysProfile, openRoadProfile, "rtl-000", "scalar_addw", source,
            expectedSourceSha256, userApproved, activityVcd, expectedActivityVcdSha256, cancellationToken).ConfigureAwait(false);
        return result.Status == ToolRunStatus.CompletedUnqualified
            ? result with { ActivityReceiptSha256 = expectedReceipt }
            : result;
    }

    private async Task<OpenRoadWslPhysicalResult> RunCoreAsync(YosysWslRuntimeProfile yosysProfile,
        OpenRoadWslRuntimeProfile openRoadProfile, string artifactId, string top,
        ReadOnlyMemory<byte> source, string expectedSourceSha256, bool userApproved,
        ReadOnlyMemory<byte>? activityVcd, string? expectedActivityVcdSha256,
        CancellationToken cancellationToken, StudioRamTargetSubject? ramCandidate = null,
        StudioRamCandidateReviewPin? candidatePin = null)
    {
        if (!userApproved) return new(ToolRunStatus.Blocked, "No explicit user approval for the OpenROAD experiment.");
        if (cancellationToken.IsCancellationRequested) return new(ToolRunStatus.Cancelled, "OpenROAD experiment cancelled.");
        string? stageRoot = null;
        bool processCleanupConfirmed = true;
        List<PinnedRuntimeLease> runtimeLeases = new(2);
        try
        {
            if (!OperatingSystem.IsWindows() || RuntimeInformation.ProcessArchitecture != Architecture.X64)
                throw new PlatformNotSupportedException("WSL OpenROAD requires Windows x64.");
            yosysProfile = yosysProfile with { Distribution = openRoadProfile.Distribution };
            YosysWslRuntimeSnapshot.ValidateProfile(yosysProfile);
            OpenRoadWslRuntimeSnapshot.ValidateProfile(openRoadProfile);
            string topName = top ?? string.Empty;
            string expectedDigest = expectedSourceSha256 ?? string.Empty;
            if (string.IsNullOrWhiteSpace(artifactId) || artifactId.Length > 256 || artifactId.Any(char.IsControl) ||
                !Regex.IsMatch(topName, @"\A[A-Za-z_][A-Za-z0-9_]{0,127}\z", RegexOptions.CultureInvariant) ||
                source.Length is < 1 or > MaximumInputBytes ||
                !Regex.IsMatch(expectedDigest, @"\A[0-9a-fA-F]{64}\z", RegexOptions.CultureInvariant))
                throw new InvalidDataException("Invalid bounded OpenROAD input identity.");
            byte[] sourceBytes = source.ToArray();
            byte[] sourceHash = SHA256.HashData(sourceBytes);
            if (!CryptographicOperations.FixedTimeEquals(sourceHash, Convert.FromHexString(expectedDigest)))
                throw new InvalidDataException("STALE: accepted RTL bytes differ from the requested SHA-256.");
            if (ramCandidate is not null &&
                !string.Equals(ramCandidate.RtlSha256, Convert.ToHexStringLower(sourceHash), StringComparison.Ordinal))
                throw new InvalidDataException("RAM candidate RTL differs from the accepted source.");
            if (candidatePin is not null && (ramCandidate is null || !candidatePin.MatchesAdmittedSubject(ramCandidate)))
                throw new InvalidDataException("RAM candidate pin differs from the accepted subject.");

            YosysWslRuntimeSnapshot yosys = await YosysWslRuntimeSnapshot.CaptureAsync(yosysProfile,
                cancellationToken, includeSky130HdLiberty: true).ConfigureAwait(false);
            OpenRoadWslRuntimeSnapshot openRoad = await OpenRoadWslRuntimeSnapshot.CaptureAsync(
                openRoadProfile, cancellationToken).ConfigureAwait(false);
            DirectoryInfo stage = PrivateWindowsToolStage.CreateOwned("cw-openroad-wsl-");
            stageRoot = stage.FullName;
            string yosysRoot = Path.Combine(stageRoot, "runtime", "yosys");
            string openRoadRoot = Path.Combine(stageRoot, "runtime", "openroad");
            string inputRoot = Path.Combine(stageRoot, "input");
            Directory.CreateDirectory(yosysRoot); Directory.CreateDirectory(openRoadRoot);
            Directory.CreateDirectory(inputRoot);
            using var inputDirectory = PinnedRuntimeLease.HoldStageRoot(inputRoot);
            await PinnedRuntimeLease.CopyYosysRuntimeAsync(yosys, yosysRoot, cancellationToken).ConfigureAwait(false);
            Dictionary<string, string> openRoadPins = openRoad.Files.ToDictionary(pair => pair.Key,
                pair => pair.Value.Sha256, StringComparer.Ordinal);
            await PinnedRuntimeLease.CopyLockedRuntimeAsync(openRoad.Profile.RuntimeDirectory, openRoad.Files, openRoadRoot, cancellationToken).ConfigureAwait(false);
            runtimeLeases.Add(await PinnedRuntimeLease.OpenAsync(stageRoot, yosysRoot, yosys.FileSha256,
                cancellationToken).ConfigureAwait(false));
            runtimeLeases.Add(await PinnedRuntimeLease.OpenAsync(stageRoot, openRoadRoot, openRoadPins,
                cancellationToken).ConfigureAwait(false));

            string rtlPath = Path.Combine(inputRoot, "candidate.sv");
            string libertyPath = Path.Combine(inputRoot, "sky130.lib");
            string technologyLefPath = Path.Combine(inputRoot, "technology.lef");
            string cellLefPath = Path.Combine(inputRoot, "cells.lef");
            string sdcPath = Path.Combine(inputRoot, "experiment.sdc");
            string? activityPath = null;
            static async Task StageInputAsync(string path, ReadOnlyMemory<byte> bytes, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                await using FileStream output = new(path, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                    64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
                await output.WriteAsync(bytes, token).ConfigureAwait(false);
                await output.FlushAsync(token).ConfigureAwait(false);
            }
            await StageInputAsync(rtlPath, sourceBytes, cancellationToken).ConfigureAwait(false);
            await CopyCollateralAsync(openRoadProfile.LibertyPath, libertyPath, openRoadProfile.LibertySha256, cancellationToken).ConfigureAwait(false);
            await CopyCollateralAsync(openRoadProfile.TechnologyLefPath, technologyLefPath, openRoadProfile.TechnologyLefSha256, cancellationToken).ConfigureAwait(false);
            await CopyCollateralAsync(openRoadProfile.CellLefPath, cellLefPath, openRoadProfile.CellLefSha256, cancellationToken).ConfigureAwait(false);
            await StageInputAsync(sdcPath, Encoding.UTF8.GetBytes(ExperimentalSdc), cancellationToken).ConfigureAwait(false);
            if (activityVcd is ReadOnlyMemory<byte> activity)
            {
                if (activity.Length is < 1 or > 128 * 1024 || expectedActivityVcdSha256 is null ||
                    !Convert.ToHexString(SHA256.HashData(activity.Span)).Equals(expectedActivityVcdSha256,
                        StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Activity VCD is missing, oversized, or differs from its expected SHA-256.");
                activityPath = Path.Combine(inputRoot, "activity.vcd");
                await StageInputAsync(activityPath, activity.ToArray(), cancellationToken).ConfigureAwait(false);
            }
            string scriptPath = Path.Combine(inputRoot, "place-probe.tcl");
            string openRoadScript = CreateOpenRoadScript(topName, activityPath is not null);
            await StageInputAsync(scriptPath, Encoding.UTF8.GetBytes(openRoadScript), cancellationToken).ConfigureAwait(false);
            string abcWrapperPath = Path.Combine(inputRoot, "yosys-abc-wrapper");
            const string abcWrapper = "#!/bin/sh\nexec /runtime/yosys/usr/lib/x86_64-linux-gnu/ld-linux-x86-64.so.2 --library-path /runtime/yosys/usr/lib/x86_64-linux-gnu /runtime/yosys/usr/lib/x86_64-linux-gnu/yosys-abc \"$@\"\n";
            await StageInputAsync(abcWrapperPath, Encoding.UTF8.GetBytes(abcWrapper), cancellationToken).ConfigureAwait(false);
            string[] files = activityPath is null
                ? [rtlPath, libertyPath, technologyLefPath, cellLefPath, sdcPath, scriptPath, abcWrapperPath]
                : [rtlPath, libertyPath, technologyLefPath, cellLefPath, sdcPath, scriptPath, abcWrapperPath, activityPath];
            foreach (string path in files) SafeToolPaths.CheckComponentsNoLinks(path, directory: false);
            await using FileStream rtlLease = OpenReadLease(rtlPath);
            if (rtlLease.Length != sourceBytes.Length ||
                !CryptographicOperations.FixedTimeEquals(await SHA256.HashDataAsync(rtlLease, cancellationToken), sourceHash))
                throw new InvalidDataException("STALE: staged OpenROAD RTL changed before guest execution.");
            await using FileStream libLease = OpenReadLease(libertyPath);
            await using FileStream techLease = OpenReadLease(technologyLefPath);
            await using FileStream cellLease = OpenReadLease(cellLefPath);
            await using FileStream sdcLease = OpenReadLease(sdcPath);
            await using FileStream scriptLease = OpenReadLease(scriptPath);
            await using FileStream abcWrapperLease = OpenReadLease(abcWrapperPath);
            if (libLease.Length is < 1 or > MaximumCollateralBytes ||
                techLease.Length is < 1 or > MaximumCollateralBytes ||
                cellLease.Length is < 1 or > MaximumCollateralBytes ||
                sdcLease.Length is < 1 or > MaximumExecutionRecipeInputBytes ||
                scriptLease.Length is < 1 or > MaximumOutputArtifactBytes ||
                abcWrapperLease.Length is < 1 or > MaximumExecutionRecipeInputBytes)
                throw new InvalidDataException("Staged OpenROAD inputs exceed their execution bounds.");
            if (!CryptographicOperations.FixedTimeEquals(await SHA256.HashDataAsync(libLease, cancellationToken), Convert.FromHexString(openRoadProfile.LibertySha256)) ||
                !CryptographicOperations.FixedTimeEquals(await SHA256.HashDataAsync(techLease, cancellationToken), Convert.FromHexString(openRoadProfile.TechnologyLefSha256)) ||
                !CryptographicOperations.FixedTimeEquals(await SHA256.HashDataAsync(cellLease, cancellationToken), Convert.FromHexString(openRoadProfile.CellLefSha256)) ||
                !CryptographicOperations.FixedTimeEquals(await SHA256.HashDataAsync(sdcLease, cancellationToken), SHA256.HashData(Encoding.UTF8.GetBytes(ExperimentalSdc))) ||
                !CryptographicOperations.FixedTimeEquals(await SHA256.HashDataAsync(scriptLease, cancellationToken), SHA256.HashData(Encoding.UTF8.GetBytes(openRoadScript))) ||
                !CryptographicOperations.FixedTimeEquals(await SHA256.HashDataAsync(abcWrapperLease, cancellationToken), SHA256.HashData(Encoding.UTF8.GetBytes(abcWrapper))))
                throw new InvalidDataException("STALE: staged OpenROAD collateral changed before guest execution.");
            await using FileStream? activityLease = activityPath is null ? null : OpenReadLease(activityPath);
            if (activityLease is not null)
            {
                if (activityLease.Length is < 1 or > 128 * 1024 ||
                    !CryptographicOperations.FixedTimeEquals(await SHA256.HashDataAsync(activityLease, cancellationToken),
                        Convert.FromHexString(expectedActivityVcdSha256!)))
                    throw new InvalidDataException("STALE: staged OpenROAD activity VCD differs from the accepted trace.");
            }

            string stageWsl = ToWslPath(stageRoot);
            string yosysWsl = stageWsl + "/runtime/yosys";
            string openRoadWsl = stageWsl + "/runtime/openroad";
            string inputWsl = stageWsl + "/input";
            string yosysLib = "/runtime/yosys/usr/lib/x86_64-linux-gnu";
            string openRoadLib = "/runtime/openroad/opt/or-tools/lib:/runtime/openroad/usr/lib/x86_64-linux-gnu:/runtime/openroad/lib/x86_64-linux-gnu";
            string yosysLoader = yosysWsl + "/usr/lib/x86_64-linux-gnu/ld-linux-x86-64.so.2";
            string openRoadLoader = openRoadWsl + "/lib64/ld-linux-x86-64.so.2";
            const string yosysLoaderSandbox = "/runtime/yosys/usr/lib/x86_64-linux-gnu/ld-linux-x86-64.so.2";
            const string openRoadLoaderSandbox = "/runtime/openroad/lib64/ld-linux-x86-64.so.2";
            string abcWrapperWsl = inputWsl + "/yosys-abc-wrapper";
            string bubblewrap = openRoadWsl + "/usr/bin/bwrap";
            string[] sandbox =
            [
                "--unshare-all", "--as-pid-1", "--die-with-parent", "--cap-drop", "ALL",
                "--proc", "/proc", "--dev", "/dev",
                "--size", MaximumGuestTmpfsBytes.ToString(System.Globalization.CultureInfo.InvariantCulture),
                "--tmpfs", "/tmp", "--chmod", "1777", "/tmp",
                "--size", MaximumGuestTmpfsBytes.ToString(System.Globalization.CultureInfo.InvariantCulture),
                "--tmpfs", "/output", "--chmod", "1777", "/output",
                "--ro-bind", stageWsl + "/runtime", "/runtime",
                "--dir", "/input",
                .. files.SelectMany(path => new[] { "--ro-bind", inputWsl + "/" + Path.GetFileName(path),
                    "/input/" + Path.GetFileName(path) }),
                "--chmod", "0555", "/input", "--chdir", "/input",
                "--dir", "/lib64", "--ro-bind", openRoadLoader, Loader,
                "--ro-bind", abcWrapperWsl, "/lib64/yosys-abc",
                "--dir", "/bin", "--ro-bind", openRoadWsl + "/usr/bin/dash", "/bin/sh",
                "--dir", "/usr", "--dir", "/usr/share", "--dir", "/usr/lib",
                "--ro-bind", yosysWsl + "/usr/share/yosys", "/usr/share/yosys",
                "--ro-bind", openRoadWsl + "/usr/lib/tcltk", "/usr/lib/tcltk",
                "--ro-bind", openRoadWsl + "/usr/share/tcltk", "/usr/share/tcltk",
                "--setenv", "HOME", "/tmp", "--setenv", "TMPDIR", "/tmp",
                "--setenv", "TCL_LIBRARY", "/usr/share/tcltk/tcl8.6",
                "--setenv", "TCLLIBPATH", "/usr/lib/tcltk/x86_64-linux-gnu/tclreadline2.3.8",
                "--setenv", "CW_OPENROAD_INPUT", "/input", "--setenv", "CW_OPENROAD_OUTPUT", "/output",
                "--setenv", "LD_LIBRARY_PATH", openRoadLib,
                "--uid", "65534", "--gid", "65534"
            ];
            string yosysScript = "read_verilog -sv /input/candidate.sv; hierarchy -check -top " + topName +
                "; synth -top " + topName + " -noabc; dfflibmap -liberty /input/sky130.lib; abc -liberty /input/sky130.lib; clean; " +
                "tee -q -o /output/statistics.json stat -top " + topName + " -liberty /input/sky130.lib -json; " +
                "write_verilog -noattr -noexpr /output/mapped.v";
            string openRoadCommand = yosysLoaderSandbox + " --library-path " + yosysLib +
                " /runtime/yosys/usr/bin/prlimit --nproc=64 -- " + openRoadLoaderSandbox + " --library-path " +
                openRoadLib + " /runtime/openroad/usr/bin/openroad -no_init -no_splash -exit -threads 1 ";
            string command = "test -w /tmp && test -w /output || { printf 'CW_TMPFS_WRITE_REFUSED\\n'; exit 125; }; " +
                "printf 'x' > /tmp/cw-openroad-write-probe || { printf 'CW_TMPFS_CREATE_REFUSED\\n'; exit 125; }; " +
                "printf 'CW_TMPFS_WRITABLE\\n'; ulimit -v 3670016; ulimit -t 170; ulimit -f 524288; " +
                yosysLoaderSandbox + " --library-path " + yosysLib + " /runtime/yosys/usr/bin/prlimit --nproc=64 -- " + yosysLoaderSandbox + " --library-path " + yosysLib +
                " /runtime/yosys/usr/bin/yosys -Q -T -p '" + yosysScript + "' && " +
                "CW_READ_METRICS_ONLY=0 " + openRoadCommand + "-metrics /output/metrics.json /input/place-probe.tcl && " +
                "CW_READ_METRICS_ONLY=1 " + openRoadCommand + "/input/place-probe.tcl || exit $?; " +
                // Emit frames after both tool processes have exited so their logs cannot enter the payload.
                "for frame in " + NetlistFrame + " " + StatisticsFrame + " " + TimingFrame + " " + MetricsFrame + "; do " +
                "IFS= read -r payload < \"/output/$frame.b64\" || exit 1; " +
                "printf '\\n%s_BEGIN\\n%s\\n%s_END\\n' \"$frame\" \"$payload\" \"$frame\" || exit 1; done; " +
                "printf '\\nCW_OPENROAD_ROUTING_BEGIN\\n'; while IFS= read -r line || [ -n \"$line\" ]; do printf '%s\\n' \"$line\"; done < /output/congestion.rpt; " +
                "printf '\\nCW_OPENROAD_ROUTING_DRC_BEGIN\\n'; while IFS= read -r line || [ -n \"$line\" ]; do printf '%s\\n' \"$line\"; done < /output/drc.rpt; " +
                "printf '\\nCW_OPENROAD_ROUTING_COVERAGE_BEGIN\\n'; while IFS= read -r line || [ -n \"$line\" ]; do printf '%s\\n' \"$line\"; done < /output/coverage.csv; " +
                "printf '\\nCW_OPENROAD_ROUTING_WIRELENGTH_BEGIN\\n'; while IFS= read -r line || [ -n \"$line\" ]; do printf '%s\\n' \"$line\"; done < /output/wirelength.rpt; " +
                "printf '\\nCW_OPENROAD_ROUTED_DEF_BEGIN\\n'; while IFS= read -r line || [ -n \"$line\" ]; do printf '%s\\n' \"$line\"; done < /output/placed.def; printf '\\nCW_OPENROAD_ROUTED_DEF_END\\n'" +
                (activityPath is null ? "" :
                    "; printf '\\nCW_OPENROAD_ACTIVITY_BEGIN\\n'; while IFS= read -r line || [ -n \"$line\" ]; do printf '%s\\n' \"$line\"; done < /output/activity.rpt" +
                    "; printf '\\nCW_OPENROAD_POWER_BEGIN\\n'; while IFS= read -r line || [ -n \"$line\" ]; do printf '%s\\n' \"$line\"; done < /output/power.rpt");
            ToolProcessResult process = await InvokeAsync(openRoadProfile.Distribution, stageRoot, yosysWsl,
                yosysLoader, yosysLib, openRoadLoader, openRoadLib, bubblewrap, sandbox, command, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            if (process.OutputTruncated) return new(ToolRunStatus.OutputLimitExceeded,
                "Yosys/OpenROAD output exceeded the bounded capture limit.", artifactId, top, Convert.ToHexString(sourceHash));
            if (process.ExitCode != 0)
            {
                string stderr = Encoding.UTF8.GetString(process.StandardError).Trim();
                string openRoadErrors = string.Join(" | ", process.StdoutText.Split('\n')
                    .Where(line => line.Contains("[ERROR", StringComparison.OrdinalIgnoreCase) ||
                        line.Contains("Error:", StringComparison.OrdinalIgnoreCase) ||
                        line.Contains("cannot", StringComparison.OrdinalIgnoreCase))
                    .TakeLast(4)).Trim();
                string guestError = string.Join(" | ", new[] { stderr, openRoadErrors }
                    .Where(part => part.Length != 0));
                if (guestError.Length > 384) guestError = guestError[^384..];
                return new(ToolRunStatus.Blocked,
                    "Pinned Yosys-to-OpenROAD placement experiment failed inside the isolated guest (exit=" +
                    process.ExitCode.ToString(System.Globalization.CultureInfo.InvariantCulture) +
                    (guestError.Length == 0 ? ")." : ", stderr=" + guestError + ")."), artifactId, top,
                    Convert.ToHexString(sourceHash));
            }
            string output = process.StdoutText.Replace("\r\n", "\n", StringComparison.Ordinal);
            int frameEnd = 0;
            byte[] netlistBytes = ReadGuestArtifact(output, NetlistFrame, ref frameEnd, out int placementLogEnd);
            byte[] statisticsBytes = ReadGuestArtifact(output, StatisticsFrame, ref frameEnd, out _);
            byte[] timingReportBytes = ReadGuestArtifact(output, TimingFrame, ref frameEnd, out _);
            byte[] metricsBytes = ReadGuestArtifact(output, MetricsFrame, ref frameEnd, out _);
            int routingStart = output.IndexOf(RoutingMarker, frameEnd, StringComparison.Ordinal);
            int routingDrcStart = routingStart < 0 ? -1 : output.IndexOf(RoutingDrcMarker, routingStart + RoutingMarker.Length, StringComparison.Ordinal);
            int routingCoverageStart = routingDrcStart < 0 ? -1 : output.IndexOf(RoutingCoverageMarker, routingDrcStart + RoutingDrcMarker.Length, StringComparison.Ordinal);
            int routingWireLengthStart = routingCoverageStart < 0 ? -1 : output.IndexOf(RoutingWireLengthMarker, routingCoverageStart + RoutingCoverageMarker.Length, StringComparison.Ordinal);
            int routingDefStart = routingWireLengthStart < 0 ? -1 : output.IndexOf(RoutingDefMarker, routingWireLengthStart + RoutingWireLengthMarker.Length, StringComparison.Ordinal);
            int routingDefEnd = routingDefStart < 0 ? -1 : output.IndexOf(RoutingDefEndMarker, routingDefStart + RoutingDefMarker.Length, StringComparison.Ordinal);
            int activityStart = activityPath is null || routingDefEnd < 0 ? -1 :
                output.IndexOf(ActivityMarker, routingDefEnd + RoutingDefEndMarker.Length, StringComparison.Ordinal);
            int powerStart = activityStart < 0 ? -1 : output.IndexOf(PowerMarker, activityStart + ActivityMarker.Length, StringComparison.Ordinal);
            if (routingStart < 0 || routingDrcStart < 0 || routingCoverageStart < 0 || routingWireLengthStart < 0 || routingDefStart < 0 || routingDefEnd <= routingDefStart ||
                (activityPath is not null && (activityStart < 0 || powerStart < 0)))
                throw new InvalidDataException("Isolated Yosys/OpenROAD report markers are missing.");
            UTF8Encoding strictUtf8 = new UTF8Encoding(false, true);
            string mapped = strictUtf8.GetString(netlistBytes);
            string stats = strictUtf8.GetString(statisticsBytes);
            string timingReport = strictUtf8.GetString(timingReportBytes);
            string metrics = strictUtf8.GetString(metricsBytes);
            string routingReport = output[(routingStart + RoutingMarker.Length)..routingDrcStart].Trim();
            string routingDrcReport = output[(routingDrcStart + RoutingDrcMarker.Length)..routingCoverageStart].Trim();
            string routingCoverage = output[(routingCoverageStart + RoutingCoverageMarker.Length)..routingWireLengthStart].Trim();
            string routingDef = output[(routingDefStart + RoutingDefMarker.Length)..routingDefEnd].Trim();
            string? activityReport = activityStart < 0 ? null : output[(activityStart + ActivityMarker.Length)..powerStart].Trim();
            string? powerReport = powerStart < 0 ? null : output[(powerStart + PowerMarker.Length)..].Trim();
            if (Encoding.UTF8.GetByteCount(routingDef) is < 1 or > MaximumRoutingDefBytes ||
                !routingDef.StartsWith("VERSION", StringComparison.Ordinal) || !routingDef.Contains("END DESIGN", StringComparison.Ordinal))
                throw new InvalidDataException("OpenROAD experiment outputs are missing or exceed their limit.");
            ValidateMappedNetlist(mapped, topName);
            (double cellArea, int cellCount) = ValidateYosysStatistics(stats, topName);
            double utilization = ValidateMetrics(metricsBytes);
            (string routingWireLength, long routingDrcErrors) = ValidateRoutingMetrics(metricsBytes);
            string routingDrcMetricSummary = "OpenROAD pinned metrics route__drc_errors=" +
                routingDrcErrors.ToString(System.Globalization.CultureInfo.InvariantCulture) +
                "; raw detailed-router DRC report was empty (0 bytes). This is not independent DRC/signoff.";
            foreach (string routeOutput in new[] { routingReport, routingDrcReport, routingCoverage, routingWireLength })
                if (Encoding.UTF8.GetByteCount(routeOutput) > MaximumOutputArtifactBytes)
                    throw new InvalidDataException("OpenROAD routing report exceeds its per-artifact limit.");
            (double worstPathSlackNs, string startpoint, string endpoint) = ValidateTimingReport(timingReport.Trim());
            int? directVcdAnnotatedPinCount = null;
            int? unannotatedCellPinCount = null;
            if (activityPath is not null)
            {
                static int CountAnnotatedPortBits(string report, string port) =>
                    Regex.Matches(report, @"(?m)^\s*vcd " + Regex.Escape(port) + @"\[[0-9]+\]\s*$",
                        RegexOptions.CultureInvariant).Count;
                int op1Bits = CountAnnotatedPortBits(activityReport ?? "", "op1");
                int op2Bits = CountAnnotatedPortBits(activityReport ?? "", "op2");
                int resultBits = CountAnnotatedPortBits(activityReport ?? "", "result");
                Match summary = Regex.Match(activityReport ?? "", @"(?m)^vcd\s+([0-9]+)\s*$.*?^unannotated\s+([0-9]+)\s*$",
                    RegexOptions.CultureInvariant | RegexOptions.Singleline);
                if (op1Bits != 64 || op2Bits != 64 || resultBits != 64 || !summary.Success ||
                    summary.Groups[1].Value != "192" || !int.TryParse(summary.Groups[2].Value, out int unannotatedPins) ||
                    unannotatedPins < 1 || string.IsNullOrWhiteSpace(powerReport) ||
                    !powerReport.Contains("Total", StringComparison.OrdinalIgnoreCase) ||
                    !powerReport.Contains("Watts", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("OpenSTA did not annotate all 192 Core port bits and produce a power report in watts.");
                directVcdAnnotatedPinCount = op1Bits + op2Bits + resultBits;
                unannotatedCellPinCount = unannotatedPins;
            }
            (int placedCells, int placementFailures, double reportedCoreArea) = ValidatePlacementLog(output[..placementLogEnd] + process.StderrText);
            if (placedCells != cellCount || placementFailures != 0)
                throw new InvalidDataException("OpenROAD placement counts/core area do not match the mapped netlist and metrics.");
            double coreArea = reportedCoreArea;
            string netlistSha = Convert.ToHexString(SHA256.HashData(netlistBytes));
            string metricsSha = Convert.ToHexString(SHA256.HashData(metricsBytes));
            int tapCellCount = Regex.Matches(routingDef,
                @"(?m)^\s*-\s+\S+\s+" + Regex.Escape(TapCellMaster) + @"(?:\s|$)",
                RegexOptions.CultureInvariant).Count;
            if (tapCellCount == 0)
                throw new InvalidDataException("OpenROAD route DEF did not retain the configured SKY130 tapcells.");
            string[] fillerMasters = WellContinuityFillerMasters.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            int wellContinuityFillerCellCount = fillerMasters.Sum(master => Regex.Matches(routingDef,
                @"(?m)^\s*-\s+\S+\s+" + Regex.Escape(master) + @"(?:\s|$)",
                RegexOptions.CultureInvariant).Count);
            if (wellContinuityFillerCellCount == 0)
                throw new InvalidDataException("OpenROAD route DEF did not retain the SKY130 well-continuity filler cells.");
            Match specialNets = Regex.Match(routingDef,
                @"(?ms)^SPECIALNETS\s+(?<count>[0-9]+)\s*;(?<body>.*?)^END SPECIALNETS\s*$",
                RegexOptions.CultureInvariant);
            if (!specialNets.Success || specialNets.Groups["count"].Value != "2" ||
                !Regex.IsMatch(specialNets.Groups["body"].Value, @"(?m)^\s*-\s+VDD\b", RegexOptions.CultureInvariant) ||
                !Regex.IsMatch(specialNets.Groups["body"].Value, @"(?m)^\s*-\s+VSS\b", RegexOptions.CultureInvariant))
                throw new InvalidDataException("OpenROAD route DEF did not retain the experimental VDD/VSS power-grid nets.");
            string specialNetBody = specialNets.Groups["body"].Value;
            int explicitTapInstancePinReferences = Regex.Matches(specialNetBody,
                @"\(\s*TAP_\S+\s+VPWR\s*\)", RegexOptions.CultureInvariant).Count;
            explicitTapInstancePinReferences += Regex.Matches(specialNetBody,
                @"\(\s*TAP_\S+\s+VGND\s*\)", RegexOptions.CultureInvariant).Count;
            Match vddSpecialNet = Regex.Match(specialNetBody,
                @"(?ms)^\s*-\s+VDD\b(?<body>.*?)(?=^\s*-\s+|\z)", RegexOptions.CultureInvariant);
            Match vssSpecialNet = Regex.Match(specialNetBody,
                @"(?ms)^\s*-\s+VSS\b(?<body>.*?)(?=^\s*-\s+|\z)", RegexOptions.CultureInvariant);
            int wildcardPowerMappings = vddSpecialNet.Success
                ? Regex.Matches(vddSpecialNet.Groups["body"].Value,
                    @"\(\s*\*\s+VPWR\s*\)", RegexOptions.CultureInvariant).Count : 0;
            int wildcardGroundMappings = vssSpecialNet.Success
                ? Regex.Matches(vssSpecialNet.Groups["body"].Value,
                    @"\(\s*\*\s+VGND\s*\)", RegexOptions.CultureInvariant).Count : 0;
            int wildcardTapPinMappings = wildcardPowerMappings + wildcardGroundMappings;
            if (wildcardPowerMappings != 1 || wildcardGroundMappings != 1)
                throw new InvalidDataException("OpenROAD DEF does not preserve the VDD/*/VPWR and VSS/*/VGND special-net wildcard mappings required by the SKY130 tap supply pins.");
            Match tapDbConnections = Regex.Match(output,
                @"(?m)^CW_TAP_INTERNAL_PG=(?<count>[0-9]+)$", RegexOptions.CultureInvariant);
            if (!tapDbConnections.Success || !int.TryParse(tapDbConnections.Groups["count"].Value, out int tapDbConnectionCount) ||
                tapDbConnectionCount != tapCellCount)
                throw new InvalidDataException("OpenROAD did not verify VDD/VSS net assignment for every WELLTAP database pin.");
            if (Regex.IsMatch(output + "\n" + process.StderrText,
                    @"\[WARNING PDN-0189\].*Supply pin TAP_", RegexOptions.CultureInvariant))
                throw new InvalidDataException("OpenROAD PDN generator reports an unconnected WELLTAP supply pin.");
            int pdnStripeSegmentCount = Regex.Matches(specialNets.Groups["body"].Value,
                @"\bSHAPE\s+STRIPE\b", RegexOptions.CultureInvariant).Count;
            if (pdnStripeSegmentCount == 0)
                throw new InvalidDataException("OpenROAD route DEF did not retain experimental PDN stripe geometry.");
            byte[] timingConstraintsBytes = await ReadPinnedLeaseAsync(sdcLease,
                Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(ExperimentalSdc))),
                cancellationToken, MaximumExecutionRecipeInputBytes).ConfigureAwait(false);
            byte[] activityBytes = activityLease is null ? [] :
                await ReadPinnedLeaseAsync(activityLease, expectedActivityVcdSha256!, cancellationToken,
                    128 * 1024).ConfigureAwait(false);
            string physicalRecipeSha = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(openRoadScript)));
            OpenRoadWslPhysicalResult result = new OpenRoadWslPhysicalResult(ToolRunStatus.CompletedUnqualified,
                "SKY130 HD ROUTING EXPERIMENT · sample-only virtual-clock STA smoke (10 ns period, 1 ns input/output delay, 0.10 ns input transition, 0.005 pF output load) · arbitrary 100×100 µm test die and 5 µm core margin · 25% placement target density · met1-met5 global + detailed route, max 10 detailed-route iterations; congestion/DRC are diagnostics, no target acceptance/PEX/signoff · lineage Unmapped · " +
                WslCgroupProcessRunner.BoundaryDescription,
                artifactId, topName, Convert.ToHexString(sourceHash), netlistSha,
                yosys.FileSha256["usr/bin/yosys"], yosys.IdentitySha256,
                openRoadProfile.ExpectedVersion, openRoad.Files["usr/bin/openroad"].Sha256,
                openRoadProfile.IdentitySha256, openRoadProfile.LibertySha256,
                openRoadProfile.TechnologyLefSha256, openRoadProfile.CellLefSha256,
                metricsSha, metrics, cellArea, coreArea, utilization, cellCount, placedCells, placementFailures,
                Convert.ToHexString(SHA256.HashData(timingConstraintsBytes)),
                Convert.ToHexString(SHA256.HashData(timingReportBytes)), timingReport,
                worstPathSlackNs, startpoint, endpoint, expectedActivityVcdSha256, activityReport, powerReport,
                directVcdAnnotatedPinCount, unannotatedCellPinCount,
                RoutingReport: routingReport, RoutingReportSha256: Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(routingReport))),
                RoutingDrcReport: routingDrcReport, RoutingDrcReportSha256: Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(routingDrcReport))),
                RoutingDrcMetricSummary: routingDrcMetricSummary,
                RoutingDrcMetricSummarySha256: Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(routingDrcMetricSummary))),
                RoutingGuideCoverage: routingCoverage, RoutingGuideCoverageSha256: Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(routingCoverage))),
                RoutingWireLengthReport: routingWireLength, RoutingWireLengthReportSha256: Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(routingWireLength))),
                RoutingDefText: routingDef, RoutingDefSha256: Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(routingDef))),
                TapCellCount: tapCellCount, TapCellMaster: TapCellMaster,
                TapCellDistanceMicrons: TapCellDistanceMicrons, PhysicalRecipeSha256: physicalRecipeSha,
                WellContinuityFillerCellCount: wellContinuityFillerCellCount,
                WellContinuityFillerCellMasters: WellContinuityFillerMasters,
                PdnSpecialNetCount: 2, PdnStripeSegmentCount: pdnStripeSegmentCount,
                TapCellPowerGroundConnectionCount: tapDbConnectionCount,
                TapCellSpecialNetDefReferenceCount: explicitTapInstancePinReferences,
                TapCellSpecialNetDefWildcardMappingCount: wildcardTapPinMappings)
            {
                ActivityVcdBytes = activityBytes,
                GuestDistribution = openRoadProfile.Distribution,
                OpenRoadLockSha256 = openRoad.Profile.LockFileSha256,
                YosysStatisticsJson = stats,
                YosysStatisticsSha256 = Convert.ToHexString(SHA256.HashData(statisticsBytes))
            };
            byte[] libertyBytes = await ReadPinnedLeaseAsync(libLease, openRoadProfile.LibertySha256, cancellationToken).ConfigureAwait(false);
            byte[] technologyLefBytes = await ReadPinnedLeaseAsync(techLease, openRoadProfile.TechnologyLefSha256, cancellationToken).ConfigureAwait(false);
            byte[] cellLefBytes = await ReadPinnedLeaseAsync(cellLease, openRoadProfile.CellLefSha256, cancellationToken).ConfigureAwait(false);
            byte[] sourceRtlBytes = await ReadPinnedLeaseAsync(rtlLease, Convert.ToHexString(sourceHash), cancellationToken,
                MaximumInputBytes).ConfigureAwait(false);
            byte[] openRoadRecipeBytes = await ReadPinnedLeaseAsync(scriptLease,
                Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(openRoadScript))), cancellationToken,
                MaximumOutputArtifactBytes).ConfigureAwait(false);
            byte[] yosysScriptBytes = Encoding.UTF8.GetBytes(yosysScript);
            byte[] abcWrapperBytes = await ReadPinnedLeaseAsync(abcWrapperLease,
                Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(abcWrapper))), cancellationToken,
                MaximumExecutionRecipeInputBytes).ConfigureAwait(false);
            if (yosysScriptBytes.Length is < 1 or > MaximumExecutionRecipeInputBytes)
                throw new InvalidDataException("Yosys mapping recipe exceeds its byte limit.");
            byte[] provenance = EncodeRunProvenance(result);
            string provenanceSha256 = Convert.ToHexStringLower(SHA256.HashData(provenance));
            string yosysScriptSha256 = Convert.ToHexStringLower(SHA256.HashData(yosysScriptBytes));
            string abcWrapperSha256 = Convert.ToHexStringLower(SHA256.HashData(abcWrapperBytes));
            byte[] executionRecipe = new OpenRoadExecutionRecipeV1(provenanceSha256,
                yosysScriptSha256, abcWrapperSha256).Encode();
            RamTargetEvidenceV1? evidence = ramCandidate is null ? null : RamTargetEvidenceV1.Bind(ramCandidate, provenance, provenanceSha256);
            RamTargetObservationV1? observation = evidence is not null && candidatePin is not null
                ? RamTargetObservationV1.Bind(evidence, candidatePin, cellArea, utilization, cellCount, worstPathSlackNs)
                : null;
            cancellationToken.ThrowIfCancellationRequested();
            return result with { MappedNetlistBytes = netlistBytes, TimingConstraintsBytes = timingConstraintsBytes,
                LibertyBytes = libertyBytes, TechnologyLefBytes = technologyLefBytes, CellLefBytes = cellLefBytes,
                SourceRtlBytes = sourceRtlBytes, OpenRoadRecipeBytes = openRoadRecipeBytes,
                YosysScriptBytes = yosysScriptBytes, AbcWrapperBytes = abcWrapperBytes,
                ExecutionRecipeBytes = executionRecipe, ExecutionRecipeSha256 = Convert.ToHexStringLower(SHA256.HashData(executionRecipe)),
                OpenRoadRuntimeLockBytes = openRoad.LockBytes,
                YosysRuntimeInventoryBytes = YosysWslRuntimeSnapshot.EncodeInventory(yosys.FileSha256),
                RunProvenanceBytes = provenance,
                RamTargetEvidence = evidence,
                RamTargetObservation = observation,
                RunProvenanceSha256 = provenanceSha256 };
        }
        catch (Exception ex) when (ex is WslCleanupUnconfirmedException or ToolCleanupUnconfirmedException)
        {
            processCleanupConfirmed = false;
            return new(ToolRunStatus.CleanupUnconfirmed, "OpenROAD process cleanup could not be confirmed.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        { return new(ToolRunStatus.Cancelled, "OpenROAD experiment cancelled."); }
        catch (TimeoutException)
        { return new(ToolRunStatus.Blocked, "OpenROAD experiment exceeded its 180-second host wall limit."); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or
            ArgumentException or BadImageFormatException or NotSupportedException or InvalidOperationException or
            System.Security.SecurityException or CryptographicException or System.ComponentModel.Win32Exception or
            JsonException or KeyNotFoundException or FormatException or OverflowException)
        {
            string reason = ex is InvalidDataException or InvalidOperationException or IOException
                ? ": " + ex.Message[..Math.Min(ex.Message.Length, 512)] : "";
            return new(ToolRunStatus.Blocked, "Pinned WSL OpenROAD action refused (" + ex.GetType().Name + reason + ").");
        }
        finally
        {
            await PrivateWindowsToolStage.ReleaseStageAsync(stageRoot, processCleanupConfirmed,
                runtimeLeases).ConfigureAwait(false);
        }
    }

    private async Task<ToolProcessResult> InvokeAsync(string distribution, string stageRoot,
        string runtimeRootWsl, string loaderWsl, string libraryWsl, string guestLoaderWsl, string guestLibraryWsl, string bubblewrapWsl,
        IReadOnlyList<string> sandbox, string command, CancellationToken token)
    {
        string systemRoot = Environment.GetEnvironmentVariable("SystemRoot") ?? throw new InvalidOperationException("Windows system root is unavailable.");
        string wslExe = Path.Combine(systemRoot, "System32", "wsl.exe");
        SafeToolPaths.CheckComponentsNoLinks(wslExe, directory: false);
        Dictionary<string, string> environment = new(StringComparer.OrdinalIgnoreCase)
        { ["SystemRoot"] = systemRoot, ["WINDIR"] = systemRoot, ["PATH"] = Path.Combine(systemRoot, "System32") };
        if (_enforceGuestCgroup)
        {
            string[] guestArgs = [guestLoaderWsl, "--library-path", guestLibraryWsl, bubblewrapWsl, .. sandbox,
                "/runtime/openroad/lib64/ld-linux-x86-64.so.2",
                "--library-path", "/runtime/openroad/opt/or-tools/lib:/runtime/openroad/usr/lib/x86_64-linux-gnu:/runtime/openroad/lib/x86_64-linux-gnu",
                "/bin/sh", "-c", command];
            return await WslCgroupProcessRunner.RunAsync(_processRunner, wslExe, distribution,
                runtimeRootWsl, loaderWsl, libraryWsl,
                bubblewrapWsl[..bubblewrapWsl.LastIndexOf('/')]+ "/dash", guestArgs,
                stageRoot, environment, MaximumCapturedBytes, WallBudget, token,
                shellLoaderWsl: guestLoaderWsl, shellLibraryWsl: guestLibraryWsl).ConfigureAwait(false);
        }
        List<string> args = ["-d", distribution, "--user", "nobody", "--exec", guestLoaderWsl,
            "--library-path", guestLibraryWsl, bubblewrapWsl, .. sandbox,
            "/runtime/openroad/lib64/ld-linux-x86-64.so.2",
            "--library-path", "/runtime/openroad/opt/or-tools/lib:/runtime/openroad/usr/lib/x86_64-linux-gnu:/runtime/openroad/lib/x86_64-linux-gnu",
            "/bin/sh", "-c", command];
        ToolLaunchSpec launch = new(wslExe, stageRoot, args, environment, MaximumCapturedBytes, "", 0);
        using CancellationTokenSource timeout = new(WallBudget);
        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(token, timeout.Token);
        try { ToolProcessResult result = await _processRunner.RunAsync(launch, linked.Token).ConfigureAwait(false); token.ThrowIfCancellationRequested(); return result; }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested && !token.IsCancellationRequested) { throw new TimeoutException(); }
    }

    private static string CreateOpenRoadScript(string top, bool includeActivity) =>
        "proc cw_read_artifact {path} {\n" +
        "  set file [open $path rb]\n" +
        "  set bytes [read $file " + (MaximumOutputArtifactBytes + 1).ToString(CultureInfo.InvariantCulture) + "]\n" +
        "  close $file\n" +
        "  if {[string length $bytes] < 1 || [string length $bytes] > " +
        MaximumOutputArtifactBytes.ToString(CultureInfo.InvariantCulture) + "} { error {Guest artifact exceeds its byte limit} }\n" +
        "  return $bytes\n}\n" +
        "proc cw_emit_artifact {frame bytes} {\n" +
        "  set file [open /output/${frame}.b64 wb]\n" +
        "  chan puts $file [binary encode base64 $bytes]\n" +
        "  close $file\n}\n" +
        // The first process closes the metrics file at exit. The second runs
        // only this byte transfer inside the same guest and pinned runtime.
        "if {[info exists ::env(CW_READ_METRICS_ONLY)] && $::env(CW_READ_METRICS_ONLY) eq \"1\"} {\n" +
        "  cw_emit_artifact " + MetricsFrame + " [cw_read_artifact /output/metrics.json]\n" +
        "  flush stdout\n} else {\n" +
        "read_lef /input/technology.lef\nread_lef /input/cells.lef\nread_liberty /input/sky130.lib\n" +
        "set cw_netlist_bytes [cw_read_artifact /output/mapped.v]\n" +
        "read_verilog /output/mapped.v\nlink_design " + top + "\n" +
        // SKY130HD global power/ground pin aliases from the pinned ORFS platform recipe.
        "add_global_connection -net {VDD} -inst_pattern {.*} -pin_pattern {^VDD$} -power\n" +
        "add_global_connection -net {VDD} -inst_pattern {.*} -pin_pattern {^VDDPE$}\n" +
        "add_global_connection -net {VDD} -inst_pattern {.*} -pin_pattern {^VDDCE$}\n" +
        "add_global_connection -net {VDD} -inst_pattern {.*} -pin_pattern {VPWR}\n" +
        "add_global_connection -net {VDD} -inst_pattern {.*} -pin_pattern {VPB}\n" +
        "add_global_connection -net {VSS} -inst_pattern {.*} -pin_pattern {^VSS$} -ground\n" +
        "add_global_connection -net {VSS} -inst_pattern {.*} -pin_pattern {^VSSE$}\n" +
        "add_global_connection -net {VSS} -inst_pattern {.*} -pin_pattern {VGND}\n" +
        "add_global_connection -net {VSS} -inst_pattern {.*} -pin_pattern {VNB}\n" +
        "global_connect\n" +
        "read_sdc /input/experiment.sdc\n" +
        "initialize_floorplan -die_area {0 0 100 100} -core_area {5 5 95 95} -site unithd\n" +
        // Match the pinned ORFS sky130hd flow's tapcell step (TAPCELL_TCL at commit
        // 7aee0ab06c2d77b794ed8ae8f21883af676ce8d0) before placement and routing.
        "tapcell -distance " + TapCellDistanceMicrons.ToString(CultureInfo.InvariantCulture) +
        " -tapcell_master " + TapCellMaster + "\n" +
        "make_tracks li1\nmake_tracks met1\nmake_tracks met2\nmake_tracks met3\nmake_tracks met4\nmake_tracks met5\nplace_pins -hor_layers met3 -ver_layers met2\n" +
        "global_placement -density 0.25\ndetailed_placement\n" +
        // The deliberately sparse sample placement otherwise leaves isolated NWELL islands
        // between tap cells. Fill row gaps before routing so the GDS contains continuous wells.
        "filler_placement -verbose {" + WellContinuityFillerMasters + "}\n" +
        // Pinned ORFS SKY130HD sample grid. It is an experimental internal grid only:
        // this small design has no pad ring or package/board supply connection.
        "set_voltage_domain -name {CORE} -power {VDD} -ground {VSS}\n" +
        // Explicitly connect physical-only WELLTAP supply pins before pdngen checks them.
        "add_global_connection -net {VDD} -inst_pattern {TAP_.*} -pin_pattern {^VPWR$} -power\n" +
        "add_global_connection -net {VSS} -inst_pattern {TAP_.*} -pin_pattern {^VGND$} -ground\n" +
        "global_connect -force -verbose\n" +
        "set cw_tap_internal_pins 0\n" +
        "foreach tap_inst [get_cells TAP_*] {\n" +
        "  set tap_name [get_full_name $tap_inst]\n" +
        "  set vpwr_net [get_full_name [get_nets -of_objects [get_pins \"${tap_name}/VPWR\"]]]\n" +
        "  set vgnd_net [get_full_name [get_nets -of_objects [get_pins \"${tap_name}/VGND\"]]]\n" +
        "  if {$vpwr_net ne \"VDD\"} { error \"WELLTAP VPWR is not connected to special VDD: $tap_name -> $vpwr_net\" }\n" +
        "  if {$vgnd_net ne \"VSS\"} { error \"WELLTAP VGND is not connected to special VSS: $tap_name -> $vgnd_net\" }\n" +
        "  incr cw_tap_internal_pins\n" +
        "}\n" +
        "puts \"CW_TAP_INTERNAL_PG=$cw_tap_internal_pins\"\n" +
        "define_pdn_grid -name {grid} -voltage_domains {CORE} -pins {met5}\n" +
        "add_pdn_stripe -grid {grid} -layer {met1} -width {0.48} -pitch {5.44} -offset {0} -followpins\n" +
        "add_pdn_stripe -grid {grid} -layer {met4} -width {1.600} -pitch {27.140} -offset {13.570}\n" +
        "add_pdn_stripe -grid {grid} -layer {met5} -width {1.600} -pitch {27.200} -offset {13.600}\n" +
        "add_pdn_connect -grid {grid} -layers {met1 met4}\n" +
        "add_pdn_connect -grid {grid} -layers {met4 met5}\n" +
        "pdngen\n" +
        "set_routing_layers -signal met1-met5\nset_wire_rc -signal -layer met2\nset_wire_rc -clock -layer met5\n" +
        "global_route -guide_file /output/routes.guide -congestion_report_file /output/congestion.rpt\n" +
        "detailed_route -output_drc /output/drc.rpt -output_guide_coverage /output/coverage.csv -droute_end_iter 10\n" +
        "report_wire_length -detailed_route -summary -file /output/wirelength.rpt\n" +
        "estimate_parasitics -placement\n" +
        (includeActivity
            ? "read_vcd -scope cw_addword_activity_tb/dut /input/activity.vcd\n" +
              "tee -file /output/activity.rpt { report_activity_annotation -report_annotated -report_unannotated }\n" +
              "tee -file /output/power.rpt { report_power -digits 6 }\n"
            : "") +
        "estimate_parasitics -global_routing\n" +
        "tee -file /output/timing.rpt { report_checks -path_delay max -group_path_count 1 -format full_clock_expanded -fields {slew cap input_pin net fanout} -digits 6 }\n" +
        "report_design_area\n" +
        "write_def /output/placed.def\nwrite_db /output/placed.odb\n" +
        "cw_emit_artifact " + NetlistFrame + " $cw_netlist_bytes\n" +
        "cw_emit_artifact " + StatisticsFrame + " [cw_read_artifact /output/statistics.json]\n" +
        "cw_emit_artifact " + TimingFrame + " [cw_read_artifact /output/timing.rpt]\nflush stdout\n}\n";

    private static byte[] ReadGuestArtifact(string output, string frame, ref int cursor, out int start)
    {
        string begin = "\n" + frame + "_BEGIN\n";
        string finish = "\n" + frame + "_END\n";
        start = output.IndexOf(begin, cursor, StringComparison.Ordinal);
        int end = start < 0 ? -1 : output.IndexOf(finish, start + begin.Length, StringComparison.Ordinal);
        if (start < 0 || output.IndexOf(begin, StringComparison.Ordinal) != start ||
            start != output.LastIndexOf(begin, StringComparison.Ordinal) || end < 0 ||
            output.IndexOf(finish, StringComparison.Ordinal) != end || end != output.LastIndexOf(finish, StringComparison.Ordinal))
            throw new InvalidDataException($"Isolated guest returned missing or ambiguous {frame} framing.");
        ReadOnlySpan<char> encoded = output.AsSpan(start + begin.Length, end - start - begin.Length);
        if (encoded.Length is < 4 or > 4 * ((MaximumOutputArtifactBytes + 2) / 3))
            throw new InvalidDataException($"Encoded guest artifact exceeds its byte limit: {frame}.");
        byte[] bytes;
        try { bytes = Convert.FromBase64String(encoded.ToString()); }
        catch (FormatException error)
        { throw new InvalidDataException($"Invalid guest artifact encoding: {frame}.", error); }
        if (bytes.Length is < 1 or > MaximumOutputArtifactBytes || !encoded.SequenceEqual(Convert.ToBase64String(bytes)))
            throw new InvalidDataException($"Invalid guest artifact encoding: {frame}.");
        cursor = end + finish.Length;
        return bytes;
    }

    private static (double SlackNs, string Startpoint, string Endpoint) ValidateTimingReport(string report)
    {
        Match startpointMatch = Regex.Match(report, @"(?m)^Startpoint:\s+(\S+)", RegexOptions.CultureInvariant);
        Match endpointMatch = Regex.Match(report, @"(?m)^Endpoint:\s+(\S+)", RegexOptions.CultureInvariant);
        if (!startpointMatch.Success || !endpointMatch.Success ||
            !report.Contains("CW_EXPERIMENTAL_VIRTUAL", StringComparison.Ordinal) ||
            !report.Contains("slack (", StringComparison.Ordinal))
            throw new InvalidDataException("OpenROAD did not return a complete constrained timing path.");
        MatchCollection matches = Regex.Matches(report,
            @"(-?(?:[0-9]+(?:\.[0-9]*)?|\.[0-9]+))(?:\s*(fs|ps|ns|us|ms|s))?\s+slack \((?:MET|VIOLATED)\)",
            RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
        if (matches.Count == 0 || !double.TryParse(matches[^1].Groups[1].Value,
                System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture,
                out double slack) || !double.IsFinite(slack))
            throw new InvalidDataException("OpenROAD timing report has no finite worst-path slack.");
        string unit = matches[^1].Groups[2].Success ? matches[^1].Groups[2].Value.ToLowerInvariant() : "ns";
        double scale = unit switch
        {
            "fs" => 0.000001, "ps" => 0.001, "ns" => 1,
            "us" => 1000, "ms" => 1_000_000, "s" => 1_000_000_000,
            _ => throw new InvalidDataException("OpenROAD timing report has an unsupported slack unit.")
        };
        return (slack * scale, startpointMatch.Groups[1].Value, endpointMatch.Groups[1].Value);
    }

    private static FileStream OpenReadLease(string path) => PinnedRuntimeLease.OpenPinnedInput(path);

    private static async Task<byte[]> ReadPinnedLeaseAsync(FileStream input, string expectedSha256,
        CancellationToken token, int maximumBytes = MaximumCollateralBytes)
    {
        long length = input.Length;
        if (length < 1 || length > maximumBytes)
            throw new InvalidDataException("OpenROAD collateral exceeds its copy limit.");
        input.Position = 0;
        byte[] bytes = new byte[checked((int)length)];
        await input.ReadExactlyAsync(bytes, token).ConfigureAwait(false);
        if (input.ReadByte() != -1 || input.Length != length || !CryptographicOperations.FixedTimeEquals(
                SHA256.HashData(bytes), Convert.FromHexString(expectedSha256)))
            throw new InvalidDataException("STALE: staged OpenROAD collateral changed before result handoff.");
        return bytes;
    }

    private static async Task CopyCollateralAsync(string source, string destination, string expected, CancellationToken token)
    {
        SafeToolPaths.CheckComponentsNoLinks(source, directory: false);
        await using FileStream input = OpenReadLease(source);
        await using FileStream output = new(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None,
            64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = new byte[64 * 1024]; long total = 0;
        while (true)
        {
            int read = await input.ReadAsync(buffer, token).ConfigureAwait(false); if (read == 0) break;
            total = checked(total + read); if (total > MaximumCollateralBytes) throw new InvalidDataException("OpenROAD collateral exceeds its copy limit.");
            hash.AppendData(buffer, 0, read); await output.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);
        }
        await output.FlushAsync(token).ConfigureAwait(false);
        if (!CryptographicOperations.FixedTimeEquals(hash.GetHashAndReset(), Convert.FromHexString(expected)))
            throw new InvalidDataException("STALE: OpenROAD collateral changed while staging.");
    }

    private static string ToWslPath(string path)
    {
        string full = SafeToolPaths.RequireCanonicalAbsolute(path); string? root = Path.GetPathRoot(full);
        if (root is null || root.Length != 3 || root[1] != ':' || root[2] != '\\' ||
            new DriveInfo(root).DriveType is DriveType.Network or DriveType.CDRom)
            throw new InvalidDataException("OpenROAD runner requires a local Windows drive path.");
        return "/mnt/" + char.ToLowerInvariant(root[0]) + "/" + full[3..].Replace('\\', '/');
    }

    private static byte[] EncodeRunProvenance(OpenRoadWslPhysicalResult result)
    {
        static string Pin(string? value) => (value ??
            throw new InvalidDataException("OpenROAD run provenance is missing a digest.")).ToLowerInvariant();
        return new OpenRoadRunProvenanceV1(
            ArtifactId: result.ArtifactId!,
            Top: result.Top!,
            SourceSha256: Pin(result.SourceSha256),
            MappedNetlistSha256: Pin(result.NetlistSha256),
            YosysExecutableSha256: Pin(result.YosysSha256),
            YosysRuntimeIdentitySha256: Pin(result.YosysRuntimeIdentitySha256),
            OpenRoadExecutableSha256: Pin(result.OpenRoadSha256),
            OpenRoadRuntimeIdentitySha256: Pin(result.OpenRoadRuntimeIdentitySha256),
            OpenRoadLockSha256: Pin(result.OpenRoadLockSha256),
            GuestDistributionSelector: result.GuestDistribution!,
            LibertySha256: Pin(result.LibertySha256),
            TechnologyLefSha256: Pin(result.TechnologyLefSha256),
            CellLefSha256: Pin(result.CellLefSha256),
            ExperimentalSdcSha256: Pin(result.TimingConstraintsSha256),
            OpenRoadRecipeSha256: Pin(result.PhysicalRecipeSha256),
            YosysStatisticsSha256: Pin(result.YosysStatisticsSha256),
            OpenRoadMetricsSha256: Pin(result.MetricsSha256),
            TimingReportSha256: Pin(result.TimingReportSha256)).Encode();
    }

    private static void ValidateMappedNetlist(string netlist, string top)
    {
        if (netlist.Length > MaximumOutputArtifactBytes || !netlist.Contains("module " + top, StringComparison.Ordinal) ||
            !netlist.Contains("sky130_fd_sc_hd__", StringComparison.Ordinal))
            throw new InvalidDataException("Yosys output is not the selected SKY130 HD mapped netlist.");
    }

    private static (double Area, int CellCount) ValidateYosysStatistics(string output, string top)
    {
        if (output.Length > MaximumOutputArtifactBytes) throw new InvalidDataException("Yosys statistics exceed their output cap.");
        using JsonDocument doc = JsonDocument.Parse(output, new JsonDocumentOptions { MaxDepth = 32 });
        JsonElement modules = doc.RootElement.GetProperty("modules");
        JsonElement module = modules.TryGetProperty(top, out JsonElement m) ? m : modules.GetProperty("\\" + top);
        double area = module.GetProperty("area").ValueKind == JsonValueKind.Number
            ? module.GetProperty("area").GetDouble()
            : double.Parse(module.GetProperty("area").GetString()!, System.Globalization.CultureInfo.InvariantCulture);
        int cells = module.GetProperty("num_cells").GetInt32();
        if (!double.IsFinite(area) || area <= 0 || cells <= 0) throw new InvalidDataException("Invalid Yosys Liberty area statistics.");
        return (area, cells);
    }

    private static double ValidateMetrics(ReadOnlyMemory<byte> bytes)
    {
        using JsonDocument doc = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 16 });
        JsonElement root = doc.RootElement;
        if (!root.TryGetProperty("utilizatin__before__dpl", out JsonElement util) || !util.TryGetDouble(out double utilization) ||
            !root.TryGetProperty("flow__errors__count", out JsonElement errors) || !errors.TryGetInt32(out int errorCount) || errorCount != 0 ||
            !root.TryGetProperty("flow__warnings__count", out JsonElement warnings) || !warnings.TryGetInt32(out _))
            throw new InvalidDataException("OpenROAD metrics are missing validated placement fields.");
        if (!double.IsFinite(utilization) || utilization <= 0 || utilization >= 100)
            throw new InvalidDataException("OpenROAD placement utilization is outside expected bounds.");
        return utilization;
    }

    private static (string WireLengthSummary, long DrcErrors) ValidateRoutingMetrics(ReadOnlyMemory<byte> bytes)
    {
        using JsonDocument doc = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 16 });
        JsonElement root = doc.RootElement;
        static long Required(JsonElement root, string name) => root.TryGetProperty(name, out JsonElement value) &&
            value.TryGetInt64(out long parsed) && parsed >= 0 ? parsed :
            throw new InvalidDataException("OpenROAD routing metrics are missing " + name + ".");
        long globalLength = Required(root, "global_route__wirelength");
        long detailedLength = Required(root, "route__wirelength");
        long drcErrors = Required(root, "route__drc_errors");
        long globalVias = Required(root, "global_route__vias");
        long detailedVias = Required(root, "route__vias");
        if (globalLength <= 0 || detailedLength <= 0 || globalVias < 0 || detailedVias < 0)
            throw new InvalidDataException("OpenROAD metrics do not confirm completed global and detailed routing.");
        string wireLengthSummary = "Global route: wirelength=" + globalLength.ToString(System.Globalization.CultureInfo.InvariantCulture) +
            " DBU, vias=" + globalVias.ToString(System.Globalization.CultureInfo.InvariantCulture) +
            "; detailed route: wirelength=" + detailedLength.ToString(System.Globalization.CultureInfo.InvariantCulture) +
            " DBU, vias=" + detailedVias.ToString(System.Globalization.CultureInfo.InvariantCulture) +
            "; final router-reported DRC errors=" + drcErrors.ToString(System.Globalization.CultureInfo.InvariantCulture) +
            ". Wirelength units follow the OpenROAD database units; no extracted RC or signoff claim.";
        return (wireLengthSummary, drcErrors);
    }

    private static (int PlacedCells, int Failures, double CoreArea) ValidatePlacementLog(string log)
    {
        Match total = Regex.Match(log, @"(?m)^Total cells:\s+(\d+)\s*$", RegexOptions.CultureInvariant);
        Match failures = Regex.Match(log, @"(?m)^Total Placement Failures:\s+(\d+)\s*$", RegexOptions.CultureInvariant);
        Match core = Regex.Match(log, @"DPL-0006\]\s+Core area:\s*([0-9]+(?:\.[0-9]+)?)\s+um\^2", RegexOptions.CultureInvariant);
        if (!total.Success || !int.TryParse(total.Groups[1].Value, out int placed) || placed < 1 ||
            !failures.Success || !int.TryParse(failures.Groups[1].Value, out int failed) || failed < 0 ||
            !core.Success || !double.TryParse(core.Groups[1].Value, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out double coreArea) || !double.IsFinite(coreArea))
            throw new InvalidDataException("OpenROAD detailed-placement log is missing legal-cell/core-area evidence.");
        return (placed, failed, coreArea);
    }
}
