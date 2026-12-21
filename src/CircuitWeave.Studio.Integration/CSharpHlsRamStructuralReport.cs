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

// Consumer capabilities only. No enum in this section is serialized to a Core request.
public enum StudioCompilerService
{
    StructuralSearch, DeclaredBoundedTiming, LoopWitness, RamChannelPools,
    GenericResourcePools, ExecutionModelSelection, ArchitectureIntent, ExactTiming,
    MemoryPortConstraints, AllocationLineage, MeasuredQor,
    StructuralHwirStop, RegisteredUnits, ArchitectureStop, ExactHwirResume, RtlEmission, CandidatePublication,
    MultiRoot, Hierarchy, Pipelined, Elastic, TargetAwareSearch
}

public enum StudioCompilerServiceStatus { Unsupported, Supported }

public enum StudioRamRejection { ChannelUnavailable, PlannedMinimumExceeded, HwirBudgetExceeded, SearchExhausted }

public enum StudioRamDisposition
{
    CandidateFound, ChannelUnavailable, LowerBoundExceeded, MeasuredBudgetExceeded,
    SearchExhausted, MixedRejections, LegacyNoCandidate, DeclaredTimingExceeded, AtomicWriteLanesExceeded
}

public sealed record StudioRamStructuralCapabilities(string Schema, string ResultSchema, string ResultFormat,
    string StopAfter, int MaximumBytes, int MaximumPairs, bool BudgetPublication)
{
    public const string V1 = "ram-structural-v1";
    public const string V2 = "ram-structural-v2";
    public const string V3 = "ram-structural-v3";

    public static StudioRamStructuralCapabilities ForFormat(string format)
    {
        string version = format switch { V1 => "v1", V2 => "v2", V3 => "v3",
            _ => throw new InvalidDataException("Unsupported structural format.") };
        return new($"circuitweave.ram-structural-capabilities/{version}",
            $"circuitweave.ram-structural-exploration/{version}", format, "hwir", 8388608, 256, false);
    }

    public StudioCompilerServiceStatus SupportFor(StudioCompilerService service) =>
        ResultFormat is V1 or V2 or V3 && this == ForFormat(ResultFormat) &&
        service is StudioCompilerService.StructuralSearch or StudioCompilerService.DeclaredBoundedTiming or
            StudioCompilerService.LoopWitness or StudioCompilerService.RamChannelPools or
            StudioCompilerService.StructuralHwirStop
            ? StudioCompilerServiceStatus.Supported : StudioCompilerServiceStatus.Unsupported;

    // Only discovery and its HWIR stop are advertised by ram-capabilities.
    // Other operations require separate producer evidence, even for the same image.
    public string ContractSha256() => ResultFormat == V3 && this == ForFormat(V3) ? StudioRamStructuralCapabilitiesV3.ContractSha256 : Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(
        JsonSerializer.SerializeToUtf8Bytes(this, JsonSerializerOptions.Web)));

    public static StudioRamStructuralCapabilities Read(ReadOnlyMemory<byte> bytes, string? expectedFormat = null)
    {
        if (expectedFormat == V3) throw new InvalidDataException("Use the full v3 capability reader.");
        StudioRamStructuralCapabilities value = StudioRamStructuralReport.Decode<StudioRamStructuralCapabilities>(bytes, 4096);
        if (value.ResultFormat is not (V1 or V2) || value != ForFormat(expectedFormat ?? value.ResultFormat))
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
    public sealed record LoopWitness(string BirSha256, string Entry, string Header, string Latch, string Preheader,
        string InductionPhi, string InitialValue, string Increment, string Compare, int? BoundInput,
        int MaximumIterations, int MaximumEnabledEdges, ImmutableArray<StudioRamControlPhase> Phases, ImmutableArray<LoopBank> Banks)
    {
        internal bool MatchesPhysicalTiming(int physicalPhases, int enabledEdges) =>
            !Phases.IsDefaultOrEmpty && physicalPhases >= Phases.Length && physicalPhases <= 128 &&
            MaximumEnabledEdges is >= 2 and <= 65536 && enabledEdges is >= 2 and <= 65536 &&
            (MaximumEnabledEdges - 1) % Phases.Length == 0 &&
            (MaximumEnabledEdges - 1) / Phases.Length >= 2 &&
            enabledEdges == 1L + (MaximumEnabledEdges - 1L) / Phases.Length * physicalPhases;

        public ImmutableArray<LoopLatchBinding> LatchBindings { get; init; }
        public ImmutableArray<LoopWitness> NestedLoops { get; init; }
        public StudioRamInductionRange? Induction { get; init; }
    }
    public sealed record LoopLatchBinding(string Block, string Increment, ImmutableArray<int> BankExitVersions);
    public sealed record LoopBank(string Target, int HeaderVersion, int PreheaderVersion, int LatchVersion, int ReadCount, int WriteCount);
    public sealed record Bank(string Target, string BackingRegion, int Ordinal, int Offset, int Elements,
        int InitialVersion, ImmutableArray<Access> Accesses);
    public sealed record Access(int Phase, int Order, string IndexValue, string DataValue, int InputVersion, int? OutputVersion, bool IsWrite);
    public sealed record Field(string Target, int Ordinal, int Width, bool Signed, ulong InitialBits);
    public sealed record Metric(string Name, string Unit);
    public sealed record Front(ImmutableArray<string> Objectives, string Direction, ImmutableArray<string> Selections);
    public sealed record Variant(string Selection, string BirCheckpointSha256, string BirSha256,
        string ArchitectureCheckpointSha256, string HwirCheckpointSha256, string HwirSha256,
        StudioRamMetrics Metrics, int LogicalMaximumEnabledEdges, int PhysicalMaximumEnabledEdges, string? RtlSha256);
    public sealed record Bounds(int MinimumEnabledEdges, int MaximumEnabledEdges, string ClockPort, string EnablePort,
        string CompletionPort, int TimingKind, int LaunchPolicy, int CompletionProtocol, int StallPolicy);
    public sealed record Pool(string? Opcode, int Width, bool Signed, int Capacity, int PeakConcurrentIssues, ImmutableArray<string> ChannelIds);
    public sealed record Row(string Selection, StudioRamMetrics Metrics, int HwirNodes, int Muxes, int PhysicalPhases,
        StudioRamBudget PhysicalOperators, Bounds Timing, int DeclaredInitiationIntervalCeilingEnabledEdges,
        ImmutableArray<Pool> ChannelPools, ImmutableArray<StudioRamUnitReservation> UnitReservations)
    {
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public ImmutableArray<StudioRamMemoryReservation>? MemoryReservations { get; init; }
    }
    public sealed record Refusal(string Selection, string Reason, StudioRamBudget? Required,
        StudioRamBudget? Available, string ReasonCode, bool IsLowerBound)
    {
        public StudioRamRejection Rejection() => ReasonCode switch
        {
            "channelUnavailable" => StudioRamRejection.ChannelUnavailable,
            "plannedMinimumExceeded" => StudioRamRejection.PlannedMinimumExceeded,
            "hwirBudgetExceeded" => StudioRamRejection.HwirBudgetExceeded,
            "searchExhausted" => StudioRamRejection.SearchExhausted,
            _ => throw new InvalidDataException("Unknown structural rejection code.")
        };
    }

    private static readonly JsonSerializerOptions Wire = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, MaxDepth = 20, AllowDuplicateProperties = false,
        RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    internal static LoopWitness ReadLoopWitness(JsonElement element) => element.Deserialize<LoopWitness>(Wire) ?? throw new InvalidDataException("Missing RAM loop witness.");

    // Only the rejection array changes its wire name. Keep constructor presence, duplicate
    // and unknown-member checks on the original bytes for both versions.
    private static readonly JsonSerializerOptions WireV2 = new(Wire)
    {
        TypeInfoResolver = new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver
        {
            Modifiers = { info =>
            {
                if (info.Type == typeof(StudioRamStructuralReport))
                    info.Properties.Single(p => p.Name == "infeasible").Name = "rejected";
            } }
        }
    };

    public StudioRamDisposition Disposition() => Status switch
    {
        "CandidateOnly" => StudioRamDisposition.CandidateFound,
        "Infeasible" => StudioRamDisposition.LegacyNoCandidate,
        _ when Enum.TryParse<StudioRamDisposition>(Status, false, out StudioRamDisposition value) &&
            value is not (StudioRamDisposition.LegacyNoCandidate or StudioRamDisposition.DeclaredTimingExceeded or
                StudioRamDisposition.AtomicWriteLanesExceeded) && value.ToString() == Status && Enum.IsDefined(value) => value,
        _ => throw new InvalidDataException("Unknown structural search disposition.")
    };

    private StudioRamDisposition ExpectedDisposition()
    {
        if (!Variants.IsEmpty) return StudioRamDisposition.CandidateFound;
        StudioRamRejection[] codes = Infeasible.Select(x => x.Rejection()).Distinct().ToArray();
        if (codes.Contains(StudioRamRejection.SearchExhausted)) return StudioRamDisposition.SearchExhausted;
        if (codes.Length > 1) return StudioRamDisposition.MixedRejections;
        return codes.Single() switch
        {
            StudioRamRejection.ChannelUnavailable => StudioRamDisposition.ChannelUnavailable,
            StudioRamRejection.PlannedMinimumExceeded => StudioRamDisposition.LowerBoundExceeded,
            StudioRamRejection.HwirBudgetExceeded => StudioRamDisposition.MeasuredBudgetExceeded,
            _ => throw new InvalidDataException("Unknown rejection reason.")
        };
    }

    internal static T DecodeField<T>(JsonElement field) where T : class =>
        field.Deserialize<T>(Wire) ?? throw new InvalidDataException("Missing structural RAM field.");

    internal static T Decode<T>(ReadOnlyMemory<byte> bytes, int limit, bool v2 = false) where T : class
    {
        if (bytes.Length < 1 || bytes.Length > limit) throw new InvalidDataException("Invalid RAM response size.");
        try { return JsonSerializer.Deserialize<T>(bytes.Span, v2 ? WireV2 : Wire) ?? throw new InvalidDataException("Missing RAM response."); }
        catch (JsonException e) { throw new InvalidDataException("Malformed or incompatible RAM response.", e); }
    }

    public static StudioRamStructuralReport Read(ReadOnlyMemory<byte> bytes, string request, string checkpoint,
        StudioRamSearch search, StudioRamBudget? budget, int exitCode,
        StudioRamStructuralCapabilities? contract = null)
    {
        search.Validate(budget);
        contract ??= StudioRamStructuralCapabilities.ForFormat(StudioRamStructuralCapabilities.V1);
        Require(contract.ResultFormat is StudioRamStructuralCapabilities.V1 or StudioRamStructuralCapabilities.V2 && contract.SupportFor(StudioCompilerService.StructuralSearch) == StudioCompilerServiceStatus.Supported);
        bool v2 = contract.ResultFormat == StudioRamStructuralCapabilities.V2;
        StudioRamStructuralReport r = Decode<StudioRamStructuralReport>(bytes, contract.MaximumBytes, v2);
        Require(r.Schema == contract.ResultSchema && r.EvidenceScope == "StructuralHwirAndDeclaredTiming" &&
            r.BudgetScope == "allHwirAddMulOperators" && r.Publication == "NotRun" && r.Verification == "NotRun" &&
            Pin(r.RequestSha256) && r.RequestSha256.Equals(request, StringComparison.OrdinalIgnoreCase) &&
            Pin(r.BirCheckpointSha256) && r.BirCheckpointSha256.Equals(checkpoint, StringComparison.OrdinalIgnoreCase) &&
            Pin(r.SnapshotSha256) && Pin(r.BirSha256) && r.Loop.BirSha256 == r.BirSha256 &&
            r.Loop.MaximumIterations > 0 && r.Loop.MaximumEnabledEdges > 0 && !r.Loop.Phases.IsEmpty &&
            r.Search == search && r.Budget == budget && r.RequestedSelections.SequenceEqual(search.Selections()) &&
            r.Variants.Length == r.StructuralRows.Length && r.Variants.Length + r.Infeasible.Length == r.RequestedSelections.Length &&
            (r.Variants.IsEmpty ? exitCode == 2 : exitCode == 0));
        Metric[] expected = [new("hwirNodes","nodes"), new("operations","operations"), new("registers","registers"),
            new("muxes","muxes"), new("maximumEnabledEdges","enabledEdges"),
            new("declaredInitiationIntervalCeilingEnabledEdges","enabledEdges")];
        Require(r.Objectives.SequenceEqual(expected) && r.Pareto.Direction == "Minimize" &&
            r.Pareto.Objectives.SequenceEqual(expected.Select(x => x.Name)));
        ValidateLayout(r.Loop, r.Banks, r.Fields);
        HashSet<string> pending = r.RequestedSelections.ToHashSet(StringComparer.Ordinal);
        HashSet<string> feasible = new HashSet<string>(StringComparer.Ordinal);
        foreach ((Variant? v, Row? row) in r.Variants.Zip(r.StructuralRows))
        {
            Require(v is not null && row is not null && row.MemoryReservations is null && pending.Remove(v.Selection) && row.Selection == v.Selection &&
                feasible.Add(v.Selection) && ValidVariant(v, r.BirCheckpointSha256, r.BirSha256) && v.Metrics == row.Metrics &&
                row is { HwirNodes: > 0, Muxes: >= 0, PhysicalPhases: > 0, PhysicalOperators: { Add: >= 0, Mul: >= 0 } } &&
                (budget is null || budget.Allows(row.PhysicalOperators)) &&
                v.LogicalMaximumEnabledEdges == r.Loop.MaximumEnabledEdges &&
                row.Timing is { MinimumEnabledEdges: > 0, TimingKind: 0, LaunchPolicy: 0, CompletionProtocol: 0, StallPolicy: 0 } &&
                !string.IsNullOrWhiteSpace(row.Timing.ClockPort) && !string.IsNullOrWhiteSpace(row.Timing.EnablePort) &&
                !string.IsNullOrWhiteSpace(row.Timing.CompletionPort) &&
                row.Timing.MinimumEnabledEdges <= row.Timing.MaximumEnabledEdges &&
                row.Timing.MaximumEnabledEdges == v.PhysicalMaximumEnabledEdges &&
                r.Loop.MatchesPhysicalTiming(row.PhysicalPhases, v.PhysicalMaximumEnabledEdges) &&
                row.DeclaredInitiationIntervalCeilingEnabledEdges == v.PhysicalMaximumEnabledEdges &&
                row.ChannelPools.All(p => p is { Capacity: > 0, Width: > 0, PeakConcurrentIssues: > 0 } &&
                    p.PeakConcurrentIssues <= p.Capacity && p.ChannelIds.Length == p.Capacity &&
                    !p.ChannelIds.Any(string.IsNullOrWhiteSpace)) &&
                row.UnitReservations.All(u => u is { Capacity: > 0, Timing: { ResultLatency: >= 0, Occupancy: > 0, IssueInterval: > 0 } }));
            ValidateReservations(row, null);
        }
        ValidateRefusals(r.Infeasible, pending, budget, v2);
        Require(r.Status == (v2 ? r.ExpectedDisposition().ToString() :
            r.Variants.IsEmpty ? "Infeasible" : "CandidateOnly"));
        Require(pending.Count == 0 && r.Pareto.Selections.IsEmpty == r.Variants.IsEmpty &&
            r.Pareto.Selections.All(feasible.Remove));
        return r;
    }

    private static bool Pin(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);
    private static void Require([System.Diagnostics.CodeAnalysis.DoesNotReturnIf(false)] bool valid)
    {
        if (!valid) throw new InvalidDataException("RAM structural evidence differs from the approved search or negotiated Core contract.");
    }

    internal static void ValidateLayout(LoopWitness loop, ImmutableArray<Bank> banks, ImmutableArray<Field> fields)
    {
        Require(banks.All(b => b is { Elements: > 0, Offset: >= 0, Ordinal: >= 0 } &&
            b.Accesses.All(a => a is not null && a.IsWrite == a.OutputVersion.HasValue)) &&
            fields.All(f => f is { Width: > 0 and <= 64, Ordinal: >= 0 }) &&
            loop.Phases.All(p => p is not null) && loop.Banks.All(b => b is not null));
        ImmutableArray<StudioRamControlPhase> phases = loop.Phases;
        HashSet<string> blocks = phases.Select(p => p.Block).ToHashSet(StringComparer.Ordinal);
        Require(phases.Length is >= 2 and <= 64 &&
            blocks.Count == phases.Length && !blocks.Any(string.IsNullOrWhiteSpace) &&
            blocks.Contains(loop.Entry) && blocks.Contains(loop.Header) &&
            blocks.Contains(loop.Preheader) && blocks.Contains(loop.Latch) &&
            phases.Select(p => p.Phase).SequenceEqual(Enumerable.Range(1, phases.Length)) &&
            phases.All(p => (p.TrueTarget is null || blocks.Contains(p.TrueTarget)) &&
                (p.FalseTarget is null || blocks.Contains(p.FalseTarget))) &&
            banks.Length is >= 1 and <= 4 && banks.Length == loop.Banks.Length &&
            banks.Select(b => b.Target).Distinct(StringComparer.Ordinal).Count() == banks.Length &&
            fields.Select(f => f.Target).Distinct(StringComparer.Ordinal).Count() == fields.Length &&
            !fields.Where((f, index) => f.Ordinal != index || string.IsNullOrWhiteSpace(f.Target)).Any());
        for (int index = 0; index < banks.Length; index++)
        {
            Bank bank = banks[index];
            LoopBank witness = loop.Banks[index];
            Require(bank.Ordinal == index && bank.Elements is >= 2 and <= 16 &&
                System.Numerics.BitOperations.IsPow2(bank.Elements) && !string.IsNullOrWhiteSpace(bank.Target) &&
                bank.Target == witness.Target && bank.InitialVersion >= 0 &&
                witness is { HeaderVersion: >= 0, PreheaderVersion: >= 0, LatchVersion: >= 0, ReadCount: >= 0, WriteCount: >= 0 } &&
                bank.Accesses.All(a => a.Phase >= 1 && a.Phase <= phases.Length && a.InputVersion >= 0 &&
                    a.OutputVersion is not < 0 && !string.IsNullOrWhiteSpace(a.IndexValue) && !string.IsNullOrWhiteSpace(a.DataValue)) &&
                bank.Accesses.Select(a => (a.Phase, a.Order)).Distinct().Count() == bank.Accesses.Length);
        }
        ValidateLoopTopology(loop);
    }

    internal static void ValidateLoopTopology(LoopWitness loop)
    {
        ImmutableArray<StudioRamControlPhase> phases = loop.Phases;
        Require(!phases.IsDefaultOrEmpty && phases.Length <= 64 && !loop.Banks.IsDefaultOrEmpty &&
            loop.Banks.Length <= 4 && loop.Banks.All(b => b is not null) &&
            phases.All(p => p is not null && !string.IsNullOrEmpty(p.Block)));
        Dictionary<string, int> ranks = phases.ToDictionary(p => p.Block, p => p.Phase, StringComparer.Ordinal);
        Require(phases.Select(p => p.Phase).SequenceEqual(Enumerable.Range(1, phases.Length)) &&
            (loop.NestedLoops.IsDefault || !loop.NestedLoops.IsEmpty && loop.NestedLoops.Length < phases.Length));
        LoopWitness[] all = new[] { loop }.Concat(loop.NestedLoops.IsDefault ? [] : loop.NestedLoops).ToArray();
        HashSet<string> headers = new HashSet<string>(StringComparer.Ordinal);
        long segments = 1;
        int previous = 0;
        int capacity = Math.Max(0, 65535 / phases.Length - 1);
        foreach (LoopWitness? item in all)
        {
            Require(item is not null && ranks.TryGetValue(item.Header, out int head) && head > previous &&
                item.Entry == loop.Entry && item.BirSha256 == loop.BirSha256 &&
                !item.Phases.IsDefault && item.Phases.SequenceEqual(phases) &&
                item.MaximumIterations >= 1 && item.MaximumIterations <= capacity &&
                (item.Induction is not { Stride: < 0 } || item.BoundInput is null) &&
                (previous == 0 || item.NestedLoops.IsDefault &&
                 item.MaximumEnabledEdges == 1L + (item.MaximumIterations + 1L) * phases.Length) &&
                !item.Banks.IsDefault && item.Banks.Length == loop.Banks.Length &&
                item.Banks.Select((bank, i) => bank is not null && bank.Target == loop.Banks[i].Target &&
                    bank.ReadCount == loop.Banks[i].ReadCount && bank.WriteCount == loop.Banks[i].WriteCount &&
                    bank.HeaderVersion >= 0 && bank.PreheaderVersion >= 0 && bank.LatchVersion >= 0).All(ok => ok));
            item.Induction?.Validate(item.MaximumIterations, phases.Length);
            Require(ranks.TryGetValue(item.Header, out head) && ranks.TryGetValue(item.Preheader, out int pre) &&
                pre < head && item.Entry == phases[0].Block);
            bool entered = false;
            string? first = null;
            foreach (StudioRamControlPhase phase in phases)
            foreach (string? next in new[] { phase.TrueTarget, phase.FalseTarget })
            {
                if (next is null) continue;
                Require(ranks.TryGetValue(next, out int rank));
                if (rank <= phase.Phase && rank == head)
                {
                    Require(rank != phase.Phase && phase.TrueTarget is not null && phase.TrueTarget != phase.FalseTarget);
                    first ??= phase.Block;
                }
                else if (rank > phase.Phase && rank == head)
                {
                    Require(!entered && phase.Block == item.Preheader);
                    entered = true;
                }
            }
            Require(entered && first == item.Latch && phases[head - 1] is { TrueTarget: not null, FalseTarget: not null });
            StudioRamControlPhase[] latches = phases.Where(p => p.Block != item.Preheader &&
                (p.TrueTarget == item.Header || p.FalseTarget == item.Header)).ToArray();
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            Stack<string> pending = new Stack<string>();
            pending.Push(item.Entry);
            while (pending.TryPop(out string? block))
            {
                if (!seen.Add(block)) continue;
                StudioRamControlPhase phase = phases[ranks[block] - 1];
                if (block != item.Header && phase.TrueTarget is { } yes) pending.Push(yes);
                if (phase.FalseTarget is { } no) pending.Push(no);
            }
            Require(seen.Contains(item.Header) && !latches.Any(p => seen.Contains(p.Block)));
            if (latches.Length == 1) Require(item.LatchBindings.IsDefault);
            else
            {
                Require(!item.LatchBindings.IsDefault && item.LatchBindings.Length == latches.Length);
                for (int i = 0; i < latches.Length; i++)
                    Require(item.LatchBindings[i] is { } binding && binding.Block == latches[i].Block &&
                        !string.IsNullOrEmpty(binding.Increment) && !binding.BankExitVersions.IsDefault &&
                        binding.BankExitVersions.Length == item.Banks.Length && binding.BankExitVersions.All(v => v >= 0));
                Require(item.LatchBindings.Select(b => b.Increment).Distinct(StringComparer.Ordinal).Count() == latches.Length &&
                    item.LatchBindings[0].Increment == item.Increment &&
                    item.LatchBindings[0].BankExitVersions.SequenceEqual(item.Banks.Select(b => b.LatchVersion)));
            }
            previous = head;
            headers.Add(item.Header);
            segments *= item.MaximumIterations + 1L;
            Require(segments <= capacity + 1L);
        }
        Require(loop.MaximumEnabledEdges == 1L + segments * phases.Length &&
            phases.All(p => new[] { p.TrueTarget, p.FalseTarget }.All(next =>
                next is null || ranks.TryGetValue(next, out int rank) && (rank > p.Phase || headers.Contains(next)))));
    }
    internal static void ValidateReservations(Row row, StudioRamStagedPolicy? policy)
    {
        string[] lanes = row.ChannelPools.SelectMany(pool => pool.ChannelIds).ToArray();
        Require(row.ChannelPools.Select(p => (p.Opcode, p.Width, p.Signed)).Distinct().Count() == row.ChannelPools.Length &&
            (policy is not null ? row.ChannelPools.Select(p => p.Opcode).ToHashSet(StringComparer.Ordinal)
                .SetEquals(policy.Registered switch
                {
                    StudioRamRegisteredOperations.None => [],
                    StudioRamRegisteredOperations.Add => ["add"],
                    StudioRamRegisteredOperations.Subtract => ["sub"],
                    StudioRamRegisteredOperations.Multiply => ["mul"],
                    StudioRamRegisteredOperations.AddAndMultiply => ["add", "mul"],
                    _ => throw new InvalidDataException("Unsupported registered operations.")
                }) : row.Selection switch
            {
                "dedicated" => lanes.Length == 0,
                "mul3" => lanes.Length > 0 && row.ChannelPools.All(p => p.Opcode == "mul"),
                _ => row.ChannelPools.Select(p => p.Opcode).ToHashSet(StringComparer.Ordinal).SetEquals(["add", "mul"])
            }));
        StudioRamUnitTiming expectedTiming = policy is not null ? new StudioRamUnitTiming(2, 2, 3) : row.Selection == "mul3" ? new StudioRamUnitTiming(3, 3, 4) : new StudioRamUnitTiming(0, 1, 1);
        Require(lanes.Length == row.UnitReservations.Length && lanes.Length == row.Metrics.SharedUnits &&
            lanes.Distinct(StringComparer.Ordinal).Count() == lanes.Length &&
            lanes.ToHashSet(StringComparer.Ordinal).SetEquals(row.UnitReservations.Select(u => u.UnitId)) &&
            row.UnitReservations.All(u => u.Capacity == 1 && u.Timing == expectedTiming &&
                (u.StructuralMinimumIntraTransactionIssueGapEnabledEdges is not { } gap ||
                    gap >= Math.Max(u.Timing.IssueInterval, u.Timing.Occupancy))));
        if (StudioRamChannelCapacity.Parse(row.Selection) is { } capacity)
            Require(row.ChannelPools is [{ Opcode: "add" } add, { Opcode: "mul" } mul] &&
                add.Capacity == capacity.Add && mul.Capacity == capacity.Mul);
    }

    internal static bool ValidVariant(Variant v, string checkpoint, string bir) =>
        v.BirCheckpointSha256 == checkpoint && v.BirSha256 == bir && Pin(v.ArchitectureCheckpointSha256) &&
        Pin(v.HwirCheckpointSha256) && Pin(v.HwirSha256) && v.RtlSha256 is null &&
        !v.ArchitectureCheckpointSha256.Equals(v.HwirCheckpointSha256, StringComparison.OrdinalIgnoreCase) &&
        !v.ArchitectureCheckpointSha256.Equals(checkpoint, StringComparison.OrdinalIgnoreCase) &&
        !v.HwirCheckpointSha256.Equals(checkpoint, StringComparison.OrdinalIgnoreCase) &&
        v.LogicalMaximumEnabledEdges > 0 && v.PhysicalMaximumEnabledEdges > 0 &&
        v.Metrics.BirSha256 == bir && v.Metrics.HwirSha256 == v.HwirSha256 &&
        v.Metrics.SharedOpcode == (v.Selection == "dedicated" ? null : v.Selection) &&
        v.Metrics is { Operations: >= 0, Registers: >= 0, SharedUnits: >= 0, OperandMuxes: >= 0 };

    public sealed record Usage(string Selection, StudioRamBudget Operators);
    public sealed record BudgetResult(string Schema, string Status, string RequestSha256, string SnapshotSha256,
        StudioRamBudget RequestedBudget, StudioRamSearch? CapacitySearch, ImmutableArray<string>? RequestedChannels,
        string BirCheckpointSha256, string BirSha256, ImmutableArray<Variant> Variants, ImmutableArray<Usage> Achieved,
        ImmutableArray<Refusal> Infeasible, string Publication, string Verification);

    // Legacy budget responses carry operator counts, but no structural front or independent target evidence.
    public static BudgetResult ReadBudget(ReadOnlyMemory<byte> bytes, string request, string checkpoint,
        StudioRamBudget budget, StudioRamSearch? search, ImmutableArray<string>? channels, int exitCode)
    {
        Require(budget is { Add: >= 0, Mul: >= 0 } && (search is null) != (channels is null));
        search?.Validate(budget);
        BudgetResult r = Decode<BudgetResult>(bytes, 8388608);
        Require(r.Schema == "circuitweave.ram-budget-exploration/v1" && r.Publication == "NotRun" &&
            r.Verification == "NotRun" && r.RequestedBudget == budget && r.CapacitySearch == search &&
            Pin(r.RequestSha256) && r.RequestSha256.Equals(request, StringComparison.OrdinalIgnoreCase) &&
            Pin(r.BirCheckpointSha256) && r.BirCheckpointSha256.Equals(checkpoint, StringComparison.OrdinalIgnoreCase) &&
            Pin(r.SnapshotSha256) && Pin(r.BirSha256) && r.Achieved.Length == r.Variants.Length &&
            (r.Variants.IsEmpty ? exitCode == 2 && r.Status == "Infeasible" : exitCode == 0 && r.Status == "CandidateOnly"));
        HashSet<string> pending;
        if (channels is { } list)
        {
            Require(!list.IsDefaultOrEmpty && list.Length <= 256 && r.RequestedChannels is { } actual &&
                actual.SequenceEqual(list) && list.All(s => StudioRamChannelCapacity.Parse(s) is not null));
            pending = new(["dedicated", "add,mul", "mul3", .. list], StringComparer.Ordinal);
            Require(pending.Count == list.Length + 3);
        }
        else
        {
            Require(r.RequestedChannels is null);
            pending = search!.Selections().ToHashSet(StringComparer.Ordinal);
        }
        Require(pending.Count == r.Variants.Length + r.Infeasible.Length);
        foreach ((Variant? variant, Usage? usage) in r.Variants.Zip(r.Achieved))
            Require(variant is not null && usage is not null && pending.Remove(variant.Selection) &&
                usage.Selection == variant.Selection && ValidVariant(variant, r.BirCheckpointSha256, r.BirSha256) &&
                usage.Operators is { Add: >= 0, Mul: >= 0 } && r.RequestedBudget.Allows(usage.Operators));
        ValidateRefusals(r.Infeasible, pending, budget);
        Require(pending.Count == 0);
        return r;
    }

    private static void ValidateRefusals(ImmutableArray<Refusal> refusals, HashSet<string> pending, StudioRamBudget? budget, bool v2 = false)
    {
        foreach (Refusal? refusal in refusals)
            Require(refusal is not null && pending.Remove(refusal.Selection) && !string.IsNullOrWhiteSpace(refusal.Reason) &&
                (refusal.Required is null ? (refusal.ReasonCode == "channelUnavailable" || v2 && refusal.ReasonCode == "searchExhausted") && !refusal.IsLowerBound && refusal.Available is null :
                 budget is not null && refusal.Available == budget && !budget.Allows(refusal.Required) &&
                 refusal.Required is { Add: >= 0, Mul: >= 0 } &&
                 refusal.ReasonCode == (refusal.IsLowerBound ? "plannedMinimumExceeded" : "hwirBudgetExceeded")));
    }
}
