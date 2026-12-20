using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CircuitWeave.Studio.Integration;

/// <summary>Diagnostic values from a pinned Core review export. No verification verdict is imported.</summary>
public sealed record StudioRamTargetReviewMetric(string Name, string Unit, decimal Value);
public sealed record StudioRamTargetReviewMetricComparison(string Name, string Unit, decimal Left, decimal Right);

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
    public string Schema => SchemaId;
    public string Status => "EvidenceUnavailable";
    public string Verification => "NotRun";
    public string ReviewSha256 { get; }
    public StudioRamTargetSubject Subject { get; }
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

    private RamTargetReviewV1(string digest, StudioRamTargetSubject subject, Review wire,
        ImmutableArray<StudioRamTargetReviewMetric> measurements)
    {
        ReviewSha256 = digest;
        Subject = subject;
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

    private sealed record Review(string Schema, Guid CompilerInvocation, string CandidateSha256,
        string BindingSha256, string ManifestSha256, string RequestSha256, string SnapshotSha256,
        string BirSha256, string Selection, string RunId, string HwirSha256, string RtlSha256,
        string Scope, string Producer, string Target, string ToolSha256, string ConstraintsSha256,
        string? MeasurementContextSha256, string InvocationSha256, string[] Artifacts,
        Dictionary<string, decimal> Measurements, string Verification);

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

    /// <summary>Compare common diagnostic measurements from separately admitted reviews.
    /// A shared context pin permits different candidate-specific target constraints.</summary>
    public ImmutableArray<StudioRamTargetReviewMetricComparison> Compare(RamTargetReviewV1 other,
        string? expectedMeasurementContextSha256)
    {
        ArgumentNullException.ThrowIfNull(other);
        bool contextsMatch = expectedMeasurementContextSha256 is null
            ? MeasurementContextSha256 is null && other.MeasurementContextSha256 is null &&
                TargetConstraintsSha256 == other.TargetConstraintsSha256
            : Pin(expectedMeasurementContextSha256) && MeasurementContextSha256 == expectedMeasurementContextSha256 &&
                other.MeasurementContextSha256 == expectedMeasurementContextSha256;
        if (ReviewSha256 == other.ReviewSha256 || BindingSha256 == other.BindingSha256 ||
            ManifestSha256 == other.ManifestSha256 || CandidateSha256 == other.CandidateSha256 ||
            Subject.HasSameImplementation(other.Subject) ||
            Subject.RequestSha256 != other.Subject.RequestSha256 || Subject.SnapshotSha256 != other.Subject.SnapshotSha256 ||
            Subject.Physical.BirSha256 != other.Subject.Physical.BirSha256 ||
            Subject.ConstraintsSha256 != other.Subject.ConstraintsSha256 || Producer != other.Producer ||
            Target != other.Target || ToolSha256 != other.ToolSha256 || !contextsMatch)
            throw new InvalidDataException("RAM reviews require distinct candidates and comparable measurement identities.");

        var right = other.Measurements.ToDictionary(m => m.Name, StringComparer.Ordinal);
        var result = ImmutableArray.CreateBuilder<StudioRamTargetReviewMetricComparison>();
        foreach (var left in Measurements)
        {
            if (!right.TryGetValue(left.Name, out var metric)) continue;
            if (left.Unit != metric.Unit) throw new InvalidDataException("RAM review metric units differ.");
            result.Add(new(left.Name, left.Unit, left.Value, metric.Value));
        }
        return result.ToImmutable();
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

        if (wire.Artifacts is not { Length: >= 1 and <= 64 } ||
            wire.Artifacts.Any(a => !Pin(a)) ||
            wire.Artifacts.Distinct(StringComparer.Ordinal).Count() != wire.Artifacts.Length ||
            wire.Measurements is null || wire.Measurements.Count is < 2 or > 8 ||
            !wire.Measurements.ContainsKey("latencyCycles") ||
            !wire.Measurements.ContainsKey("initiationIntervalCycles"))
            throw new InvalidDataException("Invalid RAM review inventory.");

        var metrics = ImmutableArray.CreateBuilder<StudioRamTargetReviewMetric>(wire.Measurements.Count);
        foreach (var (name, value) in wire.Measurements.OrderBy(p => p.Key, StringComparer.Ordinal))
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
        return new(expectedSha256, subject, wire, metrics.MoveToImmutable());
    }
}
