#if STUDIO_BRIDGE_CAPTURE
using System.Collections.Immutable;
using System.Security.Cryptography;
using HybridCPU.Compiler.HardwareBridge.CSharpCapture;
using HybridCPU.Compiler.HardwareBridge.SourceSnapshot;
#endif

namespace CircuitWeave.Studio.ToolProviders.External;

public static partial class CSharpHlsProducerHost
{
    // This describes the compiled SDK surface only. A launcher and an authority session
    // must still be provided by the deployment. It grants no execution permission.
    public static bool HasBridgeCaptureSdk =>
#if STUDIO_BRIDGE_CAPTURE
        true;
#else
        false;
#endif
}

#if STUDIO_BRIDGE_CAPTURE
/// <summary>Caller owns the configured SDK engine. Studio never handles workspace secrets.
/// Operations are synchronous SDK calls and must be made off the UI dispatcher.</summary>
public sealed class CSharpHlsBridgeWorkspace(CoreHlsCaptureEngineV1 engine)
{
    private readonly CoreHlsCaptureEngineV1 bridge = engine ?? throw new ArgumentNullException(nameof(engine));

    /// <summary>Only accepts output from the approved launcher. The SDK verifies the full
    /// evaluated graph, launch identities, target receipts, response bytes and child processes.</summary>
    public BoundRequest BindObservedGraph(CoreHlsNodeObservationInputV1 root,
        IReadOnlyList<CoreHlsNodeObservationInputV1> references, ReadOnlyMemory<byte> evaluatedCapture,
        string captureSha256, CoreHlsRequestInputV2 context, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(references);
        token.ThrowIfCancellationRequested();
        if (references.Count > 64 || evaluatedCapture.Length is < 1 or > CSharpHlsProducerHost.MaximumRequestBytes)
            throw new InvalidDataException("Capture graph exceeds the supported bounds.");
        byte[] capture = evaluatedCapture.ToArray();
        CheckDigest(capture, captureSha256);
        long remaining = 64L * 1024 * 1024;
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var primary = Freeze(root);
        var children = references.Take(65).Select(Freeze).ToArray();
        if (children.Length != references.Count || children.Length > 64)
            throw new InvalidDataException("Capture graph changed while reading.");
        var bound = bridge.CaptureAndBindWithObservation(primary.HostLog, primary.HostLogSha256,
            primary.TargetInputReceipt, primary.ResponseSnapshot, capture, captureSha256, context,
            primary.Observation, primary.Pins, token, children);
        return Admit(bound.Request, captureSha256, children.Length, token);

        CoreHlsNodeObservationInputV1 Freeze(CoreHlsNodeObservationInputV1 node)
        {
            token.ThrowIfCancellationRequested();
            if (node is not { ProjectId.Length: > 0 and <= 256, HostLog.Length: > 0 and <= 4194304,
                TargetInputReceipt.Length: > 0 and <= 2097152, ResponseSnapshot.Length: > 0 and <= 2097152,
                Observation.Length: > 0 and <= 2097152, Pins.Inputs: not null } || !ids.Add(node.ProjectId))
                throw new InvalidDataException("Missing, oversized or duplicate graph observation.");
            remaining -= node.HostLog.Length + node.TargetInputReceipt.Length + node.ResponseSnapshot.Length + node.Observation.Length;
            if (remaining < 0) throw new InvalidDataException("Graph observations exceed 64 MiB.");
            var inputs = node.Pins.Inputs.Take(HardwareBridgeCscFileIoObservationV2Reader.MaximumInputCount + 1).ToImmutableArray();
            if (inputs.Length > HardwareBridgeCscFileIoObservationV2Reader.MaximumInputCount ||
                inputs.Length != node.Pins.Inputs.Count || inputs.Any(input => input is null))
                throw new InvalidDataException("Invalid file observation input count.");
            return node with { HostLog = node.HostLog.ToArray(), TargetInputReceipt = node.TargetInputReceipt.ToArray(),
                ResponseSnapshot = node.ResponseSnapshot.ToArray(), Observation = node.Observation.ToArray(),
                Pins = node.Pins with { Inputs = inputs } };
        }
    }

    public BoundRequest Reopen(CoreHlsProjectRetentionV1 expected, CoreHlsRequestInputV2 context, CancellationToken token)
    {
        var request = bridge.ReopenProject(expected, context, token);
        return Admit(request, expected.CaptureSha256, null, token);
    }

    private BoundRequest Admit(CoreHlsCompilationRequestV1 request, string capture, int? children, CancellationToken token)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            if (request.Run.CaptureSha256 != capture || request.RequestBytes.Length is < 1 or > CSharpHlsProducerHost.MaximumRequestBytes ||
                children.HasValue && (request.Run.FileObservation is null || request.Run.Evidence is null ||
                    request.Run.ReferencedNodeObservations.Count != children.Value) ||
                !children.HasValue && (request.Run.FileObservation is not null || request.Run.Evidence is not null ||
                    request.Run.ReferencedNodeObservations.Count != 0))
                throw new InvalidDataException("Unexpected capture identity or observation scope.");
            CheckDigest(request.RequestBytes, request.RequestSha256);
            CSharpHlsProducerHost.ValidateLegacyRequestVersion(request.RequestBytes);
            token.ThrowIfCancellationRequested();
            return new(bridge, request);
        }
        catch { bridge.Release(request.Run); throw; }
    }

    private static void CheckDigest(byte[] data, string pin)
    {
        if (!string.Equals(Convert.ToHexStringLower(SHA256.HashData(data)), pin, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("HardwareBridge bytes differ from their SHA-256 pin.");
    }

    public sealed class BoundRequest : IDisposable
    {
        private readonly CoreHlsCaptureEngineV1 owner;
        private readonly CoreHlsCompilationRequestV1 request;
        private readonly object gate = new();
        private bool released;

        internal BoundRequest(CoreHlsCaptureEngineV1 owner, CoreHlsCompilationRequestV1 request)
        {
            this.owner = owner;
            this.request = request;
        }

        public string RequestSha256 => request.RequestSha256;
        public string SnapshotSha256 => request.Run.SnapshotSha256;
        public string CaptureSha256 => request.Run.CaptureSha256;
        public bool HasLaunchObservation => request.Run.FileObservation is not null;
        public int ReferencedObservationCount => request.Run.ReferencedNodeObservations.Count;

        public CoreHlsProjectRetentionV1 RetainProject(string id, (string Snapshot, string Capture)? expected, CancellationToken token)
        {
            lock (gate)
            {
                ObjectDisposedException.ThrowIf(released, this);
                return owner.RetainProject(id, request.Run, expected, token);
            }
        }

        public Task<CSharpHlsProducerRunPreview> PrepareAsync(CSharpHlsProducerRuntimeProfile profile,
            YosysWslRuntimeProfile system, CancellationToken token, CSharpHlsScheduledInput? scheduled = null,
            CSharpHlsMemoryBirInput? memory = null, CSharpHlsGeneratorRouteRun? generator = null)
        {
            lock (gate)
            {
                ObjectDisposedException.ThrowIf(released, this);
                CheckDigest(request.RequestBytes, RequestSha256);
                return CSharpHlsProducerHost.PrepareAsync(profile, system, request.RequestBytes, token,
                    generatorRouteRun: generator, scheduled: scheduled, memoryBir: memory);
            }
        }

        /// <summary>Find a single retained RAM BIR for an admitted catalog variant. Only Core
        /// can validate compatibility of that candidate with the current compiler inputs.</summary>
        public Task<CSharpHlsProducerRunPreview> PrepareRetainedRamAsync(
            CSharpHlsProducerRuntimeProfile profile, YosysWslRuntimeProfile system,
            CoreHlsProjectRetentionV1 project, CSharpHlsSavedRamVariant baseline,
            IReadOnlyList<string> corePrefixArtifacts, CSharpHlsMemoryBirInput intent,
            CancellationToken token, CSharpHlsGeneratorRouteRun? generator = null)
        {
            lock (gate)
            {
                ObjectDisposedException.ThrowIf(released, this);
                if (!profile.EnableStageCheckpoints || intent.ResumeCheckpoint is not null ||
                    project.CaptureSha256 != CaptureSha256 || project.SnapshotSha256 != SnapshotSha256 ||
                    !string.Equals(RequestSha256, baseline.Result.RequestSha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Discovery requires the exact retained project and RAM request.");
                var workspace = new CSharpHlsBridgeWorkspace(owner);
                var checkpoint = workspace.FindRamBir(project, baseline, corePrefixArtifacts, token);
                token.ThrowIfCancellationRequested();
                return PrepareAsync(profile, system, token, memory: intent with { ResumeCheckpoint = checkpoint },
                    generator: generator);
            }
        }

        public void Dispose()
        {
            lock (gate)
            {
                if (released) return;
                owner.Release(request.Run);
                released = true;
            }
        }
    }

    /// <summary>Only the exact source identity, retention id and workspace-owned roots
    /// are restart inputs. A receipt from another engine is never accepted for release.</summary>
    public sealed record VariantIdentity(CoreHlsProjectRetentionV1 Source, string VariantProjectId,
        Guid RetentionId, ImmutableArray<CoreHlsCompilerStageRootV1> Roots);

    public VariantIdentity Retain(CoreHlsProjectRetentionV1 project, string variantProjectId,
        IReadOnlyList<CoreHlsCompilerStageRootV1> selected, CancellationToken token)
    {
        var roots = selected.Take(257).ToArray();
        if (roots.Length is < 1 or > 256 || roots.Length != selected.Count || roots.Distinct().Count() != roots.Length)
            throw new InvalidDataException("Expected a bounded, distinct set of retained compiler roots.");
        var current = bridge.GetCompilerStageRoots(project, token).ToHashSet();
        if (roots.Any(root => root is not { WorkspaceOwned: true } || !current.Contains(root)))
            throw new InvalidDataException("Selection is outside the retained project.");
        var receipt = bridge.RetainPhysicalVariant(project, variantProjectId, roots, token);
        return new(receipt.Source, receipt.Variant.ProjectId, receipt.RetentionId, receipt.Roots.ToImmutableArray());
    }

    private CoreHlsVariantRetentionV1 Rebind(VariantIdentity selection, CancellationToken token)
    {
        if (selection.RetentionId == Guid.Empty || selection.Roots.IsDefaultOrEmpty || selection.Roots.Length > 256 ||
            selection.Roots.Any(root => root is not { WorkspaceOwned: true }))
            throw new InvalidDataException("Incomplete retained variant identity.");
        return bridge.ReacquirePhysicalVariant(selection.Source, selection.VariantProjectId,
            selection.RetentionId, selection.Roots, token);
    }

    public CoreHlsProjectRetentionV1 Reacquire(VariantIdentity selection, CancellationToken token) =>
        Rebind(selection, token).Variant;

    public void Release(VariantIdentity selection, CancellationToken token) =>
        bridge.ReleasePhysicalVariant(Rebind(selection, token), token);

    /// <summary>The prefix contains HB artifact addresses supplied by Core, never graph
    /// digests or manifest hashes. The SDK performs the authoritative intersection.</summary>
    public ImmutableArray<CoreHlsCompilerStageRootV1> FindCheckpoints(CoreHlsProjectRetentionV1 project,
        IReadOnlyList<string> corePrefixArtifacts, CancellationToken token)
    {
        var prefix = corePrefixArtifacts.Take(257).ToArray();
        if (prefix.Length > 256 || prefix.Length != corePrefixArtifacts.Count ||
            prefix.Any(p => p is not { Length: 64 } || !p.All(char.IsAsciiHexDigitLower)))
            throw new InvalidDataException("Invalid compiler prefix addresses.");
        var found = bridge.FindCompilerCheckpoints(project, prefix, token);
        if (found.Roots.Count > 1024 || found.Roots.Any(root => root is not { WorkspaceOwned: true, Stage: "checkpoint" }))
            throw new InvalidDataException("Invalid authoritative compiler checkpoint selection.");
        return found.Roots.ToImmutableArray();
    }

    private CSharpHlsStageCheckpoint FindRamBir(CoreHlsProjectRetentionV1 project,
        CSharpHlsSavedRamVariant baseline, IReadOnlyList<string> corePrefixArtifacts, CancellationToken token)
    {
        var candidates = FindCheckpoints(project, corePrefixArtifacts, token);
        long remaining = 128L * 1024 * 1024;
        CSharpHlsStageCheckpoint? found = null;
        foreach (var candidate in candidates)
        {
            token.ThrowIfCancellationRequested();
            if (baseline.BirCheckpointSha256 is { } manifest &&
                !string.Equals(manifest, candidate.StageKeySha256, StringComparison.OrdinalIgnoreCase)) continue;
            if (!bridge.WithRetainedCompilerCheckpoint(project, candidate.StageKeySha256, bytes =>
            {
                // HB holds the project lock here. Never call back into the engine.
                remaining -= bytes.Length;
                if (remaining < 0) throw new InvalidDataException("RAM discovery byte budget exceeded.");
                CheckDigest(bytes, candidate.StageKeySha256);
                var pins = CSharpHlsProducerHost.InspectRamBir(bytes, discovery: true);
                if (pins is null || !string.Equals(pins.BoundarySha256, baseline.Architecture.RamBirSha256,
                    StringComparison.OrdinalIgnoreCase)) return;
                if (found is not null)
                    throw new InvalidDataException("Ambiguous RAM BIR. Select an explicit retained checkpoint.");
                found = new(candidate.StageKeySha256, bytes.ToArray());
            }, token))
                throw new InvalidDataException("The retained checkpoint closure changed during discovery.");
        }
        token.ThrowIfCancellationRequested();
        return found ?? throw new InvalidDataException("No retained RAM BIR matches the selected variant.");
    }

    public CSharpHlsStageCheckpoint OpenCheckpoint(CoreHlsProjectRetentionV1 project,
        CoreHlsCompilerStageRootV1 selected, CancellationToken token)
    {
        if (selected is not { Stage: "checkpoint", WorkspaceOwned: true } ||
            !bridge.GetCompilerStageRoots(project, token).Contains(selected))
            throw new InvalidDataException("Checkpoint is not retained by this project.");
        byte[]? frozen = null;
        if (!bridge.WithRetainedCompilerCheckpoint(project, selected.StageKeySha256, bytes =>
        {
            if (bytes.Length is < 1 or > 64 * 1024 * 1024) throw new InvalidDataException("Oversized compiler checkpoint.");
            CheckDigest(bytes, selected.StageKeySha256);
            frozen = bytes.ToArray();
        }, token) || frozen is null)
            throw new InvalidDataException("Retained checkpoint closure is unavailable.");
        token.ThrowIfCancellationRequested();
        return new(selected.StageKeySha256, frozen);
    }
}
#endif
