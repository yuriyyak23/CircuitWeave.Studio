using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.ToolProviders.External;

namespace CircuitWeave.Studio.Integration;

// Only an approved run supplies these pins. The result reader alone cannot
// establish membership of an artifact in the workspace about to be committed.
public sealed class CSharpHlsScheduledPublication
{
    private readonly StudioCSharpHlsTransitionExpectedV1 expected;
    private readonly string rootId;
    private readonly byte[] stdout;
    private readonly string manifest;
    private readonly JsonElement requestToolchain;
    private readonly byte[]? approvedConstraints;
    private readonly string? approvedConstraintsSha256;
    private readonly List<JsonElement> mappingRoots = [];
    private readonly Dictionary<string, string> outputByRoot = new(StringComparer.Ordinal);
    private readonly Dictionary<string,int> additionalPorts = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ((int Width, string Signedness)[] Inputs,
        (int Width, string Signedness) Output)> rootInterfaces = new(StringComparer.Ordinal);
    private readonly int primaryWidth;

    public string ManifestSha256 => manifest;

    public CSharpHlsScheduledPublication(ReadOnlyMemory<byte> request, string requestSha256,
        string captureSha256, string imageSha256, string sourceSha256, ReadOnlyMemory<byte> schedule,
        string scheduleSha256, bool emitRtl, int exitCode, ReadOnlyMemory<byte> response,
        string stdoutSha256, string manifestSha256)
    {
        if (exitCode != 0 || response.Length is < 1 or > CSharpHlsTransitionResultReader.MaximumStdoutBytes ||
            schedule.Length is < 1 or > 1024 * 1024 ||
            request.Length is < 1 or > StudioCSharpHlsRequestCaptureScope.MaximumRequestBytes)
            throw new InvalidDataException("Invalid scheduled run or byte bounds.");
        stdout = response.ToArray();
        if (!Same(Convert.ToHexString(SHA256.HashData(stdout)), stdoutSha256))
            throw new InvalidDataException("Scheduled stdout differs from the host capture.");
        manifest = manifestSha256;
        request = request.ToArray();
        using JsonDocument document = JsonDocument.Parse(request, new JsonDocumentOptions { MaxDepth = 32, AllowDuplicateProperties = false });
        JsonElement input = document.RootElement;
        requestToolchain = input.GetProperty("toolchain").Clone();
        if (!Same(input.GetProperty("captureSha256").GetString(), captureSha256))
            throw new InvalidDataException("Scheduled request is not bound to the selected capture.");
        JsonElement companion = input.GetProperty("companion");
        string companionPin = companion.GetProperty("sha256").GetString()!;
        if (companion.GetProperty("base64").GetString() is not { Length: > 0 and <= 1_400_000 } encoded)
            throw new InvalidDataException("Invalid scheduled companion size.");
        using JsonDocument payload = JsonDocument.Parse(Convert.FromBase64String(encoded), new JsonDocumentOptions { MaxDepth = 16, AllowDuplicateProperties = false });
        string snapshot = payload.RootElement.GetProperty("snapshotSha256").GetString()!;
        string pin = requestSha256.ToLowerInvariant();
        StudioCSharpHlsRequestEnvelopeV1 envelope = CSharpHlsRequestEnvelopeReader.Read(request,
            new(StudioCSharpHlsCaptureRequestForm.Scalar, pin, companionPin, snapshot));
        rootId = envelope.SelectedRootId ?? throw new InvalidDataException("Scheduled root is not uniquely bound.");
        Dictionary<string, JsonElement> roots = payload.RootElement.GetProperty("roots").EnumerateArray()
            .ToDictionary(r => r.GetProperty("rootId").GetString()!, StringComparer.Ordinal);
        JsonElement primary = roots[rootId];
        mappingRoots.Add(primary.Clone());
        rootInterfaces.Add(rootId, RootInterface(primary));
        primaryWidth = primary.GetProperty("resultWidth").GetInt32();
        byte[] frozen = schedule.ToArray();
        using JsonDocument retained = JsonDocument.Parse(frozen, new JsonDocumentOptions { MaxDepth = 12, AllowDuplicateProperties = false });
        if (!Same(Convert.ToHexString(SHA256.HashData(frozen)), scheduleSha256) ||
            !Same(retained.RootElement.GetProperty("requestSha256").GetString(), pin))
            throw new InvalidDataException("Approved schedule input differs from its digest or request.");
        bool constraintsOnly = retained.RootElement.TryGetProperty("schema", out JsonElement inputSchema) &&
            inputSchema.ValueKind == JsonValueKind.String &&
            inputSchema.GetString() == "circuitweave.schedule-constraints/v1" &&
            (!retained.RootElement.TryGetProperty("certificate", out JsonElement inputCertificate) ||
             inputCertificate.ValueKind == JsonValueKind.Null);
        if (retained.RootElement.TryGetProperty("additionalResults", out JsonElement results) &&
            results.ValueKind != JsonValueKind.Null)
        {
            HashSet<string> selected = new HashSet<string>(StringComparer.Ordinal) { rootId };
            if (results.GetArrayLength() is < 1 or > 15) throw new InvalidDataException("Invalid result count.");
            foreach (JsonElement row in results.EnumerateArray())
            {
                string id = row.GetProperty("rootId").GetString() ?? throw new InvalidDataException("Missing root.");
                if (!selected.Add(id) || !roots.TryGetValue(id, out JsonElement companionRoot) ||
                    row.GetProperty("resetBits").GetString()?.Length != companionRoot.GetProperty("resultWidth").GetInt32() ||
                    row.GetProperty("outputPort").GetString() is not { Length: > 0 } port ||
                    !additionalPorts.TryAdd(port, companionRoot.GetProperty("resultWidth").GetInt32()))
                    throw new InvalidDataException("Additional scheduled result contradicts the captured companion set.");
                outputByRoot.Add(id, port);
                rootInterfaces.Add(id, RootInterface(companionRoot));
                mappingRoots.Add(companionRoot.Clone());
            }
        }
        expected = new(StudioCSharpHlsTransitionProfile.Scheduled, pin, snapshot, companionPin,
            imageSha256.ToLowerInvariant(), sourceSha256.ToLowerInvariant(), captureSha256.ToLowerInvariant(),
            null, null, emitRtl)
        {
            RetainedSchedule = constraintsOnly ? null : frozen,
            ScheduleSha256 = constraintsOnly ? null : scheduleSha256.ToLowerInvariant()
        };
        approvedConstraints = constraintsOnly ? frozen : null;
        approvedConstraintsSha256 = constraintsOnly ? scheduleSha256.ToLowerInvariant() : null;
    }

    public StudioWorkspaceSession Bind(StudioWorkspaceSession session)
    {
        CompiledDesignCatalog? catalog = session.DesignCatalog ?? CompiledDesignCatalog.Project(session);
        if (session.SourceInventory is null || session.CapturedSourceTexts is not { Count: > 0 } ||
            catalog is null || !Same(session.ProjectManifestSha256, manifest) ||
            !Same(catalog.ManifestSha256, manifest) || catalog.DesignIndexArtifact is not { } index ||
            catalog.Designs is not [var design] || design.RootId != rootId || design.Key != catalog.DefaultDesign ||
            !Same(catalog.CoreSnapshotSha256, expected.CoreSnapshotSha256) ||
            !Same(catalog.CompanionSha256, expected.CompanionSha256))
            throw new InvalidDataException("Scheduled manifest, index or root differs from the approved run.");

        StudioArtifactInspection Find(string id, StudioArtifactKind kind)
        {
            StudioArtifactInspection[] matches = session.Artifacts.Where(a => a.Artifact.Id == id && a.Artifact.Kind == kind).Take(2).ToArray();
            return matches is [var match] ? match : throw new InvalidDataException("Missing or ambiguous artifact " + id);
        }
        StudioArtifactInspection provenance = Find("transition-provenance", StudioArtifactKind.CandidateRunProvenance);
        byte[] bytes = CSharpHlsVerifiedPublicationArtifact.Read(session, provenance,
            CSharpHlsTransitionResultReader.MaximumProvenanceBytes, provenance.ActualSha256!);
        using JsonDocument response = JsonDocument.Parse(stdout, new JsonDocumentOptions { MaxDepth = 32, AllowDuplicateProperties = false });
        JsonElement resultRoot = response.RootElement;
        bool versioned = resultRoot.TryGetProperty("schema", out JsonElement schema) &&
            schema.ValueKind == JsonValueKind.String && schema.ValueEquals("circuitweave.csharp-hls-compilation-result/v1");
        if (!versioned && resultRoot.TryGetProperty("schema", out _))
            throw new InvalidDataException("Unsupported scheduled compilation schema.");
        if (versioned) CSharpHlsTransitionResultReader.ValidateCompilationV1(resultRoot);
        string? returnedScheduleSha = response.RootElement.TryGetProperty("scheduleSha256", out JsonElement responseSchedule) &&
            responseSchedule.ValueKind == JsonValueKind.String ? responseSchedule.GetString() : null;
        string? returnedConstraintsSha = response.RootElement.TryGetProperty("constraintsSha256", out JsonElement responseConstraints) &&
            responseConstraints.ValueKind == JsonValueKind.String ? responseConstraints.GetString() : null;
        string scheduleArtifactSha = approvedConstraints is null
            ? expected.ScheduleSha256 ?? throw new InvalidDataException("The approved retained schedule pin is missing.")
            : Digest(returnedScheduleSha)
                ? returnedScheduleSha! : throw new InvalidDataException("Resumed result omits the produced retained schedule pin.");
        if (approvedConstraints is not null &&
            (!Same(returnedConstraintsSha, approvedConstraintsSha256) ||
             !versioned))
            throw new InvalidDataException("Resumed result does not bind the approved constraints separately from its returned schedule.");
        StudioArtifactInspection scheduleInspection = Find("retained-schedule", StudioArtifactKind.CandidateRunProvenance);
        byte[] retainedSchedule = CSharpHlsVerifiedPublicationArtifact.Read(session, scheduleInspection,
            1024 * 1024, scheduleArtifactSha);
        StudioCSharpHlsTransitionExpectedV1 verifiedExpected = approvedConstraints is null ? expected : expected with
        {
            RetainedSchedule = retainedSchedule,
            ScheduleSha256 = scheduleArtifactSha
        };
        StudioCSharpHlsTransitionResultV1 result = versioned
            ? CSharpHlsTransitionResultReader.ReadCore(0, stdout, bytes, verifiedExpected,
                ValidateCompilationResultV1(session, catalog, resultRoot, provenance, scheduleArtifactSha))
            : CSharpHlsTransitionResultReader.Read(0, stdout, bytes, verifiedExpected);
        if (result.PublicationStatus != StudioCSharpHlsTransitionPublicationStatus.CandidateOnly ||
            result.EvidenceStatus != StudioCSharpHlsTransitionEvidenceStatus.ProvenancePinsMatched ||
            design.Hwir?.ArtifactId != "transition-design" || !Same(design.Hwir.RawSha256, result.HwirSha256) ||
            design.Rtl?.ArtifactId != (expected.ManagedRtlRequested ? "transition-rtl" : null) ||
            !string.Equals(design.Rtl?.RawSha256, result.RtlSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Scheduled publication is blocked or contradicts the indexed artifacts.");
        string prefix = "snapshots/" + result.StudioSnapshotSha256 + "/";
        if (!provenance.Artifact.RelativePath.StartsWith(prefix, StringComparison.Ordinal))
            throw new InvalidDataException("Scheduled provenance belongs to another snapshot.");
        byte[] Read(string id, StudioArtifactKind kind, string sha, int limit)
        {
            StudioArtifactInspection row = Find(id, kind);
            if (!row.Artifact.RelativePath.StartsWith(prefix, StringComparison.Ordinal))
                throw new InvalidDataException("Scheduled artifact belongs to another snapshot.");
            return CSharpHlsVerifiedPublicationArtifact.Read(session, row, limit, sha);
        }
        if (!scheduleInspection.Artifact.RelativePath.StartsWith(prefix, StringComparison.Ordinal))
            throw new InvalidDataException("Retained schedule belongs to another snapshot.");
        using JsonDocument? scheduleDocument = versioned ? JsonDocument.Parse(retainedSchedule, new JsonDocumentOptions
            { MaxDepth = approvedConstraints is null ? 32 : 16, AllowDuplicateProperties = false }) : null;
        if (approvedConstraints is not null)
        {
            byte[] constraints = Read("schedule-constraints", StudioArtifactKind.CandidateRunProvenance,
                approvedConstraintsSha256!, 1024 * 1024);
            ValidateResumedConstraints(approvedConstraints, constraints, scheduleDocument!.RootElement);
        }
        byte[] hardware = Read("transition-design", StudioArtifactKind.HardwareIr, result.HwirSha256, 32 * 1024 * 1024);
        JsonDocumentOptions options = new JsonDocumentOptions { MaxDepth = versioned ? 32 : 64, AllowDuplicateProperties = false };
        using JsonDocument? ir = versioned || additionalPorts.Count != 0 ? JsonDocument.Parse(hardware, options) : null;

        if (versioned)
            ValidateScheduledArchitecture(resultRoot, ir!, scheduleDocument!);
        if (additionalPorts.Count != 0)
        {
            JsonElement modules = ir!.RootElement.GetProperty("modules");
            if (modules.GetArrayLength() != 1) throw new InvalidDataException("Expected one scheduled module.");
            Dictionary<string, int> outputs = modules[0].GetProperty("ports").EnumerateArray()
                .Where(p => p.GetProperty("direction").GetString() == "Output")
                .ToDictionary(p => p.GetProperty("name").GetString()!,
                    p => p.GetProperty("type").GetProperty("width").GetInt32(), StringComparer.Ordinal);
            if (!outputs.Remove("out_valid", out int validWidth) || validWidth != 1 ||
                additionalPorts.Any(p => !outputs.Remove(p.Key, out int width) || width != p.Value) ||
                outputs.Count != 1 || outputs.Values.Single() != primaryWidth)
                throw new InvalidDataException("Scheduled HWIR output ports differ from the approved result bindings.");
        }
        if (result.RtlSha256 is { } rtl)
            Read("transition-rtl", StudioArtifactKind.SystemVerilog, rtl, 32 * 1024 * 1024);
        using JsonDocument indexBytes = JsonDocument.Parse(Read(index.ArtifactId, StudioArtifactKind.CandidateRunProvenance,
            index.RawSha256!, 1024 * 1024));
        JsonElement indexRoot = indexBytes.RootElement;
        JsonElement[] selectedIndexRoots = indexRoot.GetProperty("roots").EnumerateArray()
            .Where(row => row.GetProperty("rootId").GetString() == rootId).Take(2).ToArray();
        JsonElement[] selectedResponseRoots = !versioned ? [] : resultRoot.GetProperty("roots").EnumerateArray()
            .Where(row => row.GetProperty("rootId").GetString() == rootId).Take(2).ToArray();
        if (indexRoot.GetProperty("defaultRootId").GetString() != rootId ||
            !Same(indexRoot.GetProperty("snapshotSha256").GetString(), expected.CoreSnapshotSha256) ||
            !Same(indexRoot.GetProperty("companionSha256").GetString(), expected.CompanionSha256) ||
            versioned && !RootRowsMatch(indexRoot.GetProperty("roots"), resultRoot.GetProperty("roots")) ||
            selectedIndexRoots.Length != 1 || versioned && selectedResponseRoots.Length != 1 ||
            selectedIndexRoots[0].GetProperty("designArtifactId").GetString() != "transition-design" ||
            !Same(selectedIndexRoots[0].GetProperty("designArtifactSha256").GetString(), result.HwirSha256) ||
            versioned && selectedResponseRoots[0].GetProperty("designArtifactId").GetString() != "transition-design" ||
            versioned && !Same(selectedResponseRoots[0].GetProperty("designArtifactSha256").GetString(), result.HwirSha256) ||
            !Same(selectedIndexRoots[0].GetProperty("validatorDigest").GetString(), result.ValidatorDigest))
            throw new InvalidDataException("Schedule validator digest differs from the design index.");
        bool hasFixedBindings = session.Artifacts.Any(a => a.Artifact.Id == "fixed-bindings");
        bool hasLineage = session.Artifacts.Any(a => a.Artifact.Id == "scheduled-lineage");
        if (hasFixedBindings && (!versioned || !hasLineage))
            throw new InvalidDataException("Published fixed bindings require a versioned scheduled lineage.");
        if (versioned && hasLineage)
        {
            string? pin = ArtifactSha(resultRoot.GetProperty("artifacts"), "scheduled-lineage");
            if (!Digest(pin)) throw new InvalidDataException("Missing scheduled lineage pin.");
            using JsonDocument lineage = JsonDocument.Parse(Read("scheduled-lineage", StudioArtifactKind.CandidateRunProvenance,
                pin!, 2 * 1024 * 1024), new JsonDocumentOptions { AllowDuplicateProperties = false });
            JsonElement row = lineage.RootElement;
            string Pin(string name) => row.GetProperty(name).GetString() is { } value && Digest(value)
                ? value : throw new InvalidDataException("Invalid lineage identity.");
            if (row.GetProperty("schema").GetString() != "circuitweave.scheduled-lineage/v1" ||
                !Same(Pin("requestSha256"), expected.RequestSha256) || !Same(Pin("hwirSha256"), result.HwirSha256) ||
                !Same(Pin("evidenceSha256"), result.ProvenanceSha256) || !Same(Pin("scheduleSha256"), scheduleArtifactSha) ||
                !string.Equals(row.GetProperty("rtlSha256").GetString(),result.RtlSha256,StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Scheduled lineage differs from pinned artifacts.");
            bool dedicated = scheduleDocument!.RootElement.TryGetProperty("dedicatedForwarding", out JsonElement policy) && policy.GetBoolean();
            if (dedicated != (row.TryGetProperty("dedicatedForwarding", out JsonElement reported) && reported.GetBoolean()))
                throw new InvalidDataException("Lineage storage policy differs from retained schedule.");
            Dictionary<string, string?> nodes = ir!.RootElement.GetProperty("modules")[0].GetProperty("nodes").EnumerateArray()
                .ToDictionary(n => n.GetProperty("id").GetString()!, n => n.GetProperty("kind").GetString(),StringComparer.Ordinal);
            JsonElement certificate = scheduleDocument.RootElement.GetProperty("certificate");
            JsonElement[] assignmentRows = certificate.GetProperty("assignments").EnumerateArray().ToArray();
            Dictionary<string, JsonElement> assignments = assignmentRows.ToDictionary(a => a.GetProperty("operationId").GetString()!,StringComparer.Ordinal);
            List<StudioScheduleResourceAssignment> resourceAssignments = new List<StudioScheduleResourceAssignment>();
            foreach (JsonElement assignment in assignmentRows)
            {
                string operationId = assignment.GetProperty("operationId").GetString()!;
                string? resourceId = assignment.GetProperty("resourceId").ValueKind == JsonValueKind.Null
                    ? null : assignment.GetProperty("resourceId").GetString();
                int? instanceId = assignment.GetProperty("resourceInstance").ValueKind == JsonValueKind.Null
                    ? null : assignment.GetProperty("resourceInstance").GetInt32();
                int startCycle = assignment.GetProperty("startCycle").GetInt32();
                if ((resourceId is null) != (instanceId is null) ||
                    resourceId is { Length: 0 } || startCycle < 0)
                    throw new InvalidDataException("Invalid retained schedule resource assignment.");
                resourceAssignments.Add(new(operationId, resourceId, instanceId, startCycle));
            }
            Dictionary<string, int> capacities = new Dictionary<string, int>(StringComparer.Ordinal);
            Dictionary<string, int> issueIntervals = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (JsonElement resource in scheduleDocument.RootElement.GetProperty("resources").EnumerateArray())
            {
                string id = resource.GetProperty("id").GetString()!;
                int capacity = resource.GetProperty("capacity").GetInt32();
                int issueInterval = resource.GetProperty("issueIntervalCycles").GetInt32();
                if (string.IsNullOrWhiteSpace(id) || capacity < 1 || issueInterval < 1 || !capacities.TryAdd(id, capacity) ||
                    !issueIntervals.TryAdd(id, issueInterval))
                    throw new InvalidDataException("Invalid retained schedule resource capacity.");
            }
            if (resourceAssignments.Any(a => a.ResourceId is { } resource &&
                (!capacities.TryGetValue(resource, out int capacity) ||
                 a.InstanceId is not { } instance || instance < 0 || instance >= capacity)))
                throw new InvalidDataException("Retained schedule resource instance is outside declared capacity.");
            Dictionary<string, JsonElement> origins = ir.RootElement.GetProperty("modules")[0].GetProperty("nodes").EnumerateArray()
                .ToDictionary(n => n.GetProperty("id").GetString()!, n => n.TryGetProperty("origin", out JsonElement o) ? o : default, StringComparer.Ordinal);
            List<StudioScheduledValue> values = new List<StudioScheduledValue>();
            HashSet<string> logical = new HashSet<string>(StringComparer.Ordinal);
            foreach (JsonElement value in row.GetProperty("values").EnumerateArray())
            {
                string operation = value.GetProperty("operationId").GetString()!;
                string node = value.GetProperty("hwirNode").GetString()!;
                string id = value.GetProperty("logicalValueId").GetString()!;
                string[] registers = value.GetProperty("forwardingRegisters").EnumerateArray().Select(r => r.GetString()!).ToArray();
                if (!Digest(id) || !logical.Add(id) || !assignments.Remove(operation, out JsonElement assignment) ||
                    !JsonElement.DeepEquals(assignment,value.GetProperty("assignment")) ||
                    nodes.GetValueOrDefault(node) is not ("op" or "mux" or "romRead") ||
                    registers.Any(r => nodes.GetValueOrDefault(r) != "register"))
                    throw new InvalidDataException("Unbound scheduled value.");
                // Different logical operations can coalesce into a single physical representative.
                JsonElement origin = value.TryGetProperty("logicalOrigin", out JsonElement source) ? source : origins[node];
                if (origin.ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Null or JsonValueKind.Object))
                    throw new InvalidDataException("Malformed scheduled source origin.");
                if (origin.ValueKind == JsonValueKind.Object)
                {
                    string? path = origin.GetProperty("path").GetString();
                    if (string.IsNullOrWhiteSpace(path) || !Digest(origin.GetProperty("identityDigest").GetString()) ||
                        path.Length > 4096 || path.Any(char.IsControl) || path.Replace('\\','/').Split('/').Contains(".."))
                        throw new InvalidDataException("Invalid scheduled logical source origin.");
                    bool hasStart = origin.TryGetProperty("spanStart", out JsonElement from);
                    if (hasStart != origin.TryGetProperty("spanLength", out JsonElement count))
                        throw new InvalidDataException("Incomplete scheduled logical origin span.");
                    if (hasStart)
                    {
                        // Core reports the source-relative path. Captured texts use inventory display paths.
                        StudioCapturedSourceFile[]? files = session.SourceInventory.CapturedSourceFiles?.Where(f =>
                            f.RelativePath == path || f.Path == path).Take(2).ToArray();
                        if (files is not [var file] || !session.CapturedSourceTexts.TryGetValue(file.Path, out string? text) ||
                            from.GetInt32() < 0 || count.GetInt32() < 1 || (long)from.GetInt32() + count.GetInt32() > text.Length)
                            throw new InvalidDataException("Scheduled logical origin is outside the captured source inventory.");
                    }
                }
                bool mapped = origin.ValueKind == JsonValueKind.Object;
                values.Add(new(id, operation, node, assignment.GetProperty("startCycle").GetInt32(),
                    Array.AsReadOnly(registers), mapped ? origin.GetProperty("identityDigest").GetString() : null,
                    mapped ? origin.GetProperty("path").GetString() : null,
                    mapped && origin.TryGetProperty("spanStart", out JsonElement start) ? start.GetInt32() : null,
                    mapped && origin.TryGetProperty("spanLength", out JsonElement length) ? length.GetInt32() : null));
            }
            if (assignments.Count != 0) throw new InvalidDataException("Incomplete scheduled lineage.");
            JsonElement timing = resultRoot.GetProperty("scheduledArchitecture").GetProperty("timing");
            int intervalCycles = timing.GetProperty("initiationInterval").GetInt32();
            if (intervalCycles < 1)
                throw new InvalidDataException("Invalid scheduled architecture initiation interval.");
            FixedMappingObservation? fixedMapping = null;
            if (hasFixedBindings)
            {
                string bindingPin = ArtifactSha(resultRoot.GetProperty("artifacts"), "fixed-bindings")
                    ?? throw new InvalidDataException("Missing fixed bindings pin.");
                using JsonDocument bindingDocument = JsonDocument.Parse(
                    Read("fixed-bindings", StudioArtifactKind.CandidateRunProvenance, bindingPin, 96 * 1024), options);
                JsonElement[] stageKeys = row.GetProperty("stages").GetProperty("keys").EnumerateArray().ToArray();
                int[] expectedSteps = result.RtlSha256 is null ? [0, 1, 2, 3, 4, 6] : [0, 1, 2, 3, 4, 5, 6];
                if (!stageKeys.Select(key => key.GetProperty("step").GetInt32()).SequenceEqual(expectedSteps))
                    throw new InvalidDataException("Fixed bindings require the full scheduled publication stage chain.");
                string StagePin(int index) => stageKeys[index].GetProperty("digest").GetString() is { } digest &&
                    digest.Length == 64 && digest.All(char.IsAsciiHexDigitLower)
                    ? digest : throw new InvalidDataException("Invalid fixed bindings stage pin.");
                string[] stagePins = Enumerable.Range(0, stageKeys.Length).Select(StagePin).ToArray();
                int[][] parents = result.RtlSha256 is null
                    ? [[], [0], [1], [1], [2, 3], [4]]
                    : [[], [0], [1], [1], [2, 3], [4], [4, 5]];
                if (stagePins.Distinct(StringComparer.Ordinal).Count() != stagePins.Length ||
                    stageKeys.Where((key, index) => !key.GetProperty("dependencies").EnumerateArray()
                        .Select(parent => parent.GetString()).SequenceEqual(parents[index].Select(parent => stagePins[parent]))).Any())
                    throw new InvalidDataException("Invalid fixed bindings stage dependencies.");
                fixedMapping = CSharpHlsScalarMappingV3.ReadPublishedV4(bindingDocument.RootElement, bindingPin,
                    expected.RequestSha256, expected.CoreSnapshotSha256, Pin("birId"), stagePins[2], stagePins[3],
                    ReadMappingRoots(session), certificate, ir.RootElement, result.HwirSha256);
                if (session.Graph.SchemaVersion == StudioContractVersions.GraphV2)
                {
                    string top = ir.RootElement.GetProperty("topModule").GetString()!;
                    StudioGraphSnapshot graph = session.Graph;
                    if (graph.Provenance?.HwirDigest != fixedMapping.MaterializedHwirSha256 ||
                        graph.Hierarchy?.TopInstancePathId != fixedMapping.MaterializedInstancePathId ||
                        graph.TopModuleId != "module:" + top)
                        throw new InvalidDataException("Scheduled graph and fixed bindings differ in their canonical HWIR or root.");

                    HashSet<string> physicalNodes = graph.Nodes.Where(node => node.ModuleId == top)
                        .Select(node => node.Id).ToHashSet(StringComparer.Ordinal);
                    if (fixedMapping.Rows.Any(mapping => mapping.PhysicalNodeId is not { } id ||
                        !physicalNodes.Contains($"hwir:{top}:{id}")))
                        throw new InvalidDataException("A fixed binding refers to a node outside the scheduled graph.");
                }
            }
            result = result with { Lineage = new(Pin("semanticId"),Pin("birId"),Pin("architectureId"),values.AsReadOnly(),dedicated)
            {
                FixedMapping = fixedMapping,
                ConditionalUnits = ReadConditionalUnits(row, Pin("birId"), values, resourceAssignments, capacities, issueIntervals),
                ResourceAssignments = resourceAssignments.AsReadOnly(),
                ResourceCapacities = new System.Collections.ObjectModel.ReadOnlyDictionary<string, int>(capacities),
                ResourceIssueIntervals = new System.Collections.ObjectModel.ReadOnlyDictionary<string, int>(issueIntervals),
                InitiationIntervalCycles = intervalCycles
            } };
        }
        StudioWorkspaceSession bound = session with { ScheduledCandidate = result, DesignCatalog = null };
        return bound with { DesignCatalog = CompiledDesignCatalog.Project(bound) };
    }

    private FixedMappingSourcePin[] ReadMappingRoots(StudioWorkspaceSession session) =>
        mappingRoots.Select(root =>
        {
            string id = root.GetProperty("rootId").GetString()!;
            string path = root.GetProperty("sourcePath").GetString()!;
            string? sha = root.GetProperty("sourceSha256").GetString()?.ToLowerInvariant();
            int start = root.GetProperty("declarationStart").GetInt32();
            int length = root.GetProperty("declarationLength").GetInt32();
            StudioCapturedSourceFile[]? files = session.SourceInventory?.CapturedSourceFiles?.Where(file =>
                file.RelativePath == path || file.Path == path).Take(2).ToArray();
            if (files is not [var file] || session.CapturedSourceTexts is not { } texts ||
                !texts.TryGetValue(file.Path, out string? text) || start < 0 || length < 1 ||
                (long)start + length > text.Length ||
                Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text))) != sha)
                throw new InvalidDataException("Fixed bindings source declaration differs from the accepted captured source.");
            return new FixedMappingSourcePin(id, path, sha!, start, start + length);
        }).ToArray();

    private static IReadOnlyList<StudioConditionalUnit>? ReadConditionalUnits(JsonElement lineage, string bir,
        IReadOnlyList<StudioScheduledValue> values, IReadOnlyList<StudioScheduleResourceAssignment> assignments,
        IReadOnlyDictionary<string, int> capacities, IReadOnlyDictionary<string, int> intervals)
    {
        if (!lineage.TryGetProperty("conditionalUnits", out JsonElement units)) return null;
        if (units.ValueKind != JsonValueKind.Array || units.GetArrayLength() > values.Count)
            throw new InvalidDataException("Invalid conditional unit inventory.");
        Dictionary<string, StudioScheduledValue> byLogicalId = values.ToDictionary(v => v.LogicalValueId, StringComparer.Ordinal);
        Dictionary<string, StudioScheduleResourceAssignment> byOperation = assignments.ToDictionary(a => a.OperationId, StringComparer.Ordinal);
        List<StudioConditionalUnit> results = new List<StudioConditionalUnit>();
        HashSet<string> allocated = new HashSet<string>(StringComparer.Ordinal);
        HashSet<string> arms = new HashSet<string>(StringComparer.Ordinal);

        static string Id(JsonElement row, string key) =>
            row.GetProperty(key).GetString() is { Length: > 0 and <= 1024 } id &&
            !string.IsNullOrWhiteSpace(id) && !id.Any(char.IsControl)
                ? id : throw new InvalidDataException("Malformed conditional unit identifier.");

        StudioScheduledValue Resolve(string result)
        {
            // Verify Core's logical-value address against the pinned Values inventory.
            // Raw BIR ids cannot be used as physical node ids after coalescing.
            string key = Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
            {
                Contract = "cw/compiler-stage/v1", Domain = "logical-value",
                Value = new { BirId = bir, ResultValueId = result }
            })));
            if (!allocated.Add(result) || !byLogicalId.TryGetValue(key, out StudioScheduledValue? value))
                throw new InvalidDataException("Conditional result is duplicated or absent from scheduled values.");
            return value;
        }

        foreach (JsonElement unit in units.EnumerateArray())
        {
            if (unit.ValueKind != JsonValueKind.Object || unit.EnumerateObject().Count() != 12)
                throw new InvalidDataException("Unsupported conditional unit binding.");
            string resource = Id(unit, "resourceId"), opcode = Id(unit, "opcode");
            string yes = Id(unit, "trueValue"), no = Id(unit, "falseValue");
            string result = Id(unit, "resultValue"), selector = Id(unit, "selectorValue");
            StudioScheduledValue scheduled = Resolve(result);
            StudioScheduleResourceAssignment assignment = byOperation[scheduled.OperationId];
            int latency = unit.GetProperty("resultLatencyCycles").GetInt32();
            int occupancy = unit.GetProperty("occupancyCycles").GetInt32();
            int interval = unit.GetProperty("issueIntervalCycles").GetInt32();
            int capacity = unit.GetProperty("capacity").GetInt32();
            long delay = unit.GetProperty("delayPicoseconds").GetInt64();
            JsonElement operands = unit.GetProperty("operands");
            if (opcode is not ("add" or "sub" or "mul" or "and" or "or" or "xor") ||
                !arms.Add(yes) || !arms.Add(no) || selector == result || latency < 0 || delay < 0 || occupancy < 1 ||
                assignment.ResourceId != resource || assignment.InstanceId is not int instance ||
                !capacities.TryGetValue(resource, out int available) || available != capacity ||
                !intervals.TryGetValue(resource, out int ii) || ii != interval ||
                operands.ValueKind != JsonValueKind.Array || operands.GetArrayLength() is < 1 or > 2)
                throw new InvalidDataException("Conditional unit differs from the retained resource assignment.");
            List<StudioConditionalOperand> routing = new List<StudioConditionalOperand>();
            foreach (JsonElement input in operands.EnumerateArray())
            {
                int slot = input.GetProperty("slot").GetInt32();
                string mux = Id(input, "inputMux"), left = Id(input, "trueInput"), right = Id(input, "falseInput");
                StudioScheduledValue routed = Resolve(mux);
                if (input.EnumerateObject().Count() != 4 || slot is < 0 or > 1 || routing.Any(r => r.Slot == slot) ||
                    left == right || routed.StartCycle > scheduled.StartCycle)
                    throw new InvalidDataException("Invalid conditional operand routing.");
                routing.Add(new(slot, mux, left, right, routed));
            }
            results.Add(new(resource, instance, opcode, yes, no, selector, routing.AsReadOnly(),
                result, scheduled, delay, latency, occupancy, interval, capacity));
        }
        if (arms.Overlaps(allocated)) throw new InvalidDataException("Conditional arms conflict with allocated values.");
        return results.AsReadOnly();
    }

    private static bool Same(string? left, string? right) => left is { Length: 64 } &&
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
    private static bool Digest(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);

    private static void ValidateResumedConstraints(byte[] approvedBytes, byte[] publishedBytes, JsonElement retainedRoot)
    {
        using JsonDocument approved = JsonDocument.Parse(approvedBytes, new JsonDocumentOptions
            { MaxDepth = 16, AllowDuplicateProperties = false });
        using JsonDocument published = JsonDocument.Parse(publishedBytes, new JsonDocumentOptions
            { MaxDepth = 16, AllowDuplicateProperties = false });
        JsonElement approvedRoot = approved.RootElement;
        JsonElement publishedRoot = published.RootElement;
        if (approvedRoot.ValueKind != JsonValueKind.Object || publishedRoot.ValueKind != JsonValueKind.Object ||
            retainedRoot.ValueKind != JsonValueKind.Object ||
            approvedRoot.GetProperty("schema").GetString() != "circuitweave.schedule-constraints/v1" ||
            publishedRoot.GetProperty("schema").GetString() != "circuitweave.schedule-constraints/v1" ||
            retainedRoot.GetProperty("schema").GetString() != "circuitweave.retained-schedule/v1" ||
            !retainedRoot.TryGetProperty("certificate", out JsonElement certificate) ||
            certificate.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Resumed schedule or constraints artifact schema is invalid.");
        Dictionary<string, JsonElement> approvedFields = approvedRoot.EnumerateObject()
            .Where(property => property.Name is not ("schema" or "certificate"))
            .ToDictionary(property => property.Name, property => property.Value, StringComparer.Ordinal);
        Dictionary<string, JsonElement> publishedFields = publishedRoot.EnumerateObject()
            .Where(property => property.Name is not ("schema" or "certificate"))
            .ToDictionary(property => property.Name, property => property.Value, StringComparer.Ordinal);
        Dictionary<string, JsonElement> retainedFields = retainedRoot.EnumerateObject()
            .Where(property => property.Name is not ("schema" or "certificate"))
            .ToDictionary(property => property.Name, property => property.Value, StringComparer.Ordinal);
        foreach (string key in approvedFields.Keys.Union(publishedFields.Keys, StringComparer.Ordinal)
                     .Union(retainedFields.Keys, StringComparer.Ordinal))
        {
            bool hasApproved = approvedFields.TryGetValue(key, out JsonElement approvedValue);
            bool hasPublished = publishedFields.TryGetValue(key, out JsonElement publishedValue);
            bool hasRetained = retainedFields.TryGetValue(key, out JsonElement retainedValue);
            if (hasApproved && hasPublished && hasRetained)
            {
                if (!JsonElement.DeepEquals(approvedValue, publishedValue) ||
                    !JsonElement.DeepEquals(approvedValue, retainedValue))
                    throw new InvalidDataException("Resumed retained schedule does not match its approved constraints.");
            }
            else if (key == "dedicatedForwarding" &&
                     (!hasApproved || !approvedValue.GetBoolean()) &&
                     (!hasPublished || !publishedValue.GetBoolean()) &&
                     (!hasRetained || !retainedValue.GetBoolean()))
                continue;
            else if (key == "additionalResults" &&
                     (!hasApproved || approvedValue.ValueKind == JsonValueKind.Null) &&
                     (!hasPublished || publishedValue.ValueKind == JsonValueKind.Null) &&
                     (!hasRetained || retainedValue.ValueKind == JsonValueKind.Null))
                continue;
            else
                throw new InvalidDataException("Resumed publication omitted or changed an approved schedule constraint.");
        }
    }

    private static string? ArtifactSha(JsonElement artifacts, string id)
    {
        JsonElement[] matches = artifacts.EnumerateArray()
            .Where(row => row.TryGetProperty("id", out JsonElement value) && value.GetString() == id)
            .Take(2).ToArray();
        return matches.Length == 1 && matches[0].TryGetProperty("sha256", out JsonElement sha) &&
            sha.ValueKind == JsonValueKind.String ? sha.GetString() : null;
    }

    private static bool RootRowsMatch(JsonElement indexRoots, JsonElement resultRoots)
    {
        if (indexRoots.ValueKind != JsonValueKind.Array || resultRoots.ValueKind != JsonValueKind.Array ||
            indexRoots.GetArrayLength() != resultRoots.GetArrayLength()) return false;
        Dictionary<string, JsonElement> responseById = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (JsonElement row in resultRoots.EnumerateArray())
            if (!row.TryGetProperty("rootId", out JsonElement id) || id.GetString() is not { } key ||
                !responseById.TryAdd(key, row)) return false;
        foreach (JsonElement row in indexRoots.EnumerateArray())
        {
            if (!row.TryGetProperty("rootId", out JsonElement id) || id.GetString() is not { } key ||
                !responseById.Remove(key, out JsonElement result)) return false;
            foreach (string field in new[] { "status", "code", "symbolIdentitySha256", "designArtifactId",
                         "designArtifactSha256", "rtlStatus", "rtlArtifactId", "rtlArtifactSha256" })
            {
                if (!row.TryGetProperty(field, out JsonElement expectedValue) ||
                    !result.TryGetProperty(field, out JsonElement actualValue) ||
                    !JsonElement.DeepEquals(expectedValue, actualValue)) return false;
            }
        }
        return responseById.Count == 0;
    }

    private static (int Width, string Signedness) ScalarType(string type)
    {
        type = type.StartsWith("global::", StringComparison.Ordinal) ? type[8..] : type;
        return type switch
        {
            "bool" or "System.Boolean" => (1, "Unsigned"),
            "byte" or "System.Byte" => (8, "Unsigned"),
            "sbyte" or "System.SByte" => (8, "Signed"),
            "ushort" or "System.UInt16" => (16, "Unsigned"),
            "short" or "System.Int16" => (16, "Signed"),
            "uint" or "System.UInt32" => (32, "Unsigned"),
            "int" or "System.Int32" => (32, "Signed"),
            "ulong" or "System.UInt64" => (64, "Unsigned"),
            "long" or "System.Int64" => (64, "Signed"),
            _ => (0, "")
        };
    }

    private static ((int Width, string Signedness)[] Inputs, (int Width, string Signedness) Output) RootInterface(JsonElement root)
    {
        (int Width, string Signedness)[] inputs = root.GetProperty("parameterTypes").EnumerateArray()
            .Select(parameter => ScalarType(parameter.GetString() ?? "")).ToArray();
        (int Width, string Signedness) output = ScalarType(root.GetProperty("returnType").GetString() ?? "");
        if (inputs.Any(type => type.Width == 0) || output.Width == 0 ||
            output.Width != root.GetProperty("resultWidth").GetInt32())
            throw new InvalidDataException("Scheduled root has an unsupported scalar formal type.");
        return (inputs, output);
    }

    private static bool PortContractMatches(JsonElement binding, JsonElement port)
    {
        // CompilationResult uses numeric HW enums. Canonical HWIR uses their names.
        static bool Matches(JsonElement value, string name, int ordinal) => value.ValueKind switch
        {
            JsonValueKind.Number => value.TryGetInt32(out int n) && n == ordinal,
            JsonValueKind.String => value.ValueEquals(name),
            _ => false
        };
        string? direction = port.GetProperty("direction").GetString();
        JsonElement type = port.GetProperty("type");
        string? sign = type.GetProperty("signedness").GetString();
        return direction is "Input" or "Output" && sign is "Signed" or "Unsigned" &&
            Matches(binding.GetProperty("direction"), direction, direction == "Input" ? 0 : 1) &&
            port.GetProperty("kind").ValueEquals("Data") && Matches(binding.GetProperty("kind"), "Data", 0) &&
            ScalarPortTypeMatches(binding, (type.GetProperty("width").GetInt32(), sign)) &&
            type.GetProperty("fourState").ValueKind == JsonValueKind.False &&
            JsonElement.DeepEquals(binding.GetProperty("clockDomain"), port.GetProperty("clockDomain"));
    }

    private static bool ScalarPortTypeMatches(JsonElement contract, (int Width, string Signedness) expected)
    {
        if (!contract.TryGetProperty("type", out JsonElement type) ||
            type.GetProperty("width").GetInt32() != expected.Width ||
            !type.TryGetProperty("fourState", out JsonElement fourState) || fourState.ValueKind != JsonValueKind.False ||
            !type.TryGetProperty("signedness", out JsonElement signedness)) return false;
        string actual = signedness.ValueKind == JsonValueKind.String ? signedness.GetString() ?? "" :
            signedness.ValueKind == JsonValueKind.Number && signedness.TryGetInt32(out int value) ? value switch
            { 0 => "Unsigned", 1 => "Signed", _ => "Mixed" } : "";
        return actual == expected.Signedness;
    }

    private void ValidateScheduledArchitecture(JsonElement result, JsonDocument hwir, JsonDocument retained)
    {
        if (!result.TryGetProperty("scheduledArchitecture", out JsonElement architecture) ||
            architecture.ValueKind != JsonValueKind.Object || !architecture.TryGetProperty("roots", out JsonElement rootRows) ||
            rootRows.ValueKind != JsonValueKind.Array || rootRows.GetArrayLength() != rootInterfaces.Count ||
            hwir.RootElement.GetProperty("modules").GetArrayLength() != 1 ||
            !Same(architecture.GetProperty("problemDigest").GetString(),
                retained.RootElement.GetProperty("certificate").GetProperty("problemDigest").GetString()) ||
            architecture.GetProperty("periodPicoseconds").GetInt64() !=
                retained.RootElement.GetProperty("periodPicoseconds").GetInt64() ||
            !JsonElement.DeepEquals(architecture.GetProperty("resources"), retained.RootElement.GetProperty("resources")) ||
            !JsonElement.DeepEquals(architecture.GetProperty("assignments"),
                retained.RootElement.GetProperty("certificate").GetProperty("assignments")) ||
            !JsonElement.DeepEquals(architecture.GetProperty("timing"),
                hwir.RootElement.GetProperty("modules")[0].GetProperty("contract").GetProperty("timing")))
            throw new InvalidDataException("Scheduled architecture root bindings are missing or incomplete.");
        JsonElement module = hwir.RootElement.GetProperty("modules")[0];
        Dictionary<string, JsonElement> inputPorts = module.GetProperty("ports").EnumerateArray()
            .Where(port => port.GetProperty("direction").GetString() == "Input")
            .ToDictionary(port => port.GetProperty("name").GetString()!,
                port => port, StringComparer.Ordinal);
        Dictionary<string, JsonElement> outputPorts = module.GetProperty("ports").EnumerateArray()
            .Where(port => port.GetProperty("direction").GetString() == "Output")
            .ToDictionary(port => port.GetProperty("name").GetString()!,
                port => port, StringComparer.Ordinal);
        if (!outputPorts.Remove("out_valid", out JsonElement valid) ||
            valid.GetProperty("type").GetProperty("width").GetInt32() != 1 ||
            valid.GetProperty("type").GetProperty("fourState").GetBoolean())
            throw new InvalidDataException("Fixed pipeline requires a one-bit out_valid.");
        HashSet<string> seen = new(StringComparer.Ordinal);
        foreach (JsonElement row in rootRows.EnumerateArray())
        {
            string id = row.GetProperty("rootId").GetString() ?? "";
            if (!rootInterfaces.TryGetValue(id, out ((int Width, string Signedness)[] Inputs, (int Width, string Signedness) Output) expectedRoot) || !seen.Add(id) ||
                !row.TryGetProperty("inputs", out JsonElement inputs) || inputs.ValueKind != JsonValueKind.Array ||
                inputs.GetArrayLength() != expectedRoot.Inputs.Length ||
                !row.TryGetProperty("output", out JsonElement output) || output.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("Scheduled architecture root interface differs from the approved companion.");
            HashSet<string> formals = new(StringComparer.Ordinal);
            foreach ((JsonElement input, int ordinal) in inputs.EnumerateArray().Select((value, index) => (value, index)))
            {
                string name = input.GetProperty("name").GetString() ?? "";
                if (!formals.Add(name) || !ScalarPortTypeMatches(input, expectedRoot.Inputs[ordinal]) ||
                    !inputPorts.TryGetValue(name, out JsonElement actualInput) || !PortContractMatches(input, actualInput))
                    throw new InvalidDataException("Scheduled root input binding differs from its ordered formal type or HWIR port.");
            }
            string outputName = output.GetProperty("name").GetString() ?? "";
            if ((id == rootId ? additionalPorts.ContainsKey(outputName) : outputByRoot[id] != outputName) ||
                !ScalarPortTypeMatches(output, expectedRoot.Output) ||
                !outputPorts.TryGetValue(outputName, out JsonElement actualOutput) || !PortContractMatches(output, actualOutput) ||
                additionalPorts.TryGetValue(outputName, out int expectedWidth) && expectedWidth != expectedRoot.Output.Width)
                throw new InvalidDataException("Scheduled root output binding differs from its companion or HWIR port.");
        }
        if (!seen.SetEquals(rootInterfaces.Keys))
            throw new InvalidDataException("Scheduled architecture omits a root from the approved schedule.");
        JsonElement primaryBinding = rootRows.EnumerateArray().Single(row => row.GetProperty("rootId").GetString() == rootId);
        string primaryOutput = primaryBinding.GetProperty("output").GetProperty("name").GetString()!;
        if (outputPorts.Count != additionalPorts.Count + 1 || !outputPorts.ContainsKey(primaryOutput) ||
            additionalPorts.Keys.Any(name => !outputPorts.ContainsKey(name)) ||
            additionalPorts.Keys.Contains(primaryOutput, StringComparer.Ordinal))
            throw new InvalidDataException("Scheduled root output names differ from the retained result bindings and HWIR interface.");
    }

    private (string Provenance, string? Rtl) ValidateCompilationResultV1(StudioWorkspaceSession session,
        CompiledDesignCatalog catalog, JsonElement root, StudioArtifactInspection provenance, string scheduleArtifactSha)
    {
        static string? Text(JsonElement value, string name) => value.TryGetProperty(name, out JsonElement field) &&
            field.ValueKind == JsonValueKind.String ? field.GetString() : null;
        if (root.ValueKind != JsonValueKind.Object || Text(root, "status") != "CandidateOnly" ||
            Text(root, "code") != "CWHLS0000" || Text(root, "profileId") != "hwp-clocked-fixed-pipeline-v1" ||
            Text(root, "policy") != "NotEstablished" || Text(root, "verification") != "NotRun" ||
            !root.TryGetProperty("independentlyVerified", out JsonElement verified) || verified.ValueKind != JsonValueKind.False ||
            !Same(Text(root, "requestSha256"), expected.RequestSha256) ||
            !Same(Text(root, "snapshotSha256"), expected.CoreSnapshotSha256) ||
            !Digest(Text(root, "studioSnapshot")) ||
            !Same(Text(root, "manifestSha256"), manifest) ||
            !Same(Text(root, "producerImageSha256"), expected.ProducerImageSha256) ||
            !Same(Text(root, "producerSourceSnapshotSha256"), expected.ProducerSourceSnapshotSha256) ||
            !Same(Text(root, "scheduleSha256"), scheduleArtifactSha) ||
            approvedConstraints is not null && !Same(Text(root, "constraintsSha256"), approvedConstraintsSha256) ||
            Text(root, "defaultRootId") != rootId ||
            Text(root, "publicationStatus") != "CandidateOnly" ||
            !root.TryGetProperty("toolchain", out JsonElement toolchain) || toolchain.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("producerReceipt", out JsonElement receipt) || receipt.ValueKind != JsonValueKind.Null ||
            !root.TryGetProperty("publicationEvidence", out JsonElement evidence) || evidence.ValueKind != JsonValueKind.Null ||
            !root.TryGetProperty("atomicReceipt", out JsonElement atomic) || atomic.ValueKind != JsonValueKind.Null ||
            !root.TryGetProperty("artifacts", out JsonElement artifacts) || artifacts.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("Managed scheduled CompilationResult/v1 does not match the approved run.");
        if (!JsonElement.DeepEquals(toolchain, requestToolchain))
            throw new InvalidDataException("Managed scheduled CompilationResult/v1 toolchain differs from the approved request.");
        HashSet<string> ids = new(StringComparer.Ordinal);
        HashSet<string> paths = new(StringComparer.Ordinal);
        string? provenanceSha = null;
        string? rtlSha = null;
        string? constraintsSha = Text(root, "constraintsSha256");
        foreach (JsonElement artifact in artifacts.EnumerateArray())
        {
            string id = artifact.GetProperty("id").GetString() ?? "";
            string path = artifact.GetProperty("relativePath").GetString() ?? "";
            string sha = artifact.GetProperty("sha256").GetString() ?? "";
            if (id.Length is < 1 or > 128 || !ids.Add(id) || path.Length is < 1 or > 1024 ||
                path.StartsWith('/') || !path.StartsWith("snapshots/", StringComparison.Ordinal) ||
                path.Contains("..", StringComparison.Ordinal) || !paths.Add(path) ||
                sha.Length != 64 || !sha.All(Uri.IsHexDigit) ||
                !artifact.GetProperty("byteLength").TryGetInt64(out long size) || size < 1)
                throw new InvalidDataException("Managed scheduled result artifact inventory is malformed.");
            StudioArtifactInspection[] matches = session.Artifacts.Where(row => row.Artifact.Id == id &&
                row.Artifact.RelativePath == path && Same(row.Artifact.Sha256, sha) &&
                row.Artifact.ByteLength == size && row.Artifact.Kind.ToString() == artifact.GetProperty("kind").GetString()).Take(2).ToArray();
            if (matches.Length != 1 || !Same(matches[0].ActualSha256, sha))
                throw new InvalidDataException("Managed scheduled result artifact is not present byte-for-byte in the loaded publication.");
            if (id == "transition-provenance") provenanceSha = sha;
            if (id == "transition-rtl") rtlSha = sha;
        }
        if (provenanceSha is null || !Same(provenanceSha, provenance.ActualSha256) ||
            !ids.Contains("transition-design") || !ids.Contains("retained-schedule") ||
            ids.Count != catalog.PublicationArtifacts.Count ||
            constraintsSha is not null && (!ids.Contains("schedule-constraints") ||
                artifacts.EnumerateArray().Single(row => row.GetProperty("id").GetString() == "schedule-constraints")
                    .GetProperty("sha256").GetString() != constraintsSha) ||
            expected.ManagedRtlRequested != (rtlSha is not null))
            throw new InvalidDataException("Managed scheduled result inventory omits or contradicts required artifacts.");
        if (!Same(Text(root, "hwirSha256"), ArtifactSha(artifacts, "transition-design")))
            throw new InvalidDataException("Managed scheduled result HWIR digest differs from the transition-design artifact.");
        JsonElement[] selectedRoots = root.GetProperty("roots").EnumerateArray()
            .Where(row => row.GetProperty("rootId").GetString() == rootId).Take(2).ToArray();
        string? designSha = ArtifactSha(artifacts, "transition-design");
        if (selectedRoots.Length != 1 ||
            selectedRoots[0].GetProperty("designArtifactId").GetString() != "transition-design" ||
            !Same(selectedRoots[0].GetProperty("designArtifactSha256").GetString(), designSha) ||
            expected.ManagedRtlRequested &&
                (selectedRoots[0].GetProperty("rtlArtifactId").GetString() != "transition-rtl" ||
                 !Same(selectedRoots[0].GetProperty("rtlArtifactSha256").GetString(), rtlSha)))
            throw new InvalidDataException("Managed scheduled result root bindings differ from its pinned artifacts.");
        return (provenanceSha, rtlSha);
    }
}
