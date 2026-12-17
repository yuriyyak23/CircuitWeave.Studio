using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CircuitWeave.Studio.Integration;

public sealed record StudioRamBudget(int Add, int Mul)
{
    public string Argument() => FormattableString.Invariant($"add{Add},mul{Mul}");
    internal bool Allows(StudioRamBudget usage) => Add >= usage.Add && Mul >= usage.Mul;
}

public sealed record StudioRamSearch(int AddMin, int AddMax, int MulMin, int MulMax, bool Valid)
{
    public string Argument() => FormattableString.Invariant($"auto:{AddMin}-{AddMax},{MulMin}-{MulMax}");

    public void Validate(StudioRamBudget? budget)
    {
        if (!Valid || AddMin < 1 || AddMax < AddMin || MulMin < 1 || MulMax < MulMin ||
            ((long)AddMax - AddMin + 1) * ((long)MulMax - MulMin + 1) > 256 ||
            budget is { Add: < 0 } or { Mul: < 0 })
            throw new InvalidDataException("Select positive ordered capacity ranges (up to 256 pairs) and nonnegative operator budgets.");
    }

    public bool Includes(string selection)
    {
        Validate(null);
        return Selections().Contains(selection, StringComparer.Ordinal);
    }

    internal IEnumerable<string> Selections()
    {
        yield return "dedicated";
        yield return "add,mul";
        yield return "mul3";
        for (long a = AddMin; a <= AddMax; a++)
            for (long m = MulMin; m <= MulMax; m++)
                yield return FormattableString.Invariant($"add{a},mul{m}");
    }
}

public sealed record StudioRamStructuralCapabilities(string Schema, string ResultSchema, string ResultFormat,
    string StopAfter, int MaximumBytes, int MaximumPairs, bool BudgetPublication)
{
    public static StudioRamStructuralCapabilities Read(ReadOnlyMemory<byte> bytes)
    {
        var value = StudioRamStructuralReport.Decode<StudioRamStructuralCapabilities>(bytes, 4096);
        if (value != new StudioRamStructuralCapabilities("circuitweave.ram-structural-capabilities/v1",
            StudioRamStructuralReport.SchemaId, "ram-structural-v1", "hwir", 8388608, 256, false))
            throw new InvalidDataException("Unsupported RAM structural capabilities.");
        return value;
    }
}

/// <summary>Core's stage-only response. Checkpoint pins are references, never artifact access grants.</summary>
public sealed record StudioRamStructuralReport(string Schema, string Status, string EvidenceScope,
    string BudgetScope, string Verification, string Publication, string RequestSha256, string SnapshotSha256,
    string BirCheckpointSha256, string BirSha256, StudioRamSearch Search, ImmutableArray<string> RequestedSelections,
    StudioRamBudget? Budget, StudioRamStructuralReport.LoopWitness Loop, ImmutableArray<StudioRamStructuralReport.Bank> Banks,
    ImmutableArray<StudioRamStructuralReport.Field> Fields, ImmutableArray<StudioRamStructuralReport.Variant> Variants,
    ImmutableArray<StudioRamStructuralReport.Row> StructuralRows, ImmutableArray<StudioRamStructuralReport.Refusal> Infeasible,
    StudioRamStructuralReport.Front Pareto, ImmutableArray<StudioRamStructuralReport.Metric> Objectives)
{
    internal const string SchemaId = "circuitweave.ram-structural-exploration/v1";
    public sealed record LoopWitness(string BirSha256, string Entry, string Header, string Latch, string Preheader,
        string InductionPhi, string InitialValue, string Increment, string Compare, int? BoundInput,
        int MaximumIterations, int MaximumEnabledEdges, ImmutableArray<Phase> Phases, ImmutableArray<LoopBank> Banks);
    public sealed record Phase(string Block, [property: JsonPropertyName("phase")] int PhaseNumber, string? TrueTarget, string? FalseTarget);
    public sealed record LoopBank(string Target, int HeaderVersion, int PreheaderVersion, int LatchVersion, int ReadCount, int WriteCount);
    public sealed record Bank(string Target, string BackingRegion, int Ordinal, int Offset, int Elements,
        int InitialVersion, ImmutableArray<Access> Accesses);
    public sealed record Access(int Phase, int Order, string IndexValue, string DataValue, int InputVersion, int? OutputVersion, bool IsWrite);
    public sealed record Field(string Target, int Ordinal, int Width, bool Signed, ulong InitialBits);
    public sealed record Metric(string Name, string Unit);
    public sealed record Front(ImmutableArray<string> Objectives, string Direction, ImmutableArray<string> Selections);
    public sealed record Counts(string BirSha256, string HwirSha256, string? SharedOpcode,
        int Operations, int SharedUnits, int OperandMuxes, int Registers);
    public sealed record Variant(string Selection, string BirCheckpointSha256, string BirSha256,
        string ArchitectureCheckpointSha256, string HwirCheckpointSha256, string HwirSha256,
        Counts Metrics, int LogicalMaximumEnabledEdges, int PhysicalMaximumEnabledEdges, string? RtlSha256);
    public sealed record Bounds(int MinimumEnabledEdges, int MaximumEnabledEdges, string ClockPort, string EnablePort,
        string CompletionPort, int TimingKind, int LaunchPolicy, int CompletionProtocol, int StallPolicy);
    public sealed record Pool(string? Opcode, int Width, bool Signed, int Capacity, int PeakConcurrentIssues, ImmutableArray<string> ChannelIds);
    public sealed record UnitTiming(int ResultLatency, int Occupancy, int IssueInterval);
    public sealed record Reservation(string UnitId, int Capacity, UnitTiming Timing, int? StructuralMinimumIntraTransactionIssueGapEnabledEdges);
    public sealed record Row(string Selection, Counts Metrics, int HwirNodes, int Muxes, int PhysicalPhases,
        StudioRamBudget PhysicalOperators, Bounds Timing, int DeclaredInitiationIntervalCeilingEnabledEdges,
        ImmutableArray<Pool> ChannelPools, ImmutableArray<Reservation> UnitReservations);
    public sealed record Refusal(string Selection, string Reason, StudioRamBudget? Required,
        StudioRamBudget? Available, string ReasonCode, bool IsLowerBound);

    private static readonly JsonSerializerOptions Wire = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, MaxDepth = 20, AllowDuplicateProperties = false,
        RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    internal static T Decode<T>(ReadOnlyMemory<byte> bytes, int limit) where T : class
    {
        if (bytes.Length < 1 || bytes.Length > limit) throw new InvalidDataException("Invalid RAM response size.");
        try { return JsonSerializer.Deserialize<T>(bytes.Span, Wire) ?? throw new InvalidDataException("Missing RAM response."); }
        catch (JsonException e) { throw new InvalidDataException("Malformed or incompatible RAM response.", e); }
    }

    public static StudioRamStructuralReport Read(ReadOnlyMemory<byte> bytes, string request, string checkpoint,
        StudioRamSearch search, StudioRamBudget? budget, int exitCode)
    {
        search.Validate(budget);
        var r = Decode<StudioRamStructuralReport>(bytes, 8388608);
        static bool Pin(string value) => value.Length == 64 && value.All(Uri.IsHexDigit);
        static void Require(bool valid)
        {
            if (!valid) throw new InvalidDataException("RAM structural evidence differs from the approved search or Core v1 contract.");
        }
        Require(r.Schema == SchemaId && r.EvidenceScope == "StructuralHwirAndDeclaredTiming" &&
            r.BudgetScope == "allHwirAddMulOperators" && r.Publication == "NotRun" && r.Verification == "NotRun" &&
            Pin(r.RequestSha256) && r.RequestSha256.Equals(request, StringComparison.OrdinalIgnoreCase) &&
            Pin(r.BirCheckpointSha256) && r.BirCheckpointSha256.Equals(checkpoint, StringComparison.OrdinalIgnoreCase) &&
            Pin(r.SnapshotSha256) && Pin(r.BirSha256) && r.Loop.BirSha256 == r.BirSha256 &&
            r.Loop.MaximumIterations > 0 && r.Loop.MaximumEnabledEdges > 0 && !r.Loop.Phases.IsEmpty &&
            r.Search == search && r.Budget == budget && r.RequestedSelections.SequenceEqual(search.Selections()) &&
            r.Variants.Length == r.StructuralRows.Length && r.Variants.Length + r.Infeasible.Length == r.RequestedSelections.Length &&
            (r.Variants.IsEmpty ? exitCode == 2 && r.Status == "Infeasible" : exitCode == 0 && r.Status == "CandidateOnly"));
        Metric[] expected = [new("hwirNodes","nodes"), new("operations","operations"), new("registers","registers"),
            new("muxes","muxes"), new("maximumEnabledEdges","enabledEdges"),
            new("declaredInitiationIntervalCeilingEnabledEdges","enabledEdges")];
        Require(r.Objectives.SequenceEqual(expected) && r.Pareto.Direction == "Minimize" &&
            r.Pareto.Objectives.SequenceEqual(expected.Select(x => x.Name)));
        Require(r.Banks.All(b => b is { Elements: > 0, Offset: >= 0, Ordinal: >= 0 } &&
            b.Accesses.All(a => a is not null && a.IsWrite == a.OutputVersion.HasValue)) &&
            r.Fields.All(f => f is { Width: > 0 and <= 64, Ordinal: >= 0 }) &&
            r.Loop.Phases.All(p => p is not null) && r.Loop.Banks.All(b => b is not null));
        var pending = r.RequestedSelections.ToHashSet(StringComparer.Ordinal);
        var feasible = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (v, row) in r.Variants.Zip(r.StructuralRows))
        {
            Require(v is not null && row is not null && pending.Remove(v.Selection) && row.Selection == v.Selection &&
                feasible.Add(v.Selection) && v.BirCheckpointSha256 == r.BirCheckpointSha256 && v.BirSha256 == r.BirSha256 &&
                Pin(v.ArchitectureCheckpointSha256) && Pin(v.HwirCheckpointSha256) && Pin(v.HwirSha256) && v.RtlSha256 is null &&
                v.Metrics == row.Metrics && row.Metrics.BirSha256 == r.BirSha256 && row.Metrics.HwirSha256 == v.HwirSha256 &&
                (row.Metrics.SharedOpcode ?? "dedicated") == v.Selection &&
                row.Metrics is { Operations: >= 0, Registers: >= 0, SharedUnits: >= 0, OperandMuxes: >= 0 } &&
                row is { HwirNodes: > 0, Muxes: >= 0, PhysicalPhases: > 0, PhysicalOperators: { Add: >= 0, Mul: >= 0 } } &&
                (budget is null || budget.Allows(row.PhysicalOperators)) &&
                v.LogicalMaximumEnabledEdges == r.Loop.MaximumEnabledEdges &&
                row.Timing is { MinimumEnabledEdges: > 0, TimingKind: 0, LaunchPolicy: 0, CompletionProtocol: 0, StallPolicy: 0 } &&
                row.Timing.MinimumEnabledEdges <= row.Timing.MaximumEnabledEdges &&
                row.Timing.MaximumEnabledEdges == v.PhysicalMaximumEnabledEdges &&
                row.DeclaredInitiationIntervalCeilingEnabledEdges == v.PhysicalMaximumEnabledEdges &&
                row.ChannelPools.All(p => p is { Capacity: > 0, PeakConcurrentIssues: >= 0 } && p.PeakConcurrentIssues <= p.Capacity) &&
                row.UnitReservations.All(u => u is { Capacity: > 0, Timing: { ResultLatency: >= 0, Occupancy: > 0, IssueInterval: > 0 } }));
        }
        foreach (var refusal in r.Infeasible)
            Require(refusal is not null && pending.Remove(refusal.Selection) && !string.IsNullOrWhiteSpace(refusal.Reason) &&
                (refusal.Required is null ? refusal.ReasonCode == "channelUnavailable" && !refusal.IsLowerBound && refusal.Available is null :
                 budget is not null && refusal.Available == budget && !budget.Allows(refusal.Required) &&
                 refusal.Required is { Add: >= 0, Mul: >= 0 } &&
                 refusal.ReasonCode == (refusal.IsLowerBound ? "plannedMinimumExceeded" : "hwirBudgetExceeded")));
        Require(pending.Count == 0 && r.Pareto.Selections.IsEmpty == r.Variants.IsEmpty &&
            r.Pareto.Selections.All(feasible.Remove));
        return r;
    }
}
