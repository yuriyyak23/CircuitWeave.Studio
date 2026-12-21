using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using CircuitWeave.Studio.Model.SecureArtifacts;

namespace CircuitWeave.Studio.Integration;

/// <summary>Diagnostic values from a pinned Core review export. No verification verdict is imported.</summary>
public sealed record StudioRamTargetReviewMetric(string Name, string Unit, decimal Value);
public sealed record StudioRamTargetReviewMetricComparison(string Name, string Unit, decimal Left, decimal Right);

/// <summary>Independently pinned folded implementation identity for diagnostic review only.</summary>
public sealed record StudioRamFoldedReviewIdentity(Guid CompilerInvocation, string CandidateSha256,
    string RequestSha256, string SnapshotSha256, string BirSha256, string Selection,
    string HwirSha256, string RtlSha256, string SearchConstraintsSha256);

/// <summary>Candidate identity obtained independently of the review export.</summary>
public sealed record StudioRamCandidateReviewPin(Guid CompilerInvocation, string CandidateSha256)
{
    private sealed record AdmittedIdentity(Guid Invocation, string Candidate, string Request, string Snapshot,
        StudioRamPhysicalPins Physical, string Rtl, string? Constraints);

    private AdmittedIdentity? Admission { get; init; }
    internal bool IsAdmitted => Admission is not null;

    internal static StudioRamCandidateReviewPin CreateAdmitted(Guid invocation, string candidateSha256,
        string requestSha256, string snapshotSha256, StudioRamPhysicalPins physical, string rtlSha256)
    {
        static bool Digest(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigitLower);
        if (invocation == Guid.Empty || !Digest(candidateSha256) || !Digest(requestSha256) || !Digest(snapshotSha256) ||
            !Digest(physical.BirSha256) || !Digest(physical.BirCheckpointSha256) ||
            !Digest(physical.ArchitectureCheckpointSha256) || !Digest(physical.HwirCheckpointSha256) ||
            !Digest(physical.HwirSha256) || !Digest(rtlSha256) || string.IsNullOrWhiteSpace(physical.Selection) ||
            physical.Selection.Length > 256 || physical.Selection.Any(char.IsControl))
            throw new InvalidDataException("Invalid admitted RAM candidate identity.");
        return new(invocation, candidateSha256)
        {
            Admission = new(invocation, candidateSha256, requestSha256, snapshotSha256, physical, rtlSha256, null)
        };
    }

    internal StudioRamCandidateReviewPin BindComparison(StudioRamTargetSubject subject)
    {
        if (Admission is not { } admitted || !MatchesCandidate(admitted, subject) ||
            admitted.Constraints is { } constraints && constraints != subject.ConstraintsSha256)
            throw new InvalidDataException("RAM comparison differs from the admitted candidate.");
        return this with { Admission = admitted with { Constraints = subject.ConstraintsSha256 } };
    }

    internal bool MatchesAdmittedSubject(StudioRamTargetSubject subject) => Admission is { } admitted &&
        admitted.Constraints == subject.ConstraintsSha256 && MatchesCandidate(admitted, subject);

    private bool MatchesCandidate(AdmittedIdentity admitted, StudioRamTargetSubject subject) =>
        CompilerInvocation == admitted.Invocation && CandidateSha256 == admitted.Candidate &&
        subject.RequestSha256 == admitted.Request && subject.SnapshotSha256 == admitted.Snapshot &&
        subject.Physical == admitted.Physical && subject.RtlSha256 == admitted.Rtl;
}

public sealed class RamTargetReviewV1
{
    public const string SchemaId = "circuitweave.ram-target-review/v1";
    public const int MaximumBytes = 65536;
    public const int MaximumMeasurementBindingBytes = 8192;
    private const int MaximumArtifactBytes = 64 * 1024 * 1024;
    private const int MaximumArtifactSetBytes = 256 * 1024 * 1024;
    public string Schema => SchemaId;
    public string Status => "EvidenceUnavailable";
    public string Verification => "NotRun";
    public string ReviewSha256 { get; }
    private readonly StudioRamTargetSubject? _subject;
    public StudioRamTargetSubject Subject => _subject ??
        throw new InvalidOperationException("A folded diagnostic review has no admitted physical subject.");
    public StudioRamFoldedReviewIdentity? FoldedIdentity { get; private init; }
    public Guid CompilerInvocation { get; }
    public string CandidateSha256 { get; }
    public string BindingSha256 { get; }
    public string ManifestSha256 { get; }
    public string RunId { get; }
    public string Producer { get; }
    public string Target { get; }
    public string ToolSha256 { get; }
    public string TargetConstraintsSha256 { get; }
    public string? MeasurementContextSha256 { get; }
    public string InvocationSha256 { get; }
    public ImmutableArray<string> Artifacts { get; }
    public ImmutableArray<StudioRamTargetReviewMetric> Measurements { get; }

    private RamTargetReviewV1(string digest, StudioRamTargetSubject? subject, StudioRamFoldedReviewIdentity? folded, Review wire,
        ImmutableArray<StudioRamTargetReviewMetric> measurements)
    {
        ReviewSha256 = digest;
        _subject = subject;
        FoldedIdentity = folded;
        CompilerInvocation = wire.CompilerInvocation;
        CandidateSha256 = wire.CandidateSha256;
        BindingSha256 = wire.BindingSha256;
        ManifestSha256 = wire.ManifestSha256;
        RunId = wire.RunId;
        Producer = wire.Producer;
        Target = wire.Target;
        ToolSha256 = wire.ToolSha256;
        TargetConstraintsSha256 = wire.ConstraintsSha256;
        MeasurementContextSha256 = wire.MeasurementContextSha256;
        InvocationSha256 = wire.InvocationSha256;
        Artifacts = wire.Artifacts.ToImmutableArray();
        Measurements = measurements;
    }

    private (string Request, string Snapshot, string Bir, string Selection, string Hwir, string Rtl, string Constraints) Identity =>
        FoldedIdentity is { } folded
            ? (folded.RequestSha256, folded.SnapshotSha256, folded.BirSha256, folded.Selection,
                folded.HwirSha256, folded.RtlSha256, folded.SearchConstraintsSha256)
            : (Subject.RequestSha256, Subject.SnapshotSha256, Subject.Physical.BirSha256, Subject.Physical.Selection,
                Subject.Physical.HwirSha256, Subject.RtlSha256, Subject.ConstraintsSha256);

    private sealed record Review(string Schema, Guid CompilerInvocation, string CandidateSha256,
        string BindingSha256, string ManifestSha256, string RequestSha256, string SnapshotSha256,
        string BirSha256, string Selection, string RunId, string HwirSha256, string RtlSha256,
        string Scope, string Producer, string Target, string ToolSha256, string ConstraintsSha256,
        string? MeasurementContextSha256, string InvocationSha256, string[] Artifacts,
        Dictionary<string, decimal> Measurements, string Verification);

    private sealed record ContextBinding(string Schema, string CompilerInvocation, string CandidateSha256,
        string RunId, string ManifestSha256, string Scope, string Producer, string Target,
        string ToolSha256, string MeasurementContextSha256, string ConstraintsSha256);

    private sealed record MeasurementManifest(string Schema, string RunId, string Scope, string Producer,
        string RequestSha256, string SnapshotSha256, string BirSha256, string Selection,
        string HwirSha256, string RtlSha256, string Target, string ToolSha256,
        string ConstraintsSha256, string InvocationSha256, string[] Artifacts, Dictionary<string, decimal> Measurements);

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        AllowDuplicateProperties = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        MaxDepth = 16
    };

    private static bool Pin(string? value) =>
        value is { Length: 64 } && value.All(char.IsAsciiHexDigitLower);

    private static bool Label(string? value) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= 256 && !value.Any(char.IsControl);

    /// <summary>Check the original Core v3 binding for a review with a common measurement context.</summary>
    public void VerifyMeasurementBinding(ReadOnlyMemory<byte> bytes)
    {
        if (MeasurementContextSha256 is null || bytes.Length is < 1 or > MaximumMeasurementBindingBytes)
            throw new InvalidDataException("Invalid RAM measurement binding size or context.");
        byte[] owned = bytes.ToArray();
        if (Convert.ToHexStringLower(SHA256.HashData(owned)) != BindingSha256)
            throw new InvalidDataException("RAM measurement binding differs from the review pin.");

        ContextBinding? binding;
        try { binding = JsonSerializer.Deserialize<ContextBinding>(owned, Options); }
        catch (JsonException error) { throw new InvalidDataException("Invalid RAM measurement binding JSON.", error); }
        if (binding is not { Schema: "circuitweave.ram-evidence-binding/v3", Scope: "Target" } ||
            binding.CompilerInvocation != CompilerInvocation.ToString("D") || binding.CandidateSha256 != CandidateSha256 ||
            binding.RunId != RunId || binding.ManifestSha256 != ManifestSha256 || binding.Producer != Producer ||
            binding.Target != Target || binding.ToolSha256 != ToolSha256 ||
            binding.MeasurementContextSha256 != MeasurementContextSha256 || binding.ConstraintsSha256 != TargetConstraintsSha256)
            throw new InvalidDataException("RAM measurement binding differs from the pinned review context or candidate.");
    }

    /// <summary>Check that the diagnostic values and artifact inventory match the original target manifest.</summary>
    public void VerifyMeasurementManifest(ReadOnlyMemory<byte> bytes)
    {
        if (bytes.Length is < 1 or > MaximumBytes)
            throw new InvalidDataException("Invalid RAM measurement manifest size.");
        byte[] owned = bytes.ToArray();
        if (Convert.ToHexStringLower(SHA256.HashData(owned)) != ManifestSha256)
            throw new InvalidDataException("RAM measurement manifest differs from the review pin.");

        MeasurementManifest? manifest;
        try { manifest = JsonSerializer.Deserialize<MeasurementManifest>(owned, Options); }
        catch (JsonException error) { throw new InvalidDataException("Invalid RAM measurement manifest JSON.", error); }
        (string Request, string Snapshot, string Bir, string Selection, string Hwir, string Rtl, string Constraints) subject = Identity;
        if (manifest is not { Schema: "circuitweave.ram-external-evidence/v2", Scope: "Target" } ||
            manifest.RunId != RunId || manifest.Producer != Producer || manifest.Target != Target ||
            manifest.ToolSha256 != ToolSha256 || manifest.RequestSha256 != subject.Request ||
            manifest.SnapshotSha256 != subject.Snapshot || manifest.BirSha256 != subject.Bir ||
            manifest.Selection != subject.Selection || manifest.HwirSha256 != subject.Hwir ||
            manifest.RtlSha256 != subject.Rtl || manifest.ConstraintsSha256 != TargetConstraintsSha256 ||
            manifest.InvocationSha256 != InvocationSha256 || manifest.Artifacts is not { } artifacts ||
            !Artifacts.SequenceEqual(artifacts) || manifest.Measurements is not { } measurements ||
            measurements.Count != Measurements.Length || Measurements.Any(metric =>
                !measurements.TryGetValue(metric.Name, out decimal value) || value != metric.Value))
            throw new InvalidDataException("RAM measurement manifest differs from the diagnostic review.");
    }

    /// <summary>Hash each selected raw report and require the complete pinned inventory.</summary>
    public async Task VerifyMeasurementArtifactsAsync(IReadOnlyList<string> paths, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(paths);
        token.ThrowIfCancellationRequested();
        if (MeasurementContextSha256 is null || paths.Count != Artifacts.Length)
            throw new InvalidDataException("Select all original RAM measurement artifacts.");

        HashSet<string> remaining = Artifacts.ToHashSet(StringComparer.Ordinal);
        byte[] buffer = new byte[64 * 1024];
        long total = 0;
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (string path in paths.ToArray())
        {
            token.ThrowIfCancellationRequested();
            if (!Path.IsPathFullyQualified(path))
                throw new InvalidDataException("A selected RAM measurement artifact requires a full path.");

            string fullPath = Path.GetFullPath(path);
            using StudioSecureFileTree tree = StudioSecureFileTree.Open(Path.GetDirectoryName(fullPath)!);
            await using FileStream file = tree.OpenRegularRead(Path.GetFileName(fullPath));
            long length = file.Length;
            if (length is < 1 or > MaximumArtifactBytes || (total += length) > MaximumArtifactSetBytes)
                throw new InvalidDataException("RAM measurement artifacts exceed the byte budget or contain an empty report.");

            while (length > 0)
            {
                int count = (int)Math.Min(length, buffer.Length);
                await file.ReadExactlyAsync(buffer.AsMemory(0, count), token).ConfigureAwait(false);
                hash.AppendData(buffer.AsSpan(0, count));
                length -= count;
            }
            if (await file.ReadAsync(buffer.AsMemory(0, 1), token).ConfigureAwait(false) != 0 ||
                !remaining.Remove(Convert.ToHexStringLower(hash.GetHashAndReset())))
                throw new InvalidDataException("RAM measurement artifact digest does not match an unused inventory pin.");
        }
        token.ThrowIfCancellationRequested();
        if (remaining.Count != 0)
            throw new InvalidDataException("The selected RAM measurement artifact inventory is incomplete.");
    }

    /// <summary>Compare common diagnostic measurements from separately admitted reviews.
    /// A shared context pin permits different candidate-specific target constraints.</summary>
    public ImmutableArray<StudioRamTargetReviewMetricComparison> Compare(RamTargetReviewV1 other,
        string? expectedMeasurementContextSha256)
    {
        ArgumentNullException.ThrowIfNull(other);
        (string Request, string Snapshot, string Bir, string Selection, string Hwir, string Rtl, string Constraints) leftIdentity = Identity;
        (string Request, string Snapshot, string Bir, string Selection, string Hwir, string Rtl, string Constraints) rightIdentity = other.Identity;
        bool folded = FoldedIdentity is not null || other.FoldedIdentity is not null;
        bool contextsMatch = expectedMeasurementContextSha256 is null
            ? !folded && MeasurementContextSha256 is null && other.MeasurementContextSha256 is null &&
                TargetConstraintsSha256 == other.TargetConstraintsSha256
            : Pin(expectedMeasurementContextSha256) && MeasurementContextSha256 == expectedMeasurementContextSha256 &&
                other.MeasurementContextSha256 == expectedMeasurementContextSha256;
        if (ReviewSha256 == other.ReviewSha256 || BindingSha256 == other.BindingSha256 ||
            ManifestSha256 == other.ManifestSha256 || CandidateSha256 == other.CandidateSha256 ||
            (leftIdentity.Hwir, leftIdentity.Rtl) == (rightIdentity.Hwir, rightIdentity.Rtl) ||
            leftIdentity.Request != rightIdentity.Request || leftIdentity.Snapshot != rightIdentity.Snapshot ||
            leftIdentity.Bir != rightIdentity.Bir || leftIdentity.Constraints != rightIdentity.Constraints || Producer != other.Producer ||
            Target != other.Target || ToolSha256 != other.ToolSha256 || !contextsMatch)
            throw new InvalidDataException("RAM reviews require distinct candidates and comparable measurement identities.");

        Dictionary<string, StudioRamTargetReviewMetric> right = other.Measurements.ToDictionary(m => m.Name, StringComparer.Ordinal);
        ImmutableArray<StudioRamTargetReviewMetricComparison>.Builder result = ImmutableArray.CreateBuilder<StudioRamTargetReviewMetricComparison>();
        foreach (StudioRamTargetReviewMetric left in Measurements)
        {
            if (!right.TryGetValue(left.Name, out StudioRamTargetReviewMetric? metric)) continue;
            if (left.Unit != metric.Unit) throw new InvalidDataException("RAM review metric units differ.");
            result.Add(new(left.Name, left.Unit, left.Value, metric.Value));
        }
        return result.ToImmutable();
    }

    /// <summary>Inspect a diagnostic review against a candidate admitted by the Studio catalog.</summary>
    public static RamTargetReviewV1 ReadForAdmittedCandidate(ReadOnlyMemory<byte> bytes, string expectedSha256,
        StudioRamTargetSubject subject, string expectedTargetConstraintsSha256,
        StudioRamCandidateReviewPin expectedCandidate)
    {
        ArgumentNullException.ThrowIfNull(subject);
        ArgumentNullException.ThrowIfNull(expectedCandidate);
        if (!expectedCandidate.MatchesAdmittedSubject(subject))
            throw new InvalidDataException("RAM target review requires the exact admitted catalog candidate.");
        return Read(bytes, expectedSha256, subject, expectedTargetConstraintsSha256, expectedCandidate);
    }

    /// <summary>Read a folded diagnostic review against a separately verified folded publication descriptor.
    /// This does not create an admitted candidate pin or physical subject.</summary>
    public static RamTargetReviewV1 ReadForFoldedDiagnostic(ReadOnlyMemory<byte> bytes, string expectedSha256,
        string expectedTargetConstraintsSha256, StudioRamFoldedReviewIdentity expected,
        CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(expected);
        if (bytes.Length is < 1 or > MaximumBytes || !Pin(expectedSha256) ||
            !Pin(expectedTargetConstraintsSha256) || expected.CompilerInvocation == Guid.Empty ||
            !Pin(expected.CandidateSha256) || !Pin(expected.RequestSha256) || !Pin(expected.SnapshotSha256) ||
            !Pin(expected.BirSha256) || !Label(expected.Selection) || !Pin(expected.HwirSha256) ||
            !Pin(expected.RtlSha256) || !Pin(expected.SearchConstraintsSha256))
            throw new InvalidDataException("Invalid folded RAM review size or independent identity pin.");

        token.ThrowIfCancellationRequested();
        byte[] owned = bytes.ToArray();
        if (Convert.ToHexStringLower(SHA256.HashData(owned)) != expectedSha256)
            throw new InvalidDataException("RAM review digest differs from the independent pin.");
        Review wire;
        try
        {
            wire = JsonSerializer.Deserialize<Review>(owned, Options)
                ?? throw new InvalidDataException("Missing RAM review.");
        }
        catch (JsonException ex) { throw new InvalidDataException("Invalid RAM review JSON.", ex); }

        if (wire.Schema != SchemaId || wire.Verification != "NotRun" || wire.Scope != "Target" ||
            wire.CompilerInvocation != expected.CompilerInvocation || wire.CandidateSha256 != expected.CandidateSha256 ||
            !Label(wire.RunId) || !Label(wire.Producer) || !Label(wire.Target) ||
            !Pin(wire.BindingSha256) || !Pin(wire.ManifestSha256) || !Pin(wire.ToolSha256) ||
            wire.MeasurementContextSha256 is not { } context || !Pin(context) ||
            !Pin(wire.InvocationSha256) || wire.RequestSha256 != expected.RequestSha256 ||
            wire.SnapshotSha256 != expected.SnapshotSha256 || wire.BirSha256 != expected.BirSha256 ||
            wire.Selection != expected.Selection || wire.HwirSha256 != expected.HwirSha256 ||
            wire.RtlSha256 != expected.RtlSha256 || wire.ConstraintsSha256 != expectedTargetConstraintsSha256)
            throw new InvalidDataException("Folded RAM review differs from the independently pinned candidate or constraints.");
        token.ThrowIfCancellationRequested();
        return new(expectedSha256, null, expected, wire, ReadMetrics(wire));
    }

    /// <summary>Expected digests and candidate identity must come from independent pins.
    /// This reader does not open or attest the exported artifacts.</summary>
    public static RamTargetReviewV1 Read(ReadOnlyMemory<byte> bytes, string expectedSha256,
        StudioRamTargetSubject subject, string expectedTargetConstraintsSha256,
        StudioRamCandidateReviewPin expectedCandidate)
    {
        ArgumentNullException.ThrowIfNull(subject);
        ArgumentNullException.ThrowIfNull(expectedCandidate);
        if (bytes.Length is < 1 or > MaximumBytes || !Pin(expectedSha256) || !Pin(expectedTargetConstraintsSha256) ||
            expectedCandidate.CompilerInvocation == Guid.Empty || !Pin(expectedCandidate.CandidateSha256) ||
            expectedCandidate.IsAdmitted && !expectedCandidate.MatchesAdmittedSubject(subject))
            throw new InvalidDataException("Invalid RAM review size or pin.");

        // Snapshot caller-owned memory before hashing and parsing.
        byte[] owned = bytes.ToArray();
        if (Convert.ToHexStringLower(SHA256.HashData(owned)) != expectedSha256)
            throw new InvalidDataException("RAM review digest differs from the independent pin.");

        Review wire;
        try
        {
            wire = JsonSerializer.Deserialize<Review>(owned, Options)
                ?? throw new InvalidDataException("Missing RAM review.");
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("Invalid RAM review JSON.", ex);
        }

        if (wire.Schema != SchemaId || wire.Verification != "NotRun" || wire.Scope != "Target" ||
            wire.CompilerInvocation != expectedCandidate.CompilerInvocation ||
            wire.CandidateSha256 != expectedCandidate.CandidateSha256 || !Label(wire.RunId) || !Label(wire.Producer) ||
            !Label(wire.Target) || !Pin(wire.CandidateSha256) || !Pin(wire.BindingSha256) ||
            !Pin(wire.ManifestSha256) || !Pin(wire.ToolSha256) ||
            wire.MeasurementContextSha256 is not null && !Pin(wire.MeasurementContextSha256) ||
            !Pin(wire.InvocationSha256) || !Pin(wire.RequestSha256) || !Pin(wire.SnapshotSha256) ||
            !Pin(wire.BirSha256) || !Pin(wire.HwirSha256) || !Pin(wire.RtlSha256) ||
            !Pin(wire.ConstraintsSha256) || wire.RequestSha256 != subject.RequestSha256 ||
            wire.SnapshotSha256 != subject.SnapshotSha256 || wire.BirSha256 != subject.Physical.BirSha256 ||
            wire.Selection != subject.Physical.Selection || wire.HwirSha256 != subject.Physical.HwirSha256 ||
            wire.RtlSha256 != subject.RtlSha256 || wire.ConstraintsSha256 != expectedTargetConstraintsSha256)
            throw new InvalidDataException("RAM review differs from the pinned candidate or constraints.");

        return new(expectedSha256, subject, null, wire, ReadMetrics(wire));
    }

    private static ImmutableArray<StudioRamTargetReviewMetric> ReadMetrics(Review wire)
    {
        if (wire.Artifacts is not { Length: >= 1 and <= 64 } ||
            wire.Artifacts.Any(a => !Pin(a)) ||
            wire.Artifacts.Distinct(StringComparer.Ordinal).Count() != wire.Artifacts.Length ||
            wire.Measurements is null || wire.Measurements.Count is < 2 or > 8 ||
            !wire.Measurements.ContainsKey("latencyCycles") ||
            !wire.Measurements.ContainsKey("initiationIntervalCycles"))
            throw new InvalidDataException("Invalid RAM review inventory.");

        ImmutableArray<StudioRamTargetReviewMetric>.Builder metrics = ImmutableArray.CreateBuilder<StudioRamTargetReviewMetric>(wire.Measurements.Count);
        foreach ((string? name, decimal value) in wire.Measurements.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            string? unit = name switch
            {
                "latencyCycles" or "initiationIntervalCycles" when value is >= 1 and <= int.MaxValue &&
                    decimal.Truncate(value) == value => "cycles",
                "lut" or "dsp" or "bram" when value >= 0 && decimal.Truncate(value) == value => "count",
                "fmaxHz" when value > 0 => "Hz",
                "areaUm2" when value > 0 => "µm²",
                "powerW" when value >= 0 => "W",
                _ => null
            };
            if (unit is null) throw new InvalidDataException("Invalid RAM review measurement.");
            metrics.Add(new(name, unit, value));
        }
        return metrics.MoveToImmutable();
    }
}
