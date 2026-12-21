using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CircuitWeave.Studio.Integration;

public sealed record StudioRamIntent(ImmutableArray<string> Policies, StudioRamBudget? Budget = null,
    int? MaximumEnabledEdges = null, int? MaximumInitiationInterval = null)
{
    public string IntentSha256()
    {
        Validate();
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = "circuitweave.ram-parent-intent/v1",
            executionModel = "TransactionFsm",
            timingUnit = "enabledEdges",
            requestedSelections = Policies,
            operatorBudget = Budget is null ? null : new { add = Budget.Add, mul = Budget.Mul },
            maximumEnabledEdges = MaximumEnabledEdges,
            maximumInitiationInterval = MaximumInitiationInterval
        });
        return Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes));
    }

    public void Validate()
    {
        if (Policies.IsDefaultOrEmpty || Policies.Length is < 4 or > 259 || !Policies.Take(3).SequenceEqual(["dedicated", "add,mul", "mul3"]) || Policies.Distinct(StringComparer.Ordinal).Count() != Policies.Length ||
            Policies.Any(p => StudioRamStagedPolicy.Parse(p) is null && StudioRamChannelCapacity.Parse(p) is null &&
                p is not ("dedicated" or "add,mul" or "mul3")) ||
            Budget is { Add: < 0 } or { Mul: < 0 } || MaximumEnabledEdges is <= 0 || MaximumInitiationInterval is <= 0)
            throw new InvalidDataException("Invalid explicit RAM intent.");
        string[] tail = Policies.Skip(3).ToArray();
        if (!tail.SequenceEqual(tail.Where(p => StudioRamChannelCapacity.Parse(p) is not null).Concat(tail.Where(p => StudioRamStagedPolicy.Parse(p) is not null))))
            throw new InvalidDataException("RAM channels must precede staged policies.");
    }
    public string Argument() { Validate(); return string.Join("/", Policies.Skip(3)); }
}

public sealed record StudioRamMemoryReservation(int Bank, string Target, int ReadPorts, int WritePorts,
    int ReadCaptures, int PeakWriteLanes, int MaximumReadCycles);
public sealed record StudioRamDeclaredTiming(int MaximumEnabledEdges, int InitiationInterval);
public sealed record StudioRamAtomicWriteDemand(int Bank, int Phase, int Required, int Available);
public sealed record StudioRamRefusalV3(string Selection, string Reason, string ReasonCode,
    StudioRamBudget? Required, StudioRamBudget? Available, bool IsLowerBound,
    StudioRamDeclaredTiming? Timing, StudioRamAtomicWriteDemand? AtomicWriteDemand);

public sealed record StudioRamStructuralReportV3(string Schema, string Status, ImmutableArray<string> ReasonCodes,
    string RequestSha256, string SnapshotSha256, string BirCheckpointSha256, string BirSha256,
    ImmutableArray<string> RequestedSelections, StudioRamBudget? Budget, string ExecutionModel, string TimingUnit,
    int? MaximumEnabledEdges, int? MaximumInitiationInterval, StudioRamStructuralReport.LoopWitness Loop,
    ImmutableArray<StudioRamStructuralReport.Bank> Banks, ImmutableArray<StudioRamStructuralReport.Field> Fields,
    ImmutableArray<StudioRamStructuralReport.Variant> Variants, ImmutableArray<StudioRamStructuralReport.Row> StructuralRows,
    StudioRamStructuralReport.Front Pareto, ImmutableArray<StudioRamStructuralReport.Metric> Objectives,
    ImmutableArray<StudioRamRefusalV3> Rejected, string EvidenceScope, string BudgetScope, string Verification,
    string Publication, string TargetMeasurements, StudioRamCompilerMetrics? Compiler, StudioRamStoreMetrics Store)
{
    internal static void ValidateRow(StudioRamStructuralReport.Row row, StudioRamStructuralReport.LoopWitness loop,
        IReadOnlyList<StudioRamStructuralReport.Bank> banks)
    {
        StudioRamStagedPolicy? policy = StudioRamStagedPolicy.Parse(row.Selection);
        if (!(row.Metrics is { Operations: >= 0, Registers: >= 0, SharedUnits: >= 0, OperandMuxes: >= 0 } &&
            row.Metrics.BirSha256 == loop.BirSha256 && row.Metrics.HwirSha256 is { Length: 64 } hwir &&
            hwir.All(char.IsAsciiHexDigitLower) &&
            row.Metrics.SharedOpcode == (row.Selection == "dedicated" ? null : row.Selection) &&
            row.HwirNodes > 0 && row.Muxes >= 0 &&
            row.PhysicalOperators is { Add: >= 0, Mul: >= 0 } &&
            row.HwirNodes >= (long)row.Metrics.Operations + row.Metrics.Registers + row.Muxes &&
            row.Metrics.Operations >= (long)row.PhysicalOperators.Add + row.PhysicalOperators.Mul &&
            row.Timing is { TimingKind: 0, LaunchPolicy: 0, CompletionProtocol: 0, StallPolicy: 0,
                CompletionPort: "out_valid", MinimumEnabledEdges: > 0 } &&
            !string.IsNullOrWhiteSpace(row.Timing.ClockPort) && !string.IsNullOrWhiteSpace(row.Timing.EnablePort) &&
            row.Timing.MinimumEnabledEdges <= row.Timing.MaximumEnabledEdges &&
            loop.MatchesPhysicalTiming(row.PhysicalPhases, row.Timing.MaximumEnabledEdges) &&
            row.DeclaredInitiationIntervalCeilingEnabledEdges == row.Timing.MaximumEnabledEdges &&
            !row.ChannelPools.IsDefault && !row.UnitReservations.IsDefault &&
            row.ChannelPools.All(p => p is { Width: > 0, Capacity: > 0, PeakConcurrentIssues: > 0 } &&
                p.PeakConcurrentIssues <= p.Capacity && !p.ChannelIds.IsDefault &&
                p.ChannelIds.Length == p.Capacity && !p.ChannelIds.Any(string.IsNullOrWhiteSpace)) &&
            row.UnitReservations.All(u => u is { Capacity: > 0, Timing.Occupancy: > 0, Timing.IssueInterval: > 0 }) &&
            (policy?.WritePorts is null) == (row.MemoryReservations is null) &&
            (row.MemoryReservations is null || row.MemoryReservations is { IsDefault: false } memory &&
                memory.Length == banks.Count && memory.Select((m, n) => m is not null && m.Bank == n &&
                    m.Target == banks[n].Target && m.ReadPorts == 1 && m.WritePorts == policy!.WritePorts &&
                    m.ReadCaptures >= 0 && m.MaximumReadCycles >= 0 &&
                    m.PeakWriteLanes >= 0 && m.PeakWriteLanes <= m.WritePorts).All(valid => valid))))
            throw new InvalidDataException("RAM structural row differs from its allocation or timing contract.");
        StudioRamStructuralReport.ValidateReservations(row, policy);
    }

    public StudioRamDisposition Disposition() =>
        Enum.TryParse<StudioRamDisposition>(Status, false, out StudioRamDisposition value) &&
        value != StudioRamDisposition.LegacyNoCandidate && value.ToString() == Status && Enum.IsDefined(value)
            ? value : throw new InvalidDataException("Unknown structural v3 disposition.");

    public static StudioRamStructuralReportV3 Read(ReadOnlyMemory<byte> bytes, string request, string checkpoint,
        StudioRamIntent intent, int exitCode)
    {
        intent.Validate();
        StudioRamStructuralReportV3 r = StudioRamStructuralReport.Decode<StudioRamStructuralReportV3>(bytes, 8388608);
        static bool Pin(string? s) => s is { Length: 64 } && s.All(char.IsAsciiHexDigitLower);
        static void Require(bool ok)
        {
            if (!ok) throw new InvalidDataException("RAM v3 report differs from the approved intent or contract.");
        }
        if (r.Loop is null || r.Pareto is null || r.Variants.IsDefault || r.StructuralRows.IsDefault ||
            r.Rejected.IsDefault || r.Banks.IsDefault || r.Fields.IsDefault || r.RequestedSelections.IsDefault ||
            r.Objectives.IsDefault || r.ReasonCodes.IsDefault || r.Pareto.Selections.IsDefault || r.Pareto.Objectives.IsDefault)
            throw new InvalidDataException("Incomplete structural v3 inventory.");
        Require(r.Schema == "circuitweave.ram-structural-exploration/v3" && r.ExecutionModel == "TransactionFsm" &&
            r.TimingUnit == "enabledEdges" && r.MaximumEnabledEdges == intent.MaximumEnabledEdges &&
            r.MaximumInitiationInterval == intent.MaximumInitiationInterval && r.Budget == intent.Budget &&
            Pin(request) && Pin(checkpoint) && r.RequestSha256 == request && r.BirCheckpointSha256 == checkpoint && Pin(r.SnapshotSha256) && Pin(r.BirSha256) &&
            r.EvidenceScope == "StructuralHwirAndDeclaredTiming" && r.BudgetScope == "allHwirAddMulOperators" &&
            r.Verification == "NotRun" && r.Publication == "NotRun" && r.TargetMeasurements == "NotRun" &&
            r.RequestedSelections.SequenceEqual(intent.Policies) && r.Variants.Length == r.StructuralRows.Length &&
            r.Variants.Length + r.Rejected.Length == intent.Policies.Length && exitCode == (r.Variants.IsEmpty ? 2 : 0));
        Require(r.Loop.BirSha256 == r.BirSha256 && r.Loop.MaximumIterations > 0 &&
            r.Variants.All(v => v is not null) && r.StructuralRows.All(row => row is not null &&
                !row.ChannelPools.IsDefault && !row.UnitReservations.IsDefault &&
                row.ChannelPools.All(p => p is not null) && row.UnitReservations.All(u => u is not null) &&
                (row.MemoryReservations is null || row.MemoryReservations is { IsDefault: false } memory &&
                    memory.All(m => m is not null))) &&
            r.Rejected.All(item => item is not null));
        StudioRamStructuralReport.ValidateLayout(r.Loop, r.Banks, r.Fields);
        Dictionary<string, int> pending = intent.Policies.Select((selection, ordinal) => (selection, ordinal))
            .ToDictionary(item => item.selection, item => item.ordinal, StringComparer.Ordinal);
        int previous = -1;
        foreach ((StudioRamStructuralReport.Variant? v, StudioRamStructuralReport.Row? row) in r.Variants.Zip(r.StructuralRows))
        {
            previous = ConsumeInOrder(pending, v.Selection, previous);
            ValidateRow(row, r.Loop, r.Banks);
            Require(StudioRamStructuralReport.ValidVariant(v, checkpoint, r.BirSha256) &&
                v.LogicalMaximumEnabledEdges == r.Loop.MaximumEnabledEdges &&
                row.Timing.MaximumEnabledEdges == v.PhysicalMaximumEnabledEdges &&
                row.Selection == v.Selection &&
                Pin(v.ArchitectureCheckpointSha256) && Pin(v.HwirCheckpointSha256) && Pin(v.HwirSha256) &&
                v.Metrics == row.Metrics &&
                (intent.Budget is null || intent.Budget.Allows(row.PhysicalOperators)) &&
                (intent.MaximumEnabledEdges is null || row.Timing.MaximumEnabledEdges <= intent.MaximumEnabledEdges) &&
                (intent.MaximumInitiationInterval is null || row.DeclaredInitiationIntervalCeilingEnabledEdges <= intent.MaximumInitiationInterval));
        }
        previous = -1;
        foreach (StudioRamRefusalV3 rejection in r.Rejected)
        {
            previous = ConsumeInOrder(pending, rejection.Selection, previous);
            Require(!string.IsNullOrWhiteSpace(rejection.Reason));
            Require(rejection.ReasonCode switch
            {
                "atomicWriteLanesExceeded" => rejection.AtomicWriteDemand is { Required: > 0, Available: > 0 } a && a.Required > a.Available && a.Bank >= 0 &&
                    a.Bank < r.Banks.Length && a.Phase > 0 && a.Phase <= r.Loop.Phases.Length &&
                    a.Available == StudioRamStagedPolicy.Parse(rejection.Selection)?.WritePorts &&
                    rejection is { Timing: null, Required: null, Available: null, IsLowerBound: false },
                "declaredTimingExceeded" => rejection.Timing is { MaximumEnabledEdges: > 0, InitiationInterval: > 0 } t &&
                    t.InitiationInterval == t.MaximumEnabledEdges &&
                    (t.MaximumEnabledEdges > intent.MaximumEnabledEdges || t.InitiationInterval > intent.MaximumInitiationInterval) &&
                    rejection is { AtomicWriteDemand: null, Required: null, Available: null, IsLowerBound: false },
                "channelUnavailable" or "searchExhausted" => rejection.Required is null && rejection.Available is null && rejection.Timing is null && rejection.AtomicWriteDemand is null && !rejection.IsLowerBound,
                "plannedMinimumExceeded" or "hwirBudgetExceeded" => intent.Budget is not null && rejection.Available == intent.Budget &&
                    rejection.Required is { Add: >= 0, Mul: >= 0 } required && !intent.Budget.Allows(required) &&
                    rejection.IsLowerBound == (rejection.ReasonCode == "plannedMinimumExceeded") && rejection.Timing is null && rejection.AtomicWriteDemand is null,
                _ => false
            });
        }
        string[] codes = r.Rejected.Select(x => x.ReasonCode).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        string status = !r.Variants.IsEmpty ? "CandidateFound" : codes.Contains("searchExhausted") ? "SearchExhausted" :
            codes.Length > 1 ? "MixedRejections" : codes.SingleOrDefault() switch
            {
                "atomicWriteLanesExceeded" => "AtomicWriteLanesExceeded", "declaredTimingExceeded" => "DeclaredTimingExceeded",
                "channelUnavailable" => "ChannelUnavailable", "plannedMinimumExceeded" => "LowerBoundExceeded",
                "hwirBudgetExceeded" => "MeasuredBudgetExceeded", _ => "SearchExhausted"
            };
        StudioRamStructuralReport.Metric[] objectives = new StudioRamStructuralReport.Metric[] { new("hwirNodes","nodes"), new("operations","operations"),
            new("registers","registers"), new("muxes","muxes"), new("maximumEnabledEdges","enabledEdges"),
            new("declaredInitiationIntervalCeilingEnabledEdges","enabledEdges") };
        Require(pending.Count == 0 && r.Status == status && r.ReasonCodes.SequenceEqual(codes) &&
            r.Objectives.SequenceEqual(objectives) && r.Pareto.Direction == "Minimize" &&
            r.Pareto.Objectives.SequenceEqual(objectives.Select(x => x.Name)) &&
            r.Pareto.Selections.Distinct(StringComparer.Ordinal).Count() == r.Pareto.Selections.Length &&
            r.Pareto.Selections.All(s => r.Variants.Any(v => v.Selection == s)) &&
            r.Pareto.Selections.IsEmpty == r.Variants.IsEmpty);
        Require(MatchesFront(r.StructuralRows, r.Pareto.Selections) &&
            (r.Compiler is null || r.Compiler is { Extractions: >= 0, FreshPlans: >= 0, PlanRevalidations: >= 0,
                Materializations: >= 0, ReplayMaterializations: >= 0, EnvelopeDecodes: >= 0, ReusedEnvelopeDecodes: >= 0 }) &&
            r.Store is { ManifestOpens: >= 0, ManifestBytesRead: >= 0, LocalWrites: >= 0, LocalBytesWritten: >= 0,
                IntegrityValidations: >= 0, IndexedQueries: >= 0, RetainedReads: >= 0, DiscoveredEntries: >= 0 });
        return r;
    }

    internal static int ConsumeInOrder(Dictionary<string, int> pending, string selection, int previousOrdinal)
    {
        if (string.IsNullOrEmpty(selection) || !pending.Remove(selection, out int ordinal) ||
            ordinal <= previousOrdinal)
            throw new InvalidDataException("RAM selection inventory differs from the approved order.");
        return ordinal;
    }

    internal static int[] StructuralCosts(StudioRamStructuralReport.Row row) =>
        [row.HwirNodes, row.Metrics.Operations, row.Metrics.Registers, row.Muxes,
            row.Timing.MaximumEnabledEdges, row.DeclaredInitiationIntervalCeilingEnabledEdges];

    // Both live and reopened inventories are bounded to 259 validated rows.
    internal static bool MatchesFront(IReadOnlyList<StudioRamStructuralReport.Row> rows,
        ImmutableArray<string> selections)
    {
        if (selections.IsDefault || selections.Length > rows.Count || rows.Count > 259) return false;
        static bool Dominates(int[] x, int[] y)
        {
            bool better = false;
            for (int i = 0; i < x.Length; i++)
            {
                if (x[i] > y[i]) return false;
                better |= x[i] < y[i];
            }
            return better;
        }
        int[][] costs = rows.Select(StructuralCosts).ToArray();
        int next = 0;
        for (int i = 0; i < rows.Count; i++)
        {
            if (costs.Any(other => Dominates(other, costs[i]))) continue;
            if (next >= selections.Length || selections[next++] != rows[i].Selection) return false;
        }
        return next == selections.Length;
    }
}

public sealed class StudioRamStructuralCapabilitiesV3
{
    private StudioRamStructuralCapabilitiesV3() { }
    public ImmutableArray<string> StagedPolicies => Policies;
    public int MaximumSelections => Contract.GetProperty("maximumPairs").GetInt32() +
        Contract.GetProperty("baseSelections").GetArrayLength();
    private static readonly ImmutableArray<string> Policies = (from ports in Enumerable.Range(0, 5)
                        from operation in new[] { "", "reg-add", "reg-sub", "reg-mul", "reg-add,mul" }
                        where ports != 0 || operation.Length != 0
                        select "v1-" + (ports == 0 ? operation : $"r1w{ports}" + (operation.Length == 0 ? "" : "+" + operation)))
            .ToImmutableArray();
    private static readonly JsonElement Contract = JsonSerializer.SerializeToElement(new
        {
            schema = "circuitweave.ram-structural-capabilities/v3",
            resultSchema = "circuitweave.ram-structural-exploration/v3",
            resultFormat = "ram-structural-v3", stopAfter = "hwir", maximumBytes = 8388608,
            maximumPairs = 256, maximumSeconds = 300, baseSelections = new[] { "dedicated", "add,mul", "mul3" },
            stagedPolicies = Policies, channelPattern = "addN,mulM", selectionSeparator = "/",
            executionModel = "TransactionFsm", timingUnit = "enabledEdges",
            bounds = new[] { "--ram-max-edges", "--ram-max-ii", "--ram-operator-budget" },
            searchResume = "Bir", budgetPublication = false, verification = "NotRun",
            stagedStops = new { architecture = "temporal", stopAfter = new[] { "architecture", "hwir" },
                resultSchema = "circuitweave.memory-stage-result/v1", publication = "NotRun" },
            registeredTiming = new { resultLatency = 2, occupancy = 2, issueInterval = 3 },
            splitMultiplyTiming = new { resultLatency = 3, occupancy = 3, issueInterval = 4 },
            storage = "RegisterBank", targetMeasurements = "NotRun",
            stagedPublication = new { resultFormat = "ram-compilation-v2",
                resultSchema = "circuitweave.ram-compilation-result/v2", architecture = "temporal",
                resume = new[] { "Architecture", "Hwir" }, rtl = "CandidateOnly",
                allocation = "circuitweave.ram-allocation/v2", lineage = "circuitweave.ram-architecture-lineage/v2" }
        });

    // This is the digest of Studio's complete expected contract, never a producer receipt.
    public static string ContractSha256 { get; } = Convert.ToHexStringLower(
        System.Security.Cryptography.SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(Contract)));

    public StudioCompilerServiceStatus SupportFor(StudioCompilerService service) => service switch
    {
        StudioCompilerService.MemoryPortConstraints or StudioCompilerService.RegisteredUnits or
        StudioCompilerService.AllocationLineage or StudioCompilerService.ExactHwirResume or
        StudioCompilerService.CandidatePublication or StudioCompilerService.RtlEmission =>
            StudioCompilerServiceStatus.Supported,
        _ => StudioRamStructuralCapabilities.ForFormat(StudioRamStructuralCapabilities.V3).SupportFor(service)
    };
    public static StudioRamStructuralCapabilitiesV3 Read(ReadOnlyMemory<byte> bytes)
    {
        if (bytes.Length is < 1 or > 16384) throw new InvalidDataException("Invalid RAM capabilities size.");
        using JsonDocument doc = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 8, AllowDuplicateProperties = false });
        if (!JsonElement.DeepEquals(doc.RootElement, Contract))
            throw new InvalidDataException("Unsupported RAM v3 capabilities.");
        return new();
    }
}

public sealed record StudioRamCompilerMetrics(long Extractions, long FreshPlans, long PlanRevalidations,
    long Materializations, long ReplayMaterializations, long EnvelopeDecodes, long ReusedEnvelopeDecodes);
public sealed record StudioRamStoreMetrics(long ManifestOpens, long ManifestBytesRead, long LocalWrites,
    long LocalBytesWritten, long IntegrityValidations, long IndexedQueries, long RetainedReads, long DiscoveredEntries);
