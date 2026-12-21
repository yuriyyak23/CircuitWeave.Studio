using System.Text.Json;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Model;
using CircuitWeave.Studio.Export;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.Traces;
using CircuitWeave.Studio.Traces.VcdIndex;
using CircuitWeave.Studio.Presentation;
using System.Text.Json.Nodes;

static void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException("Studio smoke: " + message);
}
if (args.Length == 1 && args[0] == "--workspace-copy-budget-smoke")
{
    const long projectLimit = 128L * 1024 * 1024;
    const long artifactLimit = 32L * 1024 * 1024;
    Check(StudioWorkspaceLoader.RemainingArtifactLimit(0) == artifactLimit,
        "first artifact keeps the per-artifact cap");
    Check(StudioWorkspaceLoader.RemainingArtifactLimit(projectLimit - artifactLimit) == artifactLimit,
        "remaining aggregate budget is capped by the per-artifact limit");
    Check(StudioWorkspaceLoader.RemainingArtifactLimit(projectLimit - 1) == 1,
        "aggregate budget passes only the final byte");
    Check(StudioWorkspaceLoader.RemainingArtifactLimit(projectLimit) == 0,
        "aggregate budget reaches zero exactly");

    using (MemoryStream emptyInput = new MemoryStream())
    using (MemoryStream emptyOutput = new MemoryStream())
    {
        (string Hash, long Length) empty = await StudioWorkspaceLoader.CopyAndHashContentAsync(emptyInput, emptyOutput,
            0, CancellationToken.None, "aggregate limit exceeded");
        Check(empty.Length == 0 && emptyOutput.Length == 0 && empty.Hash ==
            Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Array.Empty<byte>())).ToLowerInvariant(),
            "zero remaining budget accepts an empty artifact with the empty digest");
    }

    using (MemoryStream zeroInput = new MemoryStream([1], writable: false))
    using (MemoryStream zeroOutput = new MemoryStream())
    {
        bool refused = false;
        try
        {
            _ = await StudioWorkspaceLoader.CopyAndHashContentAsync(zeroInput, zeroOutput,
                0, CancellationToken.None, "aggregate limit exceeded");
        }
        catch (InvalidDataException ex) when (ex.Message == "aggregate limit exceeded") { refused = true; }
        Check(refused && zeroOutput.Length == 0,
            "zero remaining budget refuses a nonempty artifact before writing");
    }

    const int copyLimit = 64 * 1024 + 1;
    byte[] exactBytes = Enumerable.Range(0, copyLimit).Select(i => (byte)(i * 31)).ToArray();
    using (MemoryStream exactInput = new MemoryStream(exactBytes, writable: false))
    using (MemoryStream exactOutput = new MemoryStream())
    {
        (string Hash, long Length) captured = await StudioWorkspaceLoader.CopyAndHashContentAsync(exactInput, exactOutput,
            copyLimit, CancellationToken.None, "aggregate limit exceeded");
        Check(captured.Length == copyLimit && exactOutput.Length == copyLimit &&
            captured.Hash == Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(exactBytes)).ToLowerInvariant(),
            "bounded copy accepts exact remaining budget and preserves its byte digest");
    }

    byte[] overBytes = new byte[copyLimit + 2];
    using (MemoryStream overInput = new MemoryStream(overBytes, writable: false))
    using (MemoryStream overOutput = new MemoryStream())
    {
        bool refused = false;
        try
        {
            _ = await StudioWorkspaceLoader.CopyAndHashContentAsync(overInput, overOutput,
                copyLimit, CancellationToken.None, "aggregate limit exceeded");
        }
        catch (InvalidDataException ex) when (ex.Message == "aggregate limit exceeded") { refused = true; }
        Check(refused && overOutput.Length == 64 * 1024 && overOutput.Length <= copyLimit,
            "stream growth past remaining aggregate budget is refused before excess bytes are written");
    }

    using (MemoryStream cancelledInput = new MemoryStream(exactBytes, writable: false))
    using (MemoryStream cancelledOutput = new MemoryStream())
    using (CancellationTokenSource cancellation = new CancellationTokenSource())
    {
        cancellation.Cancel();
        bool cancelled = false;
        try
        {
            _ = await StudioWorkspaceLoader.CopyAndHashContentAsync(cancelledInput, cancelledOutput,
                copyLimit, cancellation.Token, "aggregate limit exceeded");
        }
        catch (OperationCanceledException) { cancelled = true; }
        Check(cancelled && cancelledOutput.Length == 0,
            "cancelled bounded copy writes no staged bytes");
    }

    using (CancellationTokenSource midCopyCancellation = new CancellationTokenSource())
    using (CancellingReadStream midCopyInput = new CancellingReadStream(exactBytes, midCopyCancellation))
    using (MemoryStream midCopyOutput = new MemoryStream())
    {
        bool cancelled = false;
        try
        {
            _ = await StudioWorkspaceLoader.CopyAndHashContentAsync(midCopyInput, midCopyOutput,
                copyLimit, midCopyCancellation.Token, "aggregate limit exceeded");
        }
        catch (OperationCanceledException) { cancelled = true; }
        Check(cancelled && midCopyOutput.Length > 0 && midCopyOutput.Length <= copyLimit,
            "mid-copy cancellation stops after a bounded partial write");
    }

    Console.WriteLine("Workspace aggregate capture budget smoke: PASS (10 assertions; no EDA execution).");
    return;
}
if (args.Length == 2 && args[0] is "--collected-admission-source" or "--ranked-admission-source" or "--fairness-admission-source" or "--nomination-admission-source" or "--nomination-repeat-source")
{
    StudioLoadResult<StudioWorkspaceSession> loaded = await new StudioWorkspaceLoader().OpenAsync(Path.GetFullPath(args[1]));
    Check(loaded.Success && loaded.Value is not null && loaded.Value.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
        loaded.Value.Graph.Nodes.Count(n => n.Kind == StudioGraphNodeKind.Module) == (args[0] is "--fairness-admission-source" or "--nomination-admission-source" or "--nomination-repeat-source" ? 17 : args[0] == "--ranked-admission-source" ? 15 : 13) && loaded.Value.Graph.Nodes.Count > 3000 &&
        loaded.Value.SourceInventory is not null && loaded.Value.Artifacts.Any(a => a.Artifact.Id == "captured-sources"), "collected admission publication: " + loaded.Error);
    StudioWorkspaceSession session = loaded.Value!;
    foreach ((string? id, string? symbol) in new[] {
        ("instance:smt_collected_scored_admission_projection:scored_admission", "PackBundleIntraCoreSmt"),
        ("instance:smt_scored_ordered_admission_projection:score0", "GetBankPressureScore") })
    {
        StudioSourceLocation? origin = InstanceTargetSource.Resolve(session.Graph, session.SourceMap, id);
        Check(origin?.Symbol?.EndsWith("." + symbol, StringComparison.Ordinal) == true &&
            CapturedNodeSource.Excerpt(session, origin)?.Contains(symbol, StringComparison.Ordinal) == true,
            "instance target captured source " + id);
        Check(CapturedNodeSource.Excerpt(session, origin! with { Line = origin!.Line + 1 }) is null,
            "unmapped source coordinate is refused");
    }
    if(args[0] is "--ranked-admission-source" or "--fairness-admission-source" or "--nomination-admission-source" or "--nomination-repeat-source")
    {
        StudioSourceLocation? origin =InstanceTargetSource.Resolve(session.Graph,session.SourceMap,"instance:smt_ranked_collected_admission_projection:ranking");
        Check(origin?.Symbol?.EndsWith(".GetCreditRankedOrder",StringComparison.Ordinal)==true && CapturedNodeSource.Excerpt(session,origin)?.Contains("GetCreditRankedOrder",StringComparison.Ordinal)==true,"ranking instance captured source");
    }
    if(args[0] is "--fairness-admission-source" or "--nomination-admission-source" or "--nomination-repeat-source")
    {
        string instanceId =args[0] is "--nomination-admission-source" or "--nomination-repeat-source" ? "instance:smt_nomination_fairness_admission_projection:fairness_update" : "instance:smt_fairness_ranked_admission_projection:fairness_update";
        StudioSourceLocation? origin =InstanceTargetSource.Resolve(session.Graph,session.SourceMap,instanceId);
        Check(origin?.Symbol?.EndsWith(".AccumulateFairnessCredits",StringComparison.Ordinal)==true && CapturedNodeSource.Excerpt(session,origin)?.Contains("AccumulateFairnessCredits",StringComparison.Ordinal)==true,"fairness instance captured source");
    }
    Console.WriteLine("Collected admission hierarchy and captured instance sources loaded; hardware remains unqualified."); return;
}
if (args.Length == 2 && args[0] == "--admission-decision")
{
    StudioLoadResult<StudioWorkspaceSession> loaded =await new StudioWorkspaceLoader().OpenAsync(Path.GetFullPath(args[1]));
    Check(loaded.Success&&loaded.Value is not null&&loaded.Value.Graph.Trust==StudioDocumentTrust.StructuralOnly&&loaded.Value.Graph.Nodes.Count(n=>n.Kind==StudioGraphNodeKind.Module)==7&&loaded.Value.Graph.Nodes.Count(n=>n.Kind==StudioGraphNodeKind.Instance)==6&&loaded.Value.Artifacts.Any(a=>a.Artifact.Id=="windows-candidate-rtl")&&loaded.Value.Artifacts.Any(a=>a.Artifact.Id=="windows-candidate-waveform")&&loaded.Value.Signals?.Signals.Any(s=>s.HierarchicalName.EndsWith(".stage_b_evaluated",StringComparison.Ordinal))==true,"admission decision hierarchy load: "+loaded.Error);
    StudioSourceLocation origin =loaded.Value!.SourceMap!.Mappings.Single(m=>m.GraphNodeId=="module:smt_candidate_admission_projection").Source;
    Check(loaded.Value.Graph.Nodes.Any(n=>n.DisplayName=="next_occupancy")&&loaded.Value.Graph.Nodes.Any(n=>n.DisplayName=="next_occupied2"),"admission occupancy next values are visible");
    Check(origin.Symbol=="YAKSys_Hybrid_CPU.Core.MicroOpScheduler.PackBundleIntraCoreSmt"&&CapturedNodeSource.Excerpt(loaded.Value,origin)?.Contains("PackBundleIntraCoreSmt",StringComparison.Ordinal)==true,"SMT admission source resolves");
    StudioSourceLocation? child =InstanceTargetSource.Resolve(loaded.Value.Graph,loaded.Value.SourceMap,"instance:smt_candidate_admission_projection:stage_b");Check(child?.Symbol=="YAKSys_Hybrid_CPU.Core.MicroOpScheduler.TryMaterializeLane","Stage B source resolves");
    StudioSourceInventorySymbol type =loaded.Value.SourceInventory!.Symbols.Single(s=>s.Symbol=="global::YAKSys_Hybrid_CPU.Core.MicroOpScheduler"); StudioSourceInventoryMember member =type.Members!.Single(m=>m.Id.StartsWith("M:YAKSys_Hybrid_CPU.Core.MicroOpScheduler.PackBundleIntraCoreSmt(",StringComparison.Ordinal));
    Check(member.ProducerStageStatus?.Simulation.Contains("12000",StringComparison.Ordinal)==true&&member.ProducerStageStatus.IndependentVerification.Contains("unqualified",StringComparison.Ordinal),"admission status remains bounded");
    Console.WriteLine("Single-candidate A/B hierarchy and source loaded; SMT state remains unqualified.");return;
}
if (args.Length == 2 && args[0] == "--stage-a-capacity")
{
    StudioLoadResult<StudioWorkspaceSession> loaded =await new StudioWorkspaceLoader().OpenAsync(Path.GetFullPath(args[1]));
    Check(loaded.Success&&loaded.Value is not null&&loaded.Value.Graph.Trust==StudioDocumentTrust.StructuralOnly&&
        loaded.Value.Graph.Nodes.Count(n=>n.Kind==StudioGraphNodeKind.Module)==3&&loaded.Value.Graph.Nodes.Count(n=>n.Kind==StudioGraphNodeKind.Instance)==2&&
        loaded.Value.Artifacts.Any(a=>a.Artifact.Id=="windows-candidate-rtl")&&loaded.Value.Artifacts.Any(a=>a.Artifact.Id=="windows-candidate-waveform")&&
        loaded.Value.Signals?.Signals.Any(s=>s.HierarchicalName.EndsWith(".reject_reason",StringComparison.Ordinal))==true,"Stage A capacity hierarchy load: "+loaded.Error);
    StudioSourceLocation? source =InstanceTargetSource.Resolve(loaded.Value!.Graph,loaded.Value.SourceMap,"instance:stage_a_capacity_projection:capacity");
    Check(source?.Symbol=="YAKSys_Hybrid_CPU.Core.SlotClassCapacityState.HasFreeCapacity"&&CapturedNodeSource.Excerpt(loaded.Value,source)?.Contains("HasFreeCapacity",StringComparison.Ordinal)==true,"capacity instance source resolves");
    StudioSourceInventorySymbol type =loaded.Value.SourceInventory!.Symbols.Single(s=>s.Symbol=="global::YAKSys_Hybrid_CPU.Core.SlotClassCapacityState"); StudioSourceInventoryMember member =type.Members!.Single(m=>m.Id.StartsWith("M:YAKSys_Hybrid_CPU.Core.SlotClassCapacityState.HasFreeCapacity(",StringComparison.Ordinal));
    Check(member.ProducerStageStatus?.Simulation.Contains("20000",StringComparison.Ordinal)==true&&member.ProducerStageStatus.IndependentVerification.Contains("unqualified",StringComparison.Ordinal),"capacity status remains bounded");
    Console.WriteLine("Stage A capacity hierarchy and captured source loaded; scheduler state remains unqualified.");return;
}
if (args.Length == 2 && args[0] == "--stage-a-control")
{
    StudioLoadResult<StudioWorkspaceSession> loaded =await new StudioWorkspaceLoader().OpenAsync(Path.GetFullPath(args[1]));
    Check(loaded.Success && loaded.Value is not null && loaded.Value.Graph.Trust==StudioDocumentTrust.StructuralOnly &&
        loaded.Value.Graph.Nodes.Any(n=>n.Id=="module:stage_a_control_projection") && loaded.Value.Artifacts.Any(a=>a.Artifact.Id=="windows-candidate-rtl") &&
        loaded.Value.Artifacts.Any(a=>a.Artifact.Id=="windows-candidate-waveform") && loaded.Value.Signals?.Signals.Any(s=>s.HierarchicalName.EndsWith(".reject_reason",StringComparison.Ordinal))==true,"Stage A candidate and waveform load: "+loaded.Error);
    StudioSourceLocation origin =loaded.Value!.SourceMap!.Mappings.Single(m=>m.GraphNodeId=="module:stage_a_control_projection").Source;
    Check(origin.Symbol=="YAKSys_Hybrid_CPU.Core.MicroOpScheduler.TryClassAdmission" && CapturedNodeSource.Excerpt(loaded.Value,origin)?.Contains("TryClassAdmission",StringComparison.Ordinal)==true,"Stage A source resolves");
    StudioSourceInventorySymbol type =loaded.Value.SourceInventory!.Symbols.Single(s=>s.Symbol=="global::YAKSys_Hybrid_CPU.Core.MicroOpScheduler");
    StudioSourceInventoryMember member =type.Members!.Single(m=>m.Id.StartsWith("M:YAKSys_Hybrid_CPU.Core.MicroOpScheduler.TryClassAdmission(",StringComparison.Ordinal));
    Check(member.ProducerStageStatus?.Simulation.Contains("12000",StringComparison.Ordinal)==true && member.ProducerStageStatus.IndependentVerification.Contains("unqualified",StringComparison.Ordinal),"Stage A status remains bounded");
    Console.WriteLine("Stage A control and captured source loaded; gate implementations remain external.");return;
}
if (args.Length == 2 && args[0] == "--stage-b")
{
    StudioLoadResult<StudioWorkspaceSession> loaded =await new StudioWorkspaceLoader().OpenAsync(Path.GetFullPath(args[1]));
    Check(loaded.Success && loaded.Value is not null && loaded.Value.Graph.Trust==StudioDocumentTrust.StructuralOnly &&
        loaded.Value.Graph.Nodes.Count(n=>n.Kind==StudioGraphNodeKind.Module)==3 && loaded.Value.Graph.Nodes.Count(n=>n.Kind==StudioGraphNodeKind.Instance)==2 &&
        loaded.Value.Artifacts.Any(a=>a.Artifact.Id=="windows-candidate-rtl") && loaded.Value.Artifacts.Any(a=>a.Artifact.Id=="windows-candidate-waveform") &&
        loaded.Value.Signals?.Signals.Any(s=>s.HierarchicalName.EndsWith(".reject_reason",StringComparison.Ordinal))==true,"Stage B hierarchy and waveform load: "+loaded.Error);
    StudioSourceLocation origin =loaded.Value!.SourceMap!.Mappings.Single(m=>m.GraphNodeId=="module:stage_b_lane_materialization_projection").Source;
    Check(origin.Symbol=="YAKSys_Hybrid_CPU.Core.MicroOpScheduler.TryMaterializeLane" && CapturedNodeSource.Excerpt(loaded.Value,origin)?.Contains("TryMaterializeLane",StringComparison.Ordinal)==true,"Stage B source resolves");
    StudioSourceInventorySymbol type =loaded.Value.SourceInventory!.Symbols.Single(s=>s.Symbol=="global::YAKSys_Hybrid_CPU.Core.MicroOpScheduler");
    StudioSourceInventoryMember member =type.Members!.Single(m=>m.Id.StartsWith("M:YAKSys_Hybrid_CPU.Core.MicroOpScheduler.TryMaterializeLane(",StringComparison.Ordinal));
    Check(member.ProducerStageStatus?.Simulation.Contains("20000",StringComparison.Ordinal)==true && member.ProducerStageStatus.IndependentVerification.Contains("unqualified",StringComparison.Ordinal),"Stage B status remains bounded");
    Console.WriteLine("Stage B hierarchy and captured source loaded; scheduler state remains unqualified.");return;
}
if (args.Length == 2 && args[0] == "--lane-chooser")
{
    StudioLoadResult<StudioWorkspaceSession> loaded =await new StudioWorkspaceLoader().OpenAsync(Path.GetFullPath(args[1]));
    Check(loaded.Success && loaded.Value is not null && loaded.Value.Graph.Trust==StudioDocumentTrust.StructuralOnly &&
        loaded.Value.Graph.Nodes.Any(n=>n.Id=="module:replay_lane_chooser_projection") && loaded.Value.Artifacts.Any(a=>a.Artifact.Id=="windows-candidate-rtl") &&
        loaded.Value.Artifacts.Any(a=>a.Artifact.Id=="windows-candidate-waveform") && loaded.Value.Signals?.Signals.Any(s=>s.HierarchicalName.EndsWith(".selected_lane",StringComparison.Ordinal))==true,
        "lane chooser candidate and waveform load: "+loaded.Error);
    StudioSourceLocation origin =loaded.Value!.SourceMap!.Mappings.Single(m=>m.GraphNodeId=="module:replay_lane_chooser_projection").Source;
    Check(origin.Symbol=="YAKSys_Hybrid_CPU.Core.DeterministicLaneChooser.SelectWithReplayHint" && CapturedNodeSource.Excerpt(loaded.Value,origin)?.Contains("SelectWithReplayHint",StringComparison.Ordinal)==true,
        "lane chooser source resolves from captured bytes");
    StudioSourceInventorySymbol type =loaded.Value.SourceInventory!.Symbols.Single(s=>s.Symbol=="global::YAKSys_Hybrid_CPU.Core.DeterministicLaneChooser");
    Check(type.ProducerStageStatus?.Simulation.Contains("7168",StringComparison.Ordinal)==true && type.ProducerStageStatus.IndependentVerification.Contains("unqualified",StringComparison.Ordinal),"lane chooser producer status remains bounded");
    Console.WriteLine("Replay lane chooser and captured source loaded; scheduling remains unqualified."); return;
}
if (args.Length == 2 && args[0] == "--slot-class-mask")
{
    StudioLoadResult<StudioWorkspaceSession> loaded = await new StudioWorkspaceLoader().OpenAsync(Path.GetFullPath(args[1]));
    Check(loaded.Success && loaded.Value is not null && loaded.Value.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
        loaded.Value.Graph.Nodes.Any(n => n.Id == "module:slot_class_mask_projection") &&
        loaded.Value.Artifacts.Any(a => a.Artifact.Id == "windows-candidate-rtl") && loaded.Value.Artifacts.Any(a => a.Artifact.Id == "windows-candidate-waveform") &&
        loaded.Value.Signals?.Signals.Any(s => s.HierarchicalName.EndsWith(".lane_mask", StringComparison.Ordinal)) == true,
        "slot class mask candidate and waveform load: " + loaded.Error);
    StudioSourceLocation origin = loaded.Value!.SourceMap!.Mappings.Single(m => m.GraphNodeId == "module:slot_class_mask_projection").Source;
    Check(origin.Symbol == "YAKSys_Hybrid_CPU.Core.SlotClassLaneMap.GetLaneMask" && CapturedNodeSource.Excerpt(loaded.Value, origin)?.Contains("GetLaneMask", StringComparison.Ordinal) == true,
        "slot class source resolves from captured bytes");
    StudioSourceInventorySymbol type = loaded.Value.SourceInventory!.Symbols.Single(s => s.Symbol == "global::YAKSys_Hybrid_CPU.Core.SlotClassLaneMap");
    Check(type.ProducerStageStatus?.Simulation.Contains("256", StringComparison.Ordinal) == true && type.ProducerStageStatus.IndependentVerification.Contains("unqualified", StringComparison.Ordinal),
        "slot class producer status remains bounded");
    Console.WriteLine("Slot class mask and captured source loaded; scheduling remains unqualified."); return;
}
if (args.Length == 2 && args[0] == "--opcode-bundle")
{
    StudioLoadResult<StudioWorkspaceSession> loaded = await new StudioWorkspaceLoader().OpenAsync(Path.GetFullPath(args[1]));
    Check(loaded.Success && loaded.Value is not null && loaded.Value.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
        loaded.Value.Graph.Nodes.Count(n => n.Kind == StudioGraphNodeKind.Module) == 6 && loaded.Value.Graph.Nodes.Count(n => n.Kind == StudioGraphNodeKind.Instance) == 33 &&
        Enumerable.Range(0, 8).All(i => loaded.Value.Graph.Edges.Any(e => e.FromId == "instance:raw_bundle_projection:slot" + i + "_opcode_lookup" &&
            e.ToId == "module:opcode_outcome_projection" && e.Kind == StudioGraphEdgeKind.Instantiates)) &&
        loaded.Value.Artifacts.Any(a => a.Artifact.Id == "windows-candidate-rtl") && loaded.Value.Artifacts.Any(a => a.Artifact.Id == "windows-candidate-waveform") &&
        Enumerable.Range(0, 8).All(i => loaded.Value.Signals?.Signals.Any(s => s.HierarchicalName.EndsWith(".slot" + i + "_outcome", StringComparison.Ordinal)) == true),
        "opcode bundle hierarchy and artifacts load: " + loaded.Error);
    StudioSourceLocation? source = InstanceTargetSource.Resolve(loaded.Value!.Graph, loaded.Value.SourceMap, "instance:raw_bundle_projection:slot0_opcode_lookup");
    Check(source?.Symbol == "YAKSys_Hybrid_CPU.Core.Decoder.OpcodeDescriptorLookup.TryLookup" && CapturedNodeSource.Excerpt(loaded.Value, source)?.Contains("TryLookup", StringComparison.Ordinal) == true,
        "opcode classifier instance source resolves");
    StudioSourceInventorySymbol lookup = loaded.Value.SourceInventory!.Symbols.Single(s => s.Symbol == "global::YAKSys_Hybrid_CPU.Core.Decoder.OpcodeDescriptorLookup");
    Check(lookup.ProducerStageStatus?.Simulation.Contains("65536", StringComparison.Ordinal) == true && lookup.ProducerStageStatus.IndependentVerification.Contains("unqualified", StringComparison.Ordinal),
        "opcode status remains bounded");
    Console.WriteLine("Eight opcode classifiers and captured source loaded; occupied legality remains unqualified."); return;
}
if (args.Length == 2 && args[0] == "--opcode-outcome")
{
    StudioLoadResult<StudioWorkspaceSession> loaded = await new StudioWorkspaceLoader().OpenAsync(Path.GetFullPath(args[1]));
    Check(loaded.Success && loaded.Value is not null && loaded.Value.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
        loaded.Value.Graph.Nodes.Any(n => n.Id == "module:opcode_outcome_projection") &&
        loaded.Value.Artifacts.Any(a => a.Artifact.Id == "windows-candidate-rtl") && loaded.Value.Artifacts.Any(a => a.Artifact.Id == "windows-candidate-waveform") &&
        loaded.Value.SourceInventory?.Symbols.Any(s => s.Symbol == "global::YAKSys_Hybrid_CPU.Core.Decoder.OpcodeDescriptorLookup") == true,
        "opcode outcome candidate and artifacts load: " + loaded.Error);
    StudioSourceLocation origin = loaded.Value!.SourceMap!.Mappings.Single(m => m.GraphNodeId == "module:opcode_outcome_projection").Source;
    Check(origin.Symbol == "YAKSys_Hybrid_CPU.Core.Decoder.OpcodeDescriptorLookup.TryLookup" &&
        CapturedNodeSource.Excerpt(loaded.Value, origin)?.Contains("TryLookup", StringComparison.Ordinal) == true,
        "opcode lookup source resolves from captured bytes");
    Console.WriteLine("Opcode outcome structural snapshot and captured source loaded; no decoder proof."); return;
}
if (args.Length == 2 && args[0] == "--raw-bundle-source-refusal")
{
    StudioLoadResult<StudioWorkspaceSession> loaded =await new StudioWorkspaceLoader().OpenAsync(Path.GetFullPath(args[1]));
    Check(!loaded.Success && loaded.Error?.Contains("Raw-bundle provenance source differs",StringComparison.Ordinal)==true,"raw bundle source mismatch refused: "+loaded.Error);
    Console.WriteLine("Invalid raw-bundle source provenance rejected."); return;
}
if (args.Length == 2 && args[0] is "--raw-bundle" or "--raw-bundle-rtl" or "--raw-bundle-source")
{
    StudioLoadResult<StudioWorkspaceSession> loaded =await new StudioWorkspaceLoader().OpenAsync(Path.GetFullPath(args[1]));
    Check(loaded.Success && loaded.Value is not null && loaded.Value.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
        (args[0]=="--raw-bundle" ? loaded.Value.Graph.Nodes.Count(n=>n.Kind==StudioGraphNodeKind.Module)==2 && loaded.Value.Graph.Nodes.Count(n=>n.Kind==StudioGraphNodeKind.Instance)==8 :
            (loaded.Value.Graph.Nodes.Count(n=>n.Kind==StudioGraphNodeKind.Module)==4 && loaded.Value.Graph.Nodes.Count(n=>n.Kind==StudioGraphNodeKind.Instance)==24) ||
            (loaded.Value.Graph.Nodes.Count(n=>n.Kind==StudioGraphNodeKind.Module)==5 && loaded.Value.Graph.Nodes.Count(n=>n.Kind==StudioGraphNodeKind.Instance)==25)) &&
        Enumerable.Range(0,8).All(i=>loaded.Value.Graph.Edges.Any(e=>e.FromId=="instance:raw_bundle_projection:slot"+i+"_reader" && e.ToId=="module:raw_slot_projection" && e.Kind==StudioGraphEdgeKind.Instantiates)) &&
        loaded.Value.SourceMap?.Mappings.Any(m=>m.GraphNodeId=="module:raw_bundle_projection" && m.Source.Symbol=="YAKSys_Hybrid_CPU.Core.Decoder.RawBundleReader.Read") == true &&
        (args[0]=="--raw-bundle" || loaded.Value.SourceMap?.Mappings.Any(m=>m.GraphNodeId=="module:raw_slot_empty_projection" && m.Source.Symbol=="YAKSys_Hybrid_CPU.Core.Decoder.DeclarativeDecoderPipeline.TryDecodeBundle") == true) &&
        (args[0]=="--raw-bundle" || loaded.Value.SourceMap?.Mappings.Any(m=>m.GraphNodeId=="module:raw_slot_zero_carrier_projection" && m.Source.Symbol=="YAKSys_Hybrid_CPU.Core.Decoder.DeclarativeDecoderPipeline.TryDecodeEmptySlot") == true) &&
        (args[0] is "--raw-bundle-rtl" or "--raw-bundle-source" ? loaded.Value.Artifacts.Any(a=>a.Artifact.Id=="windows-candidate-rtl") && loaded.Value.Artifacts.Any(a=>a.Artifact.Id=="windows-candidate-receipt") && loaded.Value.Artifacts.Any(a=>a.Artifact.Id=="windows-candidate-waveform") && loaded.Value.Signals?.Signals.Any(s=>s.HierarchicalName.EndsWith(".valid",StringComparison.Ordinal))==true : !loaded.Value.Artifacts.Any(a=>a.Artifact.Kind==StudioArtifactKind.SystemVerilog)),"raw bundle hierarchy and source map: "+loaded.Error);
    if(args[0]=="--raw-bundle-source")
    {
        StudioSourceInventorySymbol bundleType = loaded.Value!.SourceInventory!.Symbols.Single(s => s.Symbol == "global::YAKSys_Hybrid_CPU.Core.Decoder.RawBundleReader");
        Check(bundleType.ProducerStageStatus?.Simulation.Contains("768", StringComparison.Ordinal) == true &&
            bundleType.ProducerStageStatus.IndependentVerification.Contains("unqualified", StringComparison.Ordinal),
            "bundle type exposes bounded producer status");
        StudioSourceInventoryMember bundleRead = bundleType.Members!.Single(m => m.Id == "M:YAKSys_Hybrid_CPU.Core.Decoder.RawBundleReader.Read(System.ReadOnlySpan{HybridCPU_ISE.Arch.VLIW_Instruction})");
        Check(bundleRead.ProducerStageStatus?.Simulation.Contains("768", StringComparison.Ordinal) == true &&
            bundleRead.ProducerStageStatus.IndependentVerification.Contains("unqualified", StringComparison.Ordinal),
            "bundle source inventory exposes bounded producer status");
        StudioSourceInventorySymbol decoderType = loaded.Value.SourceInventory.Symbols.Single(s => s.Symbol == "global::YAKSys_Hybrid_CPU.Core.Decoder.DeclarativeDecoderPipeline");
        StudioSourceInventoryMember emptyGuard = decoderType.Members!.Single(m => m.Id.StartsWith("M:YAKSys_Hybrid_CPU.Core.Decoder.DeclarativeDecoderPipeline.TryDecodeEmptySlot(", StringComparison.Ordinal));
        Check(emptyGuard.ProducerStageStatus?.Simulation.Contains("Twenty cases", StringComparison.Ordinal) == true &&
            emptyGuard.ProducerStageStatus.IndependentVerification.Contains("unqualified", StringComparison.Ordinal),
            "empty-slot guard exposes bounded producer status");
        Check(SourceMappedNodes.ForMember(loaded.Value, bundleType, bundleRead).Any(n => n.Id == "module:raw_bundle_projection"),
            "source member navigates to mapped bundle module");
        StudioSourceInventory ambiguousInventory = loaded.Value.SourceInventory with { Symbols = loaded.Value.SourceInventory.Symbols.Append(bundleType with { Assembly = "DuplicateAssembly" }).ToArray() };
        Check(SourceMappedNodes.ForMember(loaded.Value with { SourceInventory = ambiguousInventory }, bundleType, bundleRead).Count == 0,
            "ambiguous source identity does not navigate to graph");
        Check(loaded.Value!.Signals?.Signals.Any(s=>s.HierarchicalName.Contains(".dut.slot0_zero_carrier.",StringComparison.Ordinal))==true,"nested bundle waveform signals loaded");
        StudioSourceLocation parent =loaded.Value!.SourceMap!.Mappings.Single(m=>m.GraphNodeId=="module:raw_bundle_projection").Source;
        StudioSourceLocation? child =InstanceTargetSource.Resolve(loaded.Value.Graph,loaded.Value.SourceMap,"instance:raw_bundle_projection:slot0_reader");
        Check(CapturedNodeSource.Excerpt(loaded.Value,parent)?.Contains("RawBundle Read",StringComparison.Ordinal)==true && child?.Symbol=="YAKSys_Hybrid_CPU.Core.Decoder.RawSlotReader.Read" && CapturedNodeSource.Excerpt(loaded.Value,child)?.Contains("RawSlot Read",StringComparison.Ordinal)==true,"bundle parent and child captured source resolve");
        StudioSourceLocation? classifier =InstanceTargetSource.Resolve(loaded.Value.Graph,loaded.Value.SourceMap,"instance:raw_bundle_projection:slot0_empty_classifier");
        Check(classifier?.Symbol=="YAKSys_Hybrid_CPU.Core.Decoder.DeclarativeDecoderPipeline.TryDecodeBundle" && classifier.Line==1184 &&
            CapturedNodeSource.Excerpt(loaded.Value,classifier)?.Contains("TryDecodeBundle",StringComparison.Ordinal)==true,"overloaded classifier source resolves by mapped coordinate");
        StudioSourceLocation? zeroCarrier =InstanceTargetSource.Resolve(loaded.Value.Graph,loaded.Value.SourceMap,"instance:raw_bundle_projection:slot0_zero_carrier");
        Check(zeroCarrier?.Symbol=="YAKSys_Hybrid_CPU.Core.Decoder.DeclarativeDecoderPipeline.TryDecodeEmptySlot" && CapturedNodeSource.Excerpt(loaded.Value,zeroCarrier)?.Contains("TryDecodeEmptySlot",StringComparison.Ordinal)==true,"zero-carrier guard source resolves");
        if (loaded.Value.Graph.Nodes.Any(n => n.Id == "module:empty_slot_prefix_projection"))
        {
            Check(decoderType.ProducerStageStatus?.Simulation.Contains("1028", StringComparison.Ordinal) == true &&
                decoderType.ProducerStageStatus.IndependentVerification.Contains("unqualified", StringComparison.Ordinal),
                "prefix producer status remains bounded");
            StudioSourceLocation? prefixOrigin = InstanceTargetSource.Resolve(loaded.Value.Graph, loaded.Value.SourceMap, "instance:raw_bundle_projection:empty_prefix");
            Check(prefixOrigin?.Symbol == "YAKSys_Hybrid_CPU.Core.Decoder.DeclarativeDecoderPipeline.TryDecodeBundle" &&
                CapturedNodeSource.Excerpt(loaded.Value, prefixOrigin)?.Contains("TryDecodeBundle", StringComparison.Ordinal) == true,
                "prefix instance resolves bundle decode source");
        }
        StudioSourceLocation wrong =classifier! with { Line=classifier.Line+1 };
        StudioImportedSourceMap alteredMap =loaded.Value.SourceMap with { Mappings=loaded.Value.SourceMap.Mappings.Select(m=>m.Source==classifier ? m with { Source=wrong } : m).ToArray() };
        Check(CapturedNodeSource.Excerpt(loaded.Value with { SourceMap=alteredMap },wrong) is null,"incorrect mapped overload coordinate refused");
    }
    Console.WriteLine("Eight-slot structural bundle and source map loaded; no decoder proof."); return;
}
if (args.Length == 2 && args[0] == "--raw-slot-source-refusal")
{
    StudioLoadResult<StudioWorkspaceSession> loaded = await new StudioWorkspaceLoader().OpenAsync(Path.GetFullPath(args[1]));
    Check(!loaded.Success && loaded.Error?.Contains("Raw-slot provenance source differs", StringComparison.Ordinal) == true,
        "raw-slot source provenance must match captured bytes: " + loaded.Error);
    Console.WriteLine("Invalid raw-slot source provenance rejected.");
    return;
}
if (args.Length == 2 && args[0] is "--raw-slot" or "--raw-slot-rtl" or "--raw-slot-source")
{
    StudioLoadResult<StudioWorkspaceSession> loaded = await new StudioWorkspaceLoader().OpenAsync(Path.GetFullPath(args[1]));
    Check(loaded.Success && loaded.Value is not null && loaded.Value.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
        loaded.Value.Graph.Nodes.Any(n => n.Id == "module:raw_slot_projection") &&
        loaded.Value.Graph.Edges.Any(e => e.FromId == "port:raw_slot_projection:word0" && e.ToId == "hwir:raw_slot_projection:shifted") &&
        loaded.Value.SourceMap?.Mappings.Any(m => m.GraphNodeId == "module:raw_slot_projection" && m.Source.Symbol == "YAKSys_Hybrid_CPU.Core.Decoder.RawSlotReader.Read" && m.Source.Line is > 0) == true &&
        loaded.Value.Artifacts.Any(a => a.Artifact.Id == "raw-slot-candidate") &&
        (args[0] is "--raw-slot-rtl" or "--raw-slot-source" ? loaded.Value.Artifacts.Any(a => a.Artifact.Id == "windows-candidate-rtl") &&
            loaded.Value.Artifacts.Any(a => a.Artifact.Id == "windows-candidate-receipt") && loaded.Value.Artifacts.Any(a => a.Artifact.Id == "windows-candidate-waveform") &&
            loaded.Value.Signals?.Signals.Any(s => s.HierarchicalName.EndsWith(".valid", StringComparison.Ordinal)) == true &&
            loaded.Value.RtlText?.Contains("raw_slot_projection", StringComparison.Ordinal) == true :
            !loaded.Value.Artifacts.Any(a => a.Artifact.Kind == StudioArtifactKind.SystemVerilog)),
        "raw-slot candidate graph and source map: " + loaded.Error);
    if (args[0] == "--raw-slot-source")
    {
        StudioSourceLocation origin = loaded.Value!.SourceMap!.Mappings.Single(m => m.GraphNodeId == "module:raw_slot_projection").Source;
        Check(CapturedNodeSource.Excerpt(loaded.Value, origin)?.Contains("RawSlot Read", StringComparison.Ordinal) == true &&
            loaded.Value.SourceInventory?.Symbols.Any(s => s.Symbol == "global::YAKSys_Hybrid_CPU.Core.Decoder.RawSlotReader") == true,
            "raw-slot captured source and inventory resolve");
    }
    Console.WriteLine("Raw-slot structural candidate and source map loaded; no decoder proof.");
    return;
}

if (args.Length == 2 && args[0] == "--scheduler-canonical")
{
    StudioLoadResult<StudioWorkspaceSession> loaded = await new StudioWorkspaceLoader().OpenAsync(Path.GetFullPath(args[1]));
    Check(loaded.Success && loaded.Value?.SchedulerCallProvenance?.CanonicalHwirDigestMatched == true &&
        loaded.Value.Graph.Notice?.Contains("graph imported from digest-matched canonical HWIR", StringComparison.Ordinal) == true &&
        loaded.Value.Graph.Nodes.Any(n => n.Id == "hwir:scheduler_counter_call_prefix:incremented" && n.DisplayName == "add") &&
        loaded.Value.Graph.Nodes.Any(n => n.Id == "port:scheduler_counter_call_prefix:next_counter" && n.Kind == StudioGraphNodeKind.OutputPort) &&
        loaded.Value.Graph.Edges.Any(e => e.FromId == "hwir:scheduler_counter_call_prefix:drive" && e.ToId == "port:scheduler_counter_call_prefix:next_counter"),
        "scheduler canonical HWIR digest matches published bytes: " + loaded.Error);
    Console.WriteLine("Scheduler canonical HWIR identity matched; integrity only.");
    return;
}
if (args.Length == 2 && args[0] == "--scheduler-canonical-refusal")
{
    StudioLoadResult<StudioWorkspaceSession> loaded = await new StudioWorkspaceLoader().OpenAsync(Path.GetFullPath(args[1]));
    Check(!loaded.Success && loaded.Error?.Contains("Scheduler canonical HWIR digest differs", StringComparison.Ordinal) == true,
        "scheduler canonical HWIR mismatch is refused: " + loaded.Error);
    Console.WriteLine("Scheduler canonical HWIR mismatch rejected.");
    return;
}
if (args.Length == 2 && args[0] == "--scheduler-canonical-map-refusal")
{
    StudioLoadResult<StudioWorkspaceSession> loaded = await new StudioWorkspaceLoader().OpenAsync(Path.GetFullPath(args[1]));
    Check(!loaded.Success && loaded.Error?.Contains("Scheduler source map differs from canonical HWIR origin", StringComparison.Ordinal) == true,
        "scheduler source map must match canonical origin: " + loaded.Error);
    Console.WriteLine("Scheduler source map conflicting with canonical origin rejected.");
    return;
}
if (args.Length == 2 && args[0] is "--scheduler-prefix" or "--scheduler-prefix-rtl" or "--scheduler-prefix-wave" or "--scheduler-prefix-inventory" or "--scheduler-prefix-full" or "--scheduler-prefix-provenance")
{
    StudioLoadResult<StudioWorkspaceSession> loaded = await new StudioWorkspaceLoader().OpenAsync(Path.GetFullPath(args[1]));
    Check(loaded.Success && loaded.Value is not null && loaded.Value.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
        loaded.Value.Graph.Nodes.Count(n => n.Kind == StudioGraphNodeKind.Module) == 1 &&
        loaded.Value.Graph.Nodes.Any(n => n.Id == "module:scheduler_counter_call_prefix") &&
        loaded.Value.SourceMap?.Mappings.Any(m => m.Source.Symbol == "YAKSys_Hybrid_CPU.Core.MicroOpScheduler.PackBundleIntraCoreSmt" && m.Source.Line is > 0) == true &&
        (args[0] is "--scheduler-prefix-rtl" or "--scheduler-prefix-wave" or "--scheduler-prefix-full" or "--scheduler-prefix-provenance"
            ? loaded.Value.Artifacts.Any(a => a.Artifact.Id == "windows-candidate-rtl" && a.Artifact.Kind == StudioArtifactKind.SystemVerilog) &&
              loaded.Value.Artifacts.Any(a => a.Artifact.Id == "windows-candidate-receipt" && a.Artifact.Kind == StudioArtifactKind.CandidateRunProvenance) &&
              loaded.Value.RtlText?.Contains("scheduler_counter_call_prefix", StringComparison.Ordinal) == true
            : !loaded.Value.Artifacts.Any(a => a.Artifact.Kind == StudioArtifactKind.SystemVerilog)) &&
        (args[0] is "--scheduler-prefix-wave" or "--scheduler-prefix-full" or "--scheduler-prefix-provenance" ? loaded.Value.Artifacts.Any(a => a.Artifact.Kind == StudioArtifactKind.VcdWaveform) &&
            loaded.Value.Signals?.Signals.Any(signal => signal.HierarchicalName.EndsWith(".next_counter", StringComparison.Ordinal)) == true :
            !loaded.Value.Artifacts.Any(a => a.Artifact.Kind == StudioArtifactKind.VcdWaveform)),
        "scheduler call prefix loads as structural candidate with source coordinate and no asserted RTL: " + loaded.Error);
    if (args[0] is "--scheduler-prefix-inventory" or "--scheduler-prefix-full" or "--scheduler-prefix-provenance")
    {
        Check(loaded.Value!.SourceInventory?.Symbols.Any(x => x.Symbol == "global::YAKSys_Hybrid_CPU.Core.MicroOpScheduler") == true &&
            loaded.Value.CapturedSourceTexts?.Keys.Any(p => p.EndsWith("MicroOpScheduler.SMT.cs", StringComparison.OrdinalIgnoreCase)) == true,
            "scheduler source inventory and captured bytes load");
        StudioSourceLocation origin = loaded.Value.SourceMap!.Mappings.Single(m => m.GraphNodeId == "module:scheduler_counter_call_prefix").Source;
        Check(CapturedNodeSource.Excerpt(loaded.Value, origin)?.Contains("PackBundleIntraCoreSmt", StringComparison.Ordinal) == true,
            "scheduler module resolves to captured source excerpt");
        Check(CapturedNodeSource.Excerpt(loaded.Value, origin with { RelativePath = "../MicroOpScheduler.SMT.cs" }) is null &&
            CapturedNodeSource.Excerpt(loaded.Value, origin with { Line = origin.Line + 1 }) is null &&
            CapturedNodeSource.Excerpt(loaded.Value, origin with { Symbol = "YAKSys_Hybrid_CPU.Core.MicroOpScheduler.Missing" }) is null,
            "unmapped or changed scheduler source identity is refused");
        StudioSourceLocation forgedOrigin = origin with { Line = origin.Line + 1 };
        StudioImportedSourceMap forgedMap = loaded.Value.SourceMap with { Mappings = loaded.Value.SourceMap.Mappings.Select(m =>
            m.GraphNodeId == "module:scheduler_counter_call_prefix" ? m with { Source = forgedOrigin } : m).ToArray() };
        Check(CapturedNodeSource.Excerpt(loaded.Value with { SourceMap = forgedMap }, forgedOrigin) is null,
            "mapped but mismatched scheduler coordinate is refused");

    }
    if (args[0] == "--scheduler-prefix-provenance")
    {
        StudioArtifactInspection? provenance = loaded.Value!.Artifacts.SingleOrDefault(a => a.Artifact.Id == "scheduler-call-provenance");
        Check(provenance is not null, "scheduler source provenance artifact exists");
        if (provenance is not null)
        {
            using JsonDocument proofDoc = JsonDocument.Parse(await File.ReadAllBytesAsync(provenance.AbsolutePath));
            JsonElement proof = proofDoc.RootElement;
            Check(proof.GetProperty("schema").GetString() == "circuitweave.scheduler-call-provenance/v1" &&
                proof.GetProperty("sourceCaptureSha256").GetString() == loaded.Value.SourceInventory!.SourceCaptureSha256 &&
                proof.GetProperty("sources").EnumerateArray().Any(x => x.GetProperty("role").GetString() == "field-declaration" &&
                    x.GetProperty("symbol").GetString() == "YAKSys_Hybrid_CPU.Core.MicroOpScheduler.GlobalCycleCounter") &&
                proof.GetProperty("sources").EnumerateArray().Any(x => x.GetProperty("role").GetString() == "call-prefix" &&
                    x.GetProperty("symbol").GetString() == "YAKSys_Hybrid_CPU.Core.MicroOpScheduler.PackBundleIntraCoreSmt"),
                "scheduler provenance retains field and method source identities");
        }
    }
    Console.WriteLine("Scheduler call prefix loaded; not a clocked scheduler or CPU proof.");
    return;
}
if (args.Length == 2 && args[0] == "--scheduler-provenance-refusal")
{
    StudioLoadResult<StudioWorkspaceSession> invalidSchedulerProvenance = await new StudioWorkspaceLoader().OpenAsync(Path.GetFullPath(args[1]));
    Check(!invalidSchedulerProvenance.Success && invalidSchedulerProvenance.Error?.Contains("Scheduler provenance source differs", StringComparison.Ordinal) == true,
        "scheduler provenance must match captured inventory: " + invalidSchedulerProvenance.Error);
    Console.WriteLine("Invalid scheduler source provenance rejected.");
    return;
}
if (args.Length == 2 && args[0] == "--legacy")
{
    StudioLoadResult<StudioWorkspaceSession> legacy = await new StudioWorkspaceLoader().OpenAsync(Path.GetFullPath(args[1]));
    Check(legacy.Success && legacy.Value is not null && legacy.Value.SourceInventory is null &&
        legacy.Value.Graph.Nodes.Any(n => n.Kind == StudioGraphNodeKind.Module),
        "legacy AddWord manifest loads without source inventory: " + legacy.Error);
    Console.WriteLine("Legacy AddWord workspace load PASS.");
    return;
}

if (args.Length == 2 && args[0] == "--hierarchy")
{
    StudioLoadResult<StudioGraphSnapshot> loaded = await new HwirGraphImport().ReadAsync(Path.GetFullPath(args[1]));
    Check(loaded.Success && loaded.Value is not null &&
        loaded.Value.Edges.Any(e => e.FromId == "port:parent:a" && e.ToId == "instance:parent:unit" && e.Label == "input") &&
        loaded.Value.Edges.Any(e => e.FromId == "instance:parent:unit" && e.ToId == "hwir:parent:wireA" && e.Label == "output") &&
        loaded.Value.Edges.Any(e => e.FromId == "hwir:parent:wireA" && e.ToId == "hwir:parent:choice" && e.Label == "true") &&
        loaded.Value.Edges.Any(e => e.FromId == "hwir:parent:driveParent" && e.ToId == "port:parent:result") &&
        loaded.Value.Edges.Any(e => e.FromId == "hwir:child:drive" && e.ToId == "port:child:output"),
        "producer-exported hierarchy preserves directed pin and output-drive connections: " + loaded.Error);
    Console.WriteLine("Producer-to-Studio hierarchy connections PASS; synthetic fixture, not CPU hardware.");
    return;
}

if (args.Length == 2 && args[0] == "--subword")
{
    StudioLoadResult<StudioWorkspaceSession> sub = await new StudioWorkspaceLoader().OpenAsync(Path.GetFullPath(args[1]));
    Check(sub.Success && sub.Value?.BridgeProvenance is not null &&
        sub.Value.Graph.Nodes.Any(n => n.Id == "module:scalar_subw") &&
        sub.Value.SourceMap?.Mappings.Any(m => m.Source.Symbol == "YAKSys_Hybrid_CPU.Core.ScalarAluOps.SubWord") == true &&
        sub.Value.Graph.Trust == StudioDocumentTrust.StructuralOnly,
        "SubWord bridge snapshot and source map: " + sub.Error);
    if (sub.Value!.Artifacts.Any(a => a.Artifact.Id == "windows-candidate-receipt"))
        Check(sub.Value.RtlText?.Contains("module scalar_subw", StringComparison.Ordinal) == true &&
            sub.Value.Signals?.Signals.Any(s => s.HierarchicalName.EndsWith(".result", StringComparison.Ordinal)) == true &&
            sub.Value.Timeline?.Transitions.Count > 0, "SubWord candidate RTL and waveform loaded");
    Console.WriteLine("SubWord source-mapped candidate workspace PASS; no RTL proof.");
    return;
}

if (args.Length == 2 && args[0] == "--typed-slot-run-receipt")
{
    StudioLoadResult<StudioWorkspaceSession> loaded = await new StudioWorkspaceLoader().OpenAsync(Path.GetFullPath(args[1]));
    Check(loaded.Success && loaded.Value?.TypedSlotFactsRunReceipt is { Status: "PASS", ComparedVectors: 12002, Errors: 0 },
        "surveyed typed-slot receipt is projected from the current manifest and inspected artifacts: " + loaded.Error);
    StudioWorkspaceSession workspace = loaded.Value!;
    StudioArtifactInspection receipt = workspace.Artifacts.Single(a => a.Artifact.Id == TypedSlotFactsRunReceiptReader.ReceiptArtifactId);
    byte[] receiptBytes = await File.ReadAllBytesAsync(receipt.AbsolutePath);
    TypedSlotFactsRunReceiptReader reader = new();
    bool staleReceiptRejected = false;
    byte[] changedReceipt = (byte[])receiptBytes.Clone();
    changedReceipt[0] ^= 0x01;
    try { _ = reader.Read(workspace.Project, workspace.Artifacts, changedReceipt); }
    catch (InvalidDataException) { staleReceiptRejected = true; }
    Check(staleReceiptRejected, "typed-slot receipt with altered bytes is rejected");
    bool staleOutputRejected = false;
    StudioArtifactInspection[] staleOutput = workspace.Artifacts.Select(a => a.Artifact.Id == "typed-slot-rtl"
        ? a with { ActualSha256 = new string('0', 64) } : a).ToArray();
    try { _ = reader.Read(workspace.Project, staleOutput, receiptBytes); }
    catch (InvalidDataException) { staleOutputRejected = true; }
    Check(staleOutputRejected, "typed-slot receipt is suppressed when a manifest-bound output observation is stale");
    Console.WriteLine("Typed-slot receipt: producer-reported only; no EDA or proof tool was run.");
    return;
}

if (args.Length == 2 && args[0] == "--multiplyword")
{
    StudioLoadResult<StudioWorkspaceSession> loaded = await new StudioWorkspaceLoader().OpenAsync(Path.GetFullPath(args[1]));
    Check(loaded.Success && loaded.Value?.BridgeProvenance?.SourceKind == "capturedWorkingTree" &&
        loaded.Value.Graph.Nodes.Any(n => n.Id == "module:scalar_mulw") &&
        loaded.Value.SourceMap?.Mappings.Any(m => m.Source.Symbol == "YAKSys_Hybrid_CPU.Core.ScalarAluOps.MultiplyWord") == true &&
        loaded.Value.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
        loaded.Value.RtlText?.Contains("module scalar_mulw", StringComparison.Ordinal) == true &&
        loaded.Value.Signals?.Signals.Any(s => s.HierarchicalName.EndsWith(".result", StringComparison.Ordinal)) == true &&
        loaded.Value.Timeline?.Transitions.Count > 0,
        "MultiplyWord source-mapped candidate RTL and waveform load: " + loaded.Error);
    StudioSourceLocation source = loaded.Value!.SourceMap!.Mappings.First(m => m.Source.Symbol == "YAKSys_Hybrid_CPU.Core.ScalarAluOps.MultiplyWord").Source;
    Check(CapturedNodeSource.Excerpt(loaded.Value, source)?.Contains("MultiplyWord", StringComparison.Ordinal) == true,
        "captured MultiplyWord source excerpt resolves");
    Console.WriteLine("MultiplyWord source, bridge, candidate RTL and waveform load PASS; no RTL proof.");
    return;
}

if (args.Length == 2 && args[0] == "--working")
{
    StudioLoadResult<StudioWorkspaceSession> working = await new StudioWorkspaceLoader().OpenAsync(Path.GetFullPath(args[1]));
    Check(working.Success && working.Value?.BridgeProvenance?.SourceKind == "capturedWorkingTree" &&
        working.Value.BridgeProvenance.BaseCommit == "1bfe41a49cf11c80fa6c6aee87accb54b78b331f" &&
        working.Value.BridgeProvenance.OriginalSourceSha256 == "83de112d1233fbd7e9782512cbb7d37f4542d5e9987720883da9b1a978ca0d62" &&
        working.Value.SourceInventory?.SourceCaptureSha256 == working.Value.BridgeProvenance.SourceCaptureSha256 &&
        working.Value.Graph.Trust == StudioDocumentTrust.StructuralOnly,
        "captured working-tree provenance and inventory: " + working.Error);
    Console.WriteLine("Captured working-tree candidate workspace PASS; HEAD is base context only.");
    return;
}

if (args.Length == 2 && args[0] == "--root-project")
{
    StudioLoadResult<StudioWorkspaceSession> loaded = await new StudioWorkspaceLoader().OpenAsync(Path.GetFullPath(args[1]));
    Check(loaded.Success && loaded.Value?.SourceInventory?.ProducerRootProjectStatus == "matched" &&
        loaded.Value.Graph.Trust == StudioDocumentTrust.StructuralOnly,
        "producer-reported root project capture status: " + loaded.Error);
    Console.WriteLine("Root project capture status loads as producer-reported evidence; no proof.");
    return;
}

if (args.Length == 2 && args[0] == "--imports")
{
    StudioLoadResult<StudioWorkspaceSession> loaded = await new StudioWorkspaceLoader().OpenAsync(Path.GetFullPath(args[1]));
    Check(loaded.Success && loaded.Value?.SourceInventory?.ProducerRootProjectStatus == "matched" &&
        loaded.Value.SourceInventory.ProducerCheckedImports == 136 && loaded.Value.SourceInventory.ImportInventorySha256?.Length == 64 &&
        loaded.Value.Graph.Trust == StudioDocumentTrust.StructuralOnly,
        "root MSBuild imports are producer-reported and bounded: " + loaded.Error);
    Console.WriteLine("Root MSBuild import capture status loads; no complete graph or proof claim.");
    return;
}

if (args.Length == 2 && args[0] == "--import-graph")
{
    StudioLoadResult<StudioWorkspaceSession> loaded = await new StudioWorkspaceLoader().OpenAsync(Path.GetFullPath(args[1]));
    Check(loaded.Success && loaded.Value?.SourceInventory?.ProducerCheckedImportProjects == 6 &&
        loaded.Value.SourceInventory.ProducerImportFileOccurrences > loaded.Value.SourceInventory.ProducerCheckedImports &&
        loaded.Value.Graph.Trust == StudioDocumentTrust.StructuralOnly,
        "producer-reported independently evaluated import graph: " + loaded.Error);
    Console.WriteLine("Six project import observations load as unqualified producer evidence.");
    return;
}

if (args.Length == 2 && args[0] == "--generated")
{
    StudioLoadResult<StudioWorkspaceSession> loaded = await new StudioWorkspaceLoader().OpenAsync(Path.GetFullPath(args[1]));
    Check(loaded.Success && loaded.Value?.SourceInventory?.GeneratedSourceFiles is { Count: 50 } &&
        loaded.Value.SourceInventory.GeneratedSourceProvenance is { Status: "opt-in-unqualified", Sha256.Length: 64, ManifestSha256.Length: 64 } &&
        loaded.Value.CapturedSourceTexts is not null && loaded.Value.Graph.Trust == StudioDocumentTrust.StructuralOnly,
        "generated source identities and text load: " + loaded.Error);
    IReadOnlyList<StudioGeneratedSourceFile> generatedFiles = loaded.Value!.SourceInventory!.GeneratedSourceFiles!;
    StudioSourceInventorySymbol serializer = loaded.Value.SourceInventory.Symbols.Single(s => s.Symbol == "global::YAKSys_Hybrid_CPU.Core.Diagnostics.ProfileSerializerContext");
    Check(serializer.Declarations.Any(d => generatedFiles.Any(f => f.Path == d.File) &&
        loaded.Value.CapturedSourceTexts!.TryGetValue(d.File, out string? text) && text.Contains("partial class ProfileSerializerContext", StringComparison.Ordinal)) &&
        serializer.Declarations.Any(d => Path.IsPathFullyQualified(d.File)),
        "Roslyn merged original and generated partial declarations with available generated text");
    Console.WriteLine("Generated source bytes and merged partial declarations load as unqualified inventory.");
    return;
}

if (args.Length == 2 && args[0] == "--model-bridge")
{
    StudioLoadResult<StudioWorkspaceSession> loaded = await new StudioWorkspaceLoader().OpenAsync(Path.GetFullPath(args[1]));
    Check(loaded.Success && loaded.Value?.SourceInventory?.BridgeModelInventory is
        { Types: 2353, Classes: 1571, Structs: 782, Declarations: 2768, Members: 40818 } &&
        loaded.Value.Graph.Trust == StudioDocumentTrust.StructuralOnly,
        "HardwareBridge source model counts and inventory load: " + loaded.Error);
    StudioSourceInventorySymbol processor = loaded.Value!.SourceInventory!.Symbols.Single(s => s.Symbol == "global::YAKSys_Hybrid_CPU.Processor");
    Check(processor.Declarations.Count == 96 && processor.Members?.Count == 87,
        "Processor partial declarations and members survive HWIR bridge and publication");
    Console.WriteLine("HardwareBridge source model inventory loads with matched symbol counts; no CPU HWIR claim.");
    return;
}

if (args.Length == 2 && args[0] is "--word-dispatch" or "--shift-dispatch" or "--shift-reference-provenance" or "--shift-blockers" or "--extension-dispatch" or "--extension-stages" or "--narrow-dispatch" or "--narrow-stages" or "--address-dispatch" or "--address-coordinates" or "--address-stages" or "--logic-dispatch" or "--logic-stages" or "--source-path" or "--source-path-checked" or "--immediate-dispatch" or "--immediate-stages")
{
    bool immediateMode = args[0] is "--immediate-dispatch" or "--immediate-stages";
    bool logic = immediateMode || args[0] is "--logic-dispatch" or "--logic-stages" or "--source-path" or "--source-path-checked";
    bool address = logic || args[0] is "--address-dispatch" or "--address-coordinates" or "--address-stages";
    bool narrow = address || args[0] is "--narrow-dispatch" or "--narrow-stages";
    bool extensions = narrow || args[0] is "--extension-dispatch" or "--extension-stages";
    bool shifts = extensions || args[0] is "--shift-dispatch" or "--shift-reference-provenance" or "--shift-blockers";
    StudioLoadResult<StudioWorkspaceSession> loaded = await new StudioWorkspaceLoader().OpenAsync(Path.GetFullPath(args[1]));
    Check(loaded.Success && loaded.Value is not null && loaded.Value.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
        loaded.Value.Graph.Nodes.Count(n => n.Kind == StudioGraphNodeKind.Module) == (immediateMode ? 40 : logic ? 24 : address ? 19 : narrow ? 12 : extensions ? 9 : shifts ? 7 : 4) &&
        loaded.Value.Graph.Nodes.Count(n => n.Kind == StudioGraphNodeKind.Instance) == (immediateMode ? 39 : logic ? 23 : address ? 18 : narrow ? 11 : extensions ? 8 : shifts ? 6 : 3) &&
        loaded.Value.Graph.Nodes.Any(n => n.Id == "port:scalar_word_dispatch_partial:supported") &&
        loaded.Value.SourceMap?.Mappings.Any(m => m.Source.Symbol == "YAKSys_Hybrid_CPU.Core.ScalarAluOps.Compute") == true &&
        loaded.Value.SourceMap.Mappings.Any(m => m.Source.Symbol == "YAKSys_Hybrid_CPU.Core.ScalarAluOps.MultiplyWord") &&
        loaded.Value.SourceInventory?.Symbols.Count == 2353 && loaded.Value.BridgeProvenance?.SourceKind == "capturedWorkingTree",
        "source-derived partial dispatch hierarchy and inventory: " + loaded.Error);
    if (loaded.Value!.SourceInventory!.ProducerMetadataReferenceMode is not null)
        Check(loaded.Value.SourceInventory.ProducerMetadataReferenceMode == "executing-runtime" &&
            loaded.Value.SourceInventory.ProducerMetadataReferenceCount is > 0,
            "producer runtime metadata reference provenance is retained");
    if (args[0] == "--shift-reference-provenance")
        Check(loaded.Value.SourceInventory.ProducerMetadataReferenceMode == "executing-runtime" &&
            loaded.Value.SourceInventory.ProducerMetadataReferenceCount == 184,
            "current source capture publishes the expected 184 runtime references");
    if (args[0] == "--shift-blockers")
    {
        StudioSourceInventory inventory = loaded.Value.SourceInventory;
        StudioSourceInventorySymbol scheduler = inventory.Symbols.Single(s => s.Symbol == "global::YAKSys_Hybrid_CPU.Core.MicroOpScheduler");
        StudioSourceInventorySymbol processor = inventory.Symbols.Single(s => s.Symbol == "global::YAKSys_Hybrid_CPU.Processor");
        StudioSourceInventorySymbol srf = inventory.Symbols.Single(s => s.Symbol == "global::YAKSys_Hybrid_CPU.Memory.StreamRegisterFile");
        StudioSourceInventoryMember counter = scheduler.Members!.Single(m => m.Id == "F:YAKSys_Hybrid_CPU.Core.MicroOpScheduler.GlobalCycleCounter");
        Check(scheduler.BlockingReason?.Contains("arbitration", StringComparison.Ordinal) == true &&
            processor.BlockingReason?.Contains("CPU top blocked", StringComparison.Ordinal) == true &&
            srf.BlockingReason?.Contains("RAM ports", StringComparison.Ordinal) == true &&
            counter.BlockingReason?.Contains("reset priority", StringComparison.Ordinal) == true &&
            counter.BlockingReason.StartsWith("Producer-supplied, unverified", StringComparison.Ordinal),
            "specific source-only blockers retained without qualified hardware claims");
    }
    foreach ((string? instance, string? method) in new[] { ("add_instance", "AddWord"), ("sub_instance", "SubWord"), ("mul_instance", "MultiplyWord") })
    {
        string id = "instance:scalar_word_dispatch_partial:" + instance;
        StudioSourceLocation? target = InstanceTargetSource.Resolve(loaded.Value!.Graph, loaded.Value.SourceMap, id);
        Check(target?.Symbol == "YAKSys_Hybrid_CPU.Core.ScalarAluOps." + method &&
            CapturedNodeSource.Excerpt(loaded.Value, target)?.Contains(method, StringComparison.Ordinal) == true,
            "instance target resolves to captured source for " + instance);
    }
    if (shifts)
        foreach ((string? instance, string? method) in new[] { ("shift_sllw_instance", "ShiftLeftWord"), ("shift_srlw_instance", "ShiftRightLogicalWord"), ("shift_sraw_instance", "ShiftRightArithmeticWord") })
        {
            StudioSourceLocation? target = InstanceTargetSource.Resolve(loaded.Value!.Graph, loaded.Value.SourceMap, "instance:scalar_word_dispatch_partial:" + instance);
            Check(target?.Symbol == "YAKSys_Hybrid_CPU.Core.ScalarAluOps." + method &&
                CapturedNodeSource.Excerpt(loaded.Value, target)?.Contains(method, StringComparison.Ordinal) == true,
                "shift instance resolves to captured source for " + instance);
        }
    if (args[0] == "--extension-stages")
    {
        IReadOnlyList<StudioSourceInventorySymbol> symbols = loaded.Value!.SourceInventory!.Symbols;
        IReadOnlyList<SourceInventorySearch.Match> matches = SourceInventorySearch.Find(symbols, "signextendwordfromscalar");
        Check(matches.Any(m => m.Symbol.Symbol == "global::YAKSys_Hybrid_CPU.Core.ScalarAluOps" && !m.TypeMatches && m.MatchingMembers > 0),
            "global search finds a member case-insensitively");
        Check(SourceInventorySearch.Find(symbols, "global::YAKSys_Hybrid_CPU.Processor").Any(m => m.TypeMatches),
            "global search retains type search");
        Check(SourceInventorySearch.Find(symbols, "__no_such_source_identity__").Count == 0 &&
            SourceInventorySearch.Find(symbols, " ").Count == symbols.Count,
            "global search handles missing and empty queries without truncation");
        StudioSourceInventorySymbol[] many = Enumerable.Range(0, 101).Select(i => new StudioSourceInventorySymbol("global::Fixture.Type" + i, "Fixture", "Class", 1,
            Array.Empty<StudioSourceInventoryDeclaration>(), [new StudioSourceInventoryMember("M:Fixture.Type" + i + ".FindMe(System.Int32)", "Method", 0,
                Array.Empty<StudioSourceInventoryMemberLocation>())])).ToArray();
        IReadOnlyList<SourceInventorySearch.Match> manyMatches = SourceInventorySearch.Find(many, "findme");
        Check(manyMatches.Count == 101 && manyMatches.Skip(50).Take(50).Count() == 50 && manyMatches.Skip(100).Count() == 1,
            "member search preserves results across multiple pages");
        Check(SourceInventorySearch.Find(many, "fixture").Count == 101,
            "assembly search retains every matching type");
    }
    if (args[0] == "--extension-stages")
    {
        StudioSourceInventorySymbol alu = loaded.Value!.SourceInventory!.Symbols.Single(s => s.Symbol == "global::YAKSys_Hybrid_CPU.Core.ScalarAluOps");
        foreach (string? method in new[] { "SignExtendWordFromScalar", "ZeroExtendWordFromScalar" })
        {
            StudioSourceInventoryMember member = alu.Members!.Single(m => m.Id.StartsWith("M:YAKSys_Hybrid_CPU.Core.ScalarAluOps." + method + "(", StringComparison.Ordinal));
            Check(member.ProducerStageStatus?.Hwir.Contains("HardwareBridge", StringComparison.Ordinal) == true &&
                member.ProducerStageStatus.Simulation.Contains("231168", StringComparison.Ordinal) &&
                member.ProducerStageStatus.IndependentVerification.Contains("no formal", StringComparison.Ordinal),
                "producer stage status is retained for " + method);
        }
    }
    if (extensions)
        foreach ((string? instance, string? method) in new[] { ("extension_sext_w_instance", "SignExtendWordFromScalar"), ("extension_zext_w_instance", "ZeroExtendWordFromScalar") })
        {
            StudioSourceLocation? target = InstanceTargetSource.Resolve(loaded.Value!.Graph, loaded.Value.SourceMap, "instance:scalar_word_dispatch_partial:" + instance);
            Check(target?.Symbol == "YAKSys_Hybrid_CPU.Core.ScalarAluOps." + method &&
                CapturedNodeSource.Excerpt(loaded.Value, target)?.Contains(method, StringComparison.Ordinal) == true,
                "extension instance resolves to captured source for " + instance);
        }
    if (args[0] == "--narrow-stages")
    {
        StudioSourceInventorySymbol alu = loaded.Value!.SourceInventory!.Symbols.Single(s => s.Symbol == "global::YAKSys_Hybrid_CPU.Core.ScalarAluOps");
        foreach (string? method in new[] { "SignExtendByteFromScalar", "SignExtendHalfFromScalar", "ZeroExtendHalfFromScalar" })
        {
            StudioSourceInventoryMember member = alu.Members!.Single(m => m.Id.StartsWith("M:YAKSys_Hybrid_CPU.Core.ScalarAluOps." + method + "(", StringComparison.Ordinal));
            Check(member.ProducerStageStatus?.Hwir.Contains("HardwareBridge", StringComparison.Ordinal) == true &&
                member.ProducerStageStatus.Simulation.Contains("144160", StringComparison.Ordinal) &&
                member.ProducerStageStatus.IndependentVerification.Contains("no formal", StringComparison.Ordinal),
                "producer status is retained for " + method);
        }
    }
    if (narrow)
        foreach ((string? instance, string? method) in new[] { ("extension_sext_b_instance", "SignExtendByteFromScalar"), ("extension_sext_h_instance", "SignExtendHalfFromScalar"), ("extension_zext_h_instance", "ZeroExtendHalfFromScalar") })
        {
            StudioSourceLocation? target = InstanceTargetSource.Resolve(loaded.Value!.Graph, loaded.Value.SourceMap, "instance:scalar_word_dispatch_partial:" + instance);
            Check(target?.Symbol == "YAKSys_Hybrid_CPU.Core.ScalarAluOps." + method &&
                CapturedNodeSource.Excerpt(loaded.Value, target)?.Contains(method, StringComparison.Ordinal) == true,
                "narrow extension instance resolves to captured source for " + instance);
        }
    if (address)
        foreach ((string? instance, string? method) in new[] { ("address_sh1add_instance", "ShiftLeftOneAdd"), ("address_sh2add_instance", "ShiftLeftTwoAdd"), ("address_sh3add_instance", "ShiftLeftThreeAdd"), ("address_add_uw_instance", "AddUnsignedWord"), ("address_sh1add_uw_instance", "ShiftLeftOneAddUnsignedWord"), ("address_sh2add_uw_instance", "ShiftLeftTwoAddUnsignedWord"), ("address_sh3add_uw_instance", "ShiftLeftThreeAddUnsignedWord") })
        {
            StudioSourceLocation? target = InstanceTargetSource.Resolve(loaded.Value!.Graph, loaded.Value.SourceMap, "instance:scalar_word_dispatch_partial:" + instance);
            Check(target?.Symbol == "YAKSys_Hybrid_CPU.Core.ScalarAluOps." + method &&
                CapturedNodeSource.Excerpt(loaded.Value, target)?.Contains(method, StringComparison.Ordinal) == true,
                "address instance resolves to captured source for " + instance);
        }
    if (args[0] is "--address-coordinates" or "--address-stages")
    {
        StudioSourceInventorySymbol alu = loaded.Value!.SourceInventory!.Symbols.Single(s => s.Symbol == "global::YAKSys_Hybrid_CPU.Core.ScalarAluOps");
        foreach ((string? instance, string? method) in new[] { ("address_sh1add_instance", "ShiftLeftOneAdd"), ("address_sh2add_instance", "ShiftLeftTwoAdd"), ("address_sh3add_instance", "ShiftLeftThreeAdd"), ("address_add_uw_instance", "AddUnsignedWord"), ("address_sh1add_uw_instance", "ShiftLeftOneAddUnsignedWord"), ("address_sh2add_uw_instance", "ShiftLeftTwoAddUnsignedWord"), ("address_sh3add_uw_instance", "ShiftLeftThreeAddUnsignedWord") })
        {
            StudioSourceLocation target = InstanceTargetSource.Resolve(loaded.Value.Graph, loaded.Value.SourceMap, "instance:scalar_word_dispatch_partial:" + instance)!;
            StudioSourceInventoryMember sourceMember = alu.Members!.Single(m => m.Id.StartsWith("M:YAKSys_Hybrid_CPU.Core.ScalarAluOps." + method + "(", StringComparison.Ordinal));
            Check(target.Line is > 0 && target.Column is > 0 && sourceMember.Locations.Any(l => l.Line == target.Line && l.Column == target.Column),
                "source-map coordinate matches semantic declaration for " + method);
            Check(CapturedNodeSource.Excerpt(loaded.Value, target with { Line = target.Line + 1 }) is null &&
                CapturedNodeSource.Excerpt(loaded.Value, target with { Column = target.Column + 1 }) is null,
                "conflicting source-map coordinate refuses captured excerpt for " + method);
        }
    }
    if (args[0] == "--address-stages")
    {
        StudioSourceInventorySymbol alu = loaded.Value!.SourceInventory!.Symbols.Single(s => s.Symbol == "global::YAKSys_Hybrid_CPU.Core.ScalarAluOps");
        foreach (string? method in new[] { "ShiftLeftOneAdd", "ShiftLeftTwoAdd", "ShiftLeftThreeAdd", "AddUnsignedWord", "ShiftLeftOneAddUnsignedWord", "ShiftLeftTwoAddUnsignedWord", "ShiftLeftThreeAddUnsignedWord" })
        {
            StudioSourceInventoryMember member = alu.Members!.Single(m => m.Id.StartsWith("M:YAKSys_Hybrid_CPU.Core.ScalarAluOps." + method + "(", StringComparison.Ordinal));
            Check(member.ProducerStageStatus?.Hwir.Contains("HardwareBridge", StringComparison.Ordinal) == true &&
                member.ProducerStageStatus.Simulation.Contains("203520", StringComparison.Ordinal) &&
                member.ProducerStageStatus.IndependentVerification.Contains("no formal", StringComparison.Ordinal),
                "producer stage status retained for " + method);
        }
    }
    if (logic)
        foreach ((string? instance, string? method) in new[] { ("logic_czero_eqz_instance", "ConditionalZeroIfEqualZero"), ("logic_czero_nez_instance", "ConditionalZeroIfNotEqualZero"), ("logic_andn_instance", "AndNot64"), ("logic_orn_instance", "OrNot64"), ("logic_xnor_instance", "Xnor64") })
        {
            StudioSourceLocation? target = InstanceTargetSource.Resolve(loaded.Value!.Graph, loaded.Value.SourceMap, "instance:scalar_word_dispatch_partial:" + instance);
            Check(target?.Symbol == "YAKSys_Hybrid_CPU.Core.ScalarAluOps." + method && target.Line is > 0 && target.Column is > 0 &&
                CapturedNodeSource.Excerpt(loaded.Value, target)?.Contains(method, StringComparison.Ordinal) == true,
                "logic instance resolves to captured source for " + instance);
        }
    if (args[0] == "--logic-stages")
    {
        StudioSourceInventorySymbol alu = loaded.Value!.SourceInventory!.Symbols.Single(s => s.Symbol == "global::YAKSys_Hybrid_CPU.Core.ScalarAluOps");
        foreach (string? method in new[] { "ConditionalZeroIfEqualZero", "ConditionalZeroIfNotEqualZero", "AndNot64", "OrNot64", "Xnor64" })
        {
            StudioSourceInventoryMember member = alu.Members!.Single(m => m.Id.StartsWith("M:YAKSys_Hybrid_CPU.Core.ScalarAluOps." + method + "(", StringComparison.Ordinal));
            Check(member.ProducerStageStatus?.Hwir.Contains("HardwareBridge", StringComparison.Ordinal) == true &&
                member.ProducerStageStatus.Simulation.Contains("245920", StringComparison.Ordinal) &&
                member.ProducerStageStatus.IndependentVerification.Contains("no formal", StringComparison.Ordinal),
                "producer stage status retained for " + method);
        }
    }
    if (args[0] is "--source-path" or "--source-path-checked")
    {
        StudioSourceInventory inventory = loaded.Value!.SourceInventory!;
        Check(inventory.SourceReachability is { TypeCount: 1306, RootSymbol: "global::YAKSys_Hybrid_CPU.Processor" }, "source reachability summary retained");
        if (args[0] == "--source-path-checked") Check(inventory.SourceReachability!.ProducerCheckedEdges,
            "producer reports matching semantic source edges");
        Dictionary<(string Assembly, string Symbol), StudioSourceInventorySymbol> byIdentity = inventory.Symbols.ToDictionary(s => (s.Assembly, s.Symbol));
        StudioSourceInventorySymbol sample = inventory.Symbols.First(s => s.SourceReachability is { Depth: > 1 });
        StudioSourceInventorySymbol currentSource = sample;
        int count = 0;
        while (currentSource.SourceReachability is { Depth: > 0 } reach)
        {
            currentSource = byIdentity[(reach.ParentAssembly!, reach.ParentSymbol!)]; count++;
            Check(count <= inventory.Symbols.Count, "source predecessor path is acyclic");
        }
        Check(currentSource.Symbol == "global::YAKSys_Hybrid_CPU.Processor" && count == sample.SourceReachability!.Depth,
            "observed source predecessor chain reaches Processor");
    }
    if (immediateMode)
    {
        StudioSourceLocation? target = InstanceTargetSource.Resolve(loaded.Value!.Graph, loaded.Value.SourceMap, "instance:scalar_word_dispatch_partial:immediate_slli_uw_instance");
        Check(target?.Symbol == "YAKSys_Hybrid_CPU.Core.ScalarAluOps.ShiftLeftUnsignedWordImmediate" && target.Line is > 0 && target.Column is > 0 &&
            CapturedNodeSource.Excerpt(loaded.Value, target)?.Contains("ShiftLeftUnsignedWordImmediate", StringComparison.Ordinal) == true &&
            loaded.Value.Graph.Nodes.Any(n => n.Id == "port:scalar_word_dispatch_partial:immediate") &&
            loaded.Value.Graph.Edges.Any(e => e.FromId == "port:scalar_word_dispatch_partial:immediate" && e.ToId == "instance:scalar_word_dispatch_partial:immediate_slli_uw_instance" && e.Label == "immediate"),
            "immediate port and source-mapped instance retained");
        foreach ((string? opcode, string? method) in new[] { ("slliw", "ShiftLeftWordImmediate"), ("srliw", "ShiftRightLogicalWordImmediate"), ("sraiw", "ShiftRightArithmeticWordImmediate") })
        {
            string instance = "instance:scalar_word_dispatch_partial:shift_" + opcode + "_instance";
            StudioSourceLocation? wordOrigin = InstanceTargetSource.Resolve(loaded.Value.Graph, loaded.Value.SourceMap, instance);
            Check(wordOrigin?.Symbol == "YAKSys_Hybrid_CPU.Core.ScalarAluOps." + method &&
                CapturedNodeSource.Excerpt(loaded.Value, wordOrigin)?.Contains(method, StringComparison.Ordinal) == true &&
                loaded.Value.Graph.Edges.Any(e => e.FromId == "port:scalar_word_dispatch_partial:immediate" && e.ToId == instance && e.Label == "immediate"),
                "word-immediate instance and source mapping: " + opcode);
        }
        foreach ((string? opcode, string? method, string? input) in new[] { ("bset", "BitSet64", "op2"), ("bseti", "BitSet64", "immediate"), ("bclr", "BitClear64", "op2"), ("bclri", "BitClear64", "immediate"), ("binv", "BitInvert64", "op2"), ("binvi", "BitInvert64", "immediate"), ("bext", "BitExtract64", "op2"), ("bexti", "BitExtract64", "immediate") })
        {
            string instance = "instance:scalar_word_dispatch_partial:bit_" + opcode + "_instance";
            StudioSourceLocation? bitOrigin = InstanceTargetSource.Resolve(loaded.Value.Graph, loaded.Value.SourceMap, instance);
            Check(bitOrigin?.Symbol == "YAKSys_Hybrid_CPU.Core.ScalarAluOps." + method &&
                CapturedNodeSource.Excerpt(loaded.Value, bitOrigin)?.Contains(method, StringComparison.Ordinal) == true &&
                loaded.Value.Graph.Edges.Any(e => e.FromId == "port:scalar_word_dispatch_partial:" + input && e.ToId == instance && e.Label == input),
                "bit instance input and source mapping: " + opcode);
        }
        foreach ((string? opcode, string? method) in new[] { ("min", "MinSigned64"), ("max", "MaxSigned64"), ("minu", "MinUnsigned64"), ("maxu", "MaxUnsigned64") })
        {
            string instance = "instance:scalar_word_dispatch_partial:compare_" + opcode + "_instance";
            StudioSourceLocation? compareOrigin = InstanceTargetSource.Resolve(loaded.Value.Graph, loaded.Value.SourceMap, instance);
            Check(compareOrigin?.Symbol == "YAKSys_Hybrid_CPU.Core.ScalarAluOps." + method &&
                CapturedNodeSource.Excerpt(loaded.Value, compareOrigin)?.Contains(method, StringComparison.Ordinal) == true &&
                loaded.Value.Graph.Edges.Any(e => e.FromId == "port:scalar_word_dispatch_partial:op2" && e.ToId == instance && e.Label == "op2"),
                "comparison instance input and source mapping: " + opcode);
        }
    }
    if (args[0] == "--immediate-stages")
    {
        StudioSourceInventorySymbol alu = loaded.Value!.SourceInventory!.Symbols.Single(s => s.Symbol == "global::YAKSys_Hybrid_CPU.Core.ScalarAluOps");
        StudioSourceInventoryMember member = alu.Members!.Single(m => m.Id.StartsWith("M:YAKSys_Hybrid_CPU.Core.ScalarAluOps.ShiftLeftUnsignedWordImmediate(", StringComparison.Ordinal));
        Check(member.ProducerStageStatus?.Hwir.Contains("immediate", StringComparison.Ordinal) == true &&
            member.ProducerStageStatus.Simulation.Contains("2048", StringComparison.Ordinal) &&
            member.ProducerStageStatus.IndependentVerification.Contains("no formal", StringComparison.Ordinal),
            "immediate operation producer stages retained");
    }
    StudioGraphSnapshot ambiguousGraph = loaded.Value!.Graph with { Edges = loaded.Value.Graph.Edges.Concat(new[] {
        new StudioGraphEdge("extra-target", "instance:scalar_word_dispatch_partial:add_instance", "module:scalar_subw", StudioGraphEdgeKind.Instantiates) }).ToArray() };
    Check(InstanceTargetSource.Resolve(ambiguousGraph, loaded.Value.SourceMap,
        "instance:scalar_word_dispatch_partial:add_instance") is null, "ambiguous instance targets are not guessed");
    StudioArtifactInspection? waveform = loaded.Value!.Artifacts.SingleOrDefault(a => a.Artifact.Id == "windows-candidate-waveform");
    if (waveform is not null)
    {
        Check(loaded.Value.Artifacts.Any(a => a.Artifact.Id == "windows-candidate-rtl" && a.Artifact.Kind == StudioArtifactKind.SystemVerilog),
            "imported candidate RTL is available");
        StudioLoadResult<StudioSignalCatalog> catalog = await new VcdCatalogReader().ReadHeaderAsync(waveform.AbsolutePath);
        Check(catalog.Success && catalog.Value?.Signals.Any(s => s.HierarchicalName.EndsWith(".opcode", StringComparison.Ordinal)) == true &&
            catalog.Value.Signals.Any(s => s.HierarchicalName.EndsWith(".supported", StringComparison.Ordinal)),
            "published candidate waveform exposes dispatcher signals: " + catalog.Error);
        Check(loaded.Value.Timeline is { Transitions.Count: > 200 } &&
            loaded.Value.Timeline.Transitions.Any(t => t.HierarchicalName.EndsWith(".opcode", StringComparison.Ordinal)),
            "published waveform provides transition preview: " +
            $"count={loaded.Value.Timeline?.Transitions.Count}, truncated={loaded.Value.Timeline?.Truncated}");
        Console.WriteLine($"Published waveform preview: {loaded.Value.Timeline!.Transitions.Count} transitions; truncated={loaded.Value.Timeline.Truncated}.");
        if (loaded.Value.Timeline.Truncated)
        {
            StudioWaveformArtifactSelection selection = StudioWaveformArtifactSelection.Capture(loaded.Value, waveform);
            PinnedVcdIndex index = await selection.CaptureVcdIndexAsync(loaded.Value);
            string signal = index.Index.Catalog.Signals.Single(s => s.HierarchicalName.EndsWith(".result", StringComparison.Ordinal)).HierarchicalName;
            ulong previewEnd = loaded.Value.Timeline.Transitions[^1].Timestamp;
            Check(index.Index.LastTimestamp > previewEnd, "published waveform has ticks beyond the bounded preview");
            VcdRangePage tail = await PinnedVcdSummary.ReadSignalPageAsync(index, signal, previewEnd + 1,
                index.Index.LastTimestamp, null);
            Check(tail.Transitions.Count > 0 && tail.Transitions.All(t => t.Timestamp > previewEnd),
                "digest-bound waveform index can query the published trace beyond the preview");
            Console.WriteLine($"Indexed waveform tail: {tail.Transitions.Count} result changes after preview tick {previewEnd}; last tick {index.Index.LastTimestamp}.");
        }
    }
    Console.WriteLine($"Partial dispatch {loaded.Value.Graph.Nodes.Count(n => n.Kind == StudioGraphNodeKind.Module)} modules and {loaded.Value.Graph.Nodes.Count(n => n.Kind == StudioGraphNodeKind.Instance)} instances, source maps and inventory load; no CPU proof.");
    return;
}

if (args.Length == 2 && args[0] == "--source-path-mutation")
{
    string originalManifest = Path.GetFullPath(args[1]); string originalRoot = Path.GetDirectoryName(originalManifest)!;
    string tempRoot = Path.Combine(Path.GetTempPath(), "cw-source-path-mutation-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(tempRoot);
    try
    {
        JsonNode manifest = JsonNode.Parse(await File.ReadAllTextAsync(originalManifest))!;
        foreach (JsonNode? artifact in manifest["artifacts"]!.AsArray())
        {
            string relative = artifact!["relativePath"]!.GetValue<string>();
            Check(!Path.IsPathRooted(relative) && !relative.Replace('\\', '/').Split('/').Contains(".."), "fixture path stays in workspace");
            string destination = Path.Combine(tempRoot, relative.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(Path.Combine(originalRoot, relative.Replace('/', Path.DirectorySeparatorChar)), destination);
        }
        JsonNode inventoryArtifact = manifest["artifacts"]!.AsArray().Single(a => a!["kind"]!.GetValue<string>() == "sourceInventory")!;
        string inventoryPath = Path.Combine(tempRoot, inventoryArtifact["relativePath"]!.GetValue<string>().Replace('/', Path.DirectorySeparatorChar));
        string original = await File.ReadAllTextAsync(inventoryPath);
        string copiedManifest = Path.Combine(tempRoot, "studio.project.json");
        foreach (string? variant in new[] { "count", "depth", "parent", "member" })
        {
            JsonNode inventory = JsonNode.Parse(original)!;
            JsonNode reachable = inventory["symbols"]!.AsArray().First(x => x!["sourceReachability"] is JsonObject path && path["depth"]!.GetValue<int>() > 0)!;
            JsonNode memberEdge = inventory["symbols"]!.AsArray().First(x => x!["sourceReachability"] is JsonObject path && path["fromMember"] is not null)!;
            if (variant == "count") inventory["sourceReachability"]!["typeCount"] = 1;
            else if (variant == "depth") reachable["sourceReachability"]!["depth"] = 999;
            else if (variant == "parent") reachable["sourceReachability"]!["parentSymbol"] = "global::Missing.Type";
            else memberEdge["sourceReachability"]!["fromMember"] = "M:Missing.Member";
            byte[] bytes = System.Text.Encoding.UTF8.GetBytes(inventory.ToJsonString());
            await File.WriteAllBytesAsync(inventoryPath, bytes);
            inventoryArtifact["sha256"] = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)).ToLowerInvariant();
            inventoryArtifact["byteLength"] = bytes.Length;
            await File.WriteAllTextAsync(copiedManifest, manifest.ToJsonString());
            StudioLoadResult<StudioWorkspaceSession> result = await new StudioWorkspaceLoader().OpenAsync(copiedManifest);
            Check(!result.Success && result.Error?.Contains("reachability", StringComparison.OrdinalIgnoreCase) == true,
                "invalid source path " + variant + " rejected even with recomputed hash: " + result.Error);
        }
        Console.WriteLine("Invalid source reachability summary, depth, parent and member rejected.");
    }
    finally
    {
        string tempBase = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        Check(Path.GetFullPath(tempRoot).StartsWith(tempBase, StringComparison.OrdinalIgnoreCase), "mutation workspace stays under Temp");
        Directory.Delete(tempRoot, recursive: true);
    }
    return;
}

if (args.Length == 2 && args[0] == "--generated-mutation")
{
    string originalManifest = Path.GetFullPath(args[1]);
    string originalRoot = Path.GetDirectoryName(originalManifest)!;
    string tempRoot = Path.Combine(Path.GetTempPath(), "cw-generated-mutation-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(tempRoot);
    try
    {
        JsonNode manifest = JsonNode.Parse(await File.ReadAllTextAsync(originalManifest))!;
        foreach (JsonNode? artifact in manifest["artifacts"]!.AsArray())
        {
            string relative = artifact!["relativePath"]!.GetValue<string>();
            Check(!Path.IsPathRooted(relative) && !relative.Replace('\\', '/').Split('/').Contains(".."), "fixture artifact path stays inside workspace");
            string destination = Path.Combine(tempRoot, relative.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(Path.Combine(originalRoot, relative.Replace('/', Path.DirectorySeparatorChar)), destination);
        }
        JsonNode captured = manifest["artifacts"]!.AsArray().Single(a => a!["kind"]!.GetValue<string>() == "capturedSources")!;
        string path = Path.Combine(tempRoot, captured["relativePath"]!.GetValue<string>().Replace('/', Path.DirectorySeparatorChar));
        byte[] originalPayload = await File.ReadAllBytesAsync(path);
        JsonNode bundle = JsonNode.Parse(await File.ReadAllTextAsync(path))!;
        byte[] bytes = Convert.FromBase64String(bundle["generatedFiles"]![0]!["bytes"]!.GetValue<string>());
        bytes[0] ^= 1;
        bundle["generatedFiles"]![0]!["bytes"] = Convert.ToBase64String(bytes);
        byte[] payload = System.Text.Encoding.UTF8.GetBytes(bundle.ToJsonString());
        await File.WriteAllBytesAsync(path, payload);
        captured["sha256"] = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(payload)).ToLowerInvariant();
        captured["byteLength"] = payload.Length;
        string copiedManifest = Path.Combine(tempRoot, "studio.project.json");
        await File.WriteAllTextAsync(copiedManifest, manifest.ToJsonString());
        StudioLoadResult<StudioWorkspaceSession> loaded = await new StudioWorkspaceLoader().OpenAsync(copiedManifest);
        Check(!loaded.Success && loaded.Error?.Contains("Generated source bytes differ", StringComparison.Ordinal) == true,
            "generated bytes must match inventory even if outer artifact hash is recomputed: " + loaded.Error);
        Console.WriteLine("Modified generated source rejected despite recomputed outer artifact hash.");
        JsonNode inventoryArtifact = manifest["artifacts"]!.AsArray().Single(a => a!["kind"]!.GetValue<string>() == "sourceInventory")!;
        string inventoryPath = Path.Combine(tempRoot, inventoryArtifact["relativePath"]!.GetValue<string>().Replace('/', Path.DirectorySeparatorChar));
        JsonNode inventory = JsonNode.Parse(await File.ReadAllTextAsync(inventoryPath))!;
        if (inventory["bridgeModelInventory"] is not null)
        {
            await File.WriteAllBytesAsync(path, originalPayload);
            captured["sha256"] = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(originalPayload)).ToLowerInvariant();
            captured["byteLength"] = originalPayload.Length;
            inventory["bridgeModelInventory"]!["types"] = 1;
            byte[] forged = System.Text.Encoding.UTF8.GetBytes(inventory.ToJsonString());
            await File.WriteAllBytesAsync(inventoryPath, forged);
            inventoryArtifact["sha256"] = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(forged)).ToLowerInvariant();
            inventoryArtifact["byteLength"] = forged.Length;
            await File.WriteAllTextAsync(copiedManifest, manifest.ToJsonString());
            StudioLoadResult<StudioWorkspaceSession> badSummary = await new StudioWorkspaceLoader().OpenAsync(copiedManifest);
            Check(!badSummary.Success && badSummary.Error?.Contains("Bridge model inventory counts differ", StringComparison.Ordinal) == true,
                "bridge count mismatch must be refused even if outer artifact hash is recomputed: " + badSummary.Error);
            Console.WriteLine("Modified HardwareBridge inventory count rejected.");
        }
    }
    finally
    {
        string tempBase = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        Check(Path.GetFullPath(tempRoot).StartsWith(tempBase, StringComparison.OrdinalIgnoreCase), "temporary mutation workspace stays under Temp");
        Directory.Delete(tempRoot, recursive: true);
    }
    return;
}

if (args.Length == 2 && args[0] == "--bridge")
{
    StudioLoadResult<StudioWorkspaceSession> bridge = await new StudioWorkspaceLoader().OpenAsync(Path.GetFullPath(args[1]));
    Check(bridge.Success && bridge.Value?.BridgeProvenance is not null &&
        bridge.Value.SourceInventory?.Symbols.Count == 2353 && bridge.Value.Graph.Trust == StudioDocumentTrust.StructuralOnly,
        "HardwareBridge publication loads as unqualified: " + bridge.Error);
    Console.WriteLine("HardwareBridge candidate provenance and source inventory load PASS; no RTL proof.");
    return;
}

if (args.Length == 1)
{
    StudioLoadResult<StudioWorkspaceSession> real = await new StudioWorkspaceLoader().OpenAsync(Path.GetFullPath(args[0]));
    Check(real.Success && real.Value?.SourceInventory?.Symbols.Count == 2353,
        "real source inventory is loaded: " + real.Error);
    StudioSourceInventorySymbol processor = real.Value!.SourceInventory!.Symbols.Single(s => s.Symbol == "global::YAKSys_Hybrid_CPU.Processor");
    Check(processor.Declarations.Count == 96 && real.Value.Graph.Nodes.Count(n => n.Kind == StudioGraphNodeKind.Module) == 1,
        "Processor source parts are distinct from the single published HWIR module");
    Check(real.Value.SourceInventory.Symbols.Count(s => s.Assembly == processor.Assembly && s.ContainingType == processor.Symbol) == 13,
        "Processor nested source types retain semantic containing identity");
    Check(processor.Coverage?.Hwir == "not-established" && processor.Coverage.IndependentVerification == "not-run" &&
        !string.IsNullOrWhiteSpace(processor.BlockingReason), "Processor source coverage and blocker survive import");
    if (processor.TypeDependencies is not null)
    {
        SourceTypeReferenceResolver resolver = new SourceTypeReferenceResolver(real.Value.SourceInventory.Symbols);
        Check(resolver.Resolve("global::YAKSys_Hybrid_CPU.Core.MicroOpScheduler").Count == 1 &&
            resolver.Resolve("global::YAKSys_Hybrid_CPU.Core.MicroOpScheduler")[0].Assembly == processor.Assembly &&
            resolver.Resolve("global::not.a.source.type").Count == 0 &&
            new SourceTypeReferenceResolver(new[] { processor, processor with { Assembly = "other-assembly" } }).Resolve(processor.Symbol).Count == 2,
            "source references distinguish unique, missing and cross-assembly ambiguous symbols");
        Check(processor.Accessibility == "Public" && processor.TypeDependencies.Contains("global::YAKSys_Hybrid_CPU.Core.MicroOpScheduler"),
            "Processor accessibility and observed type dependency survive import");
        StudioSourceInventorySymbol attributesType = real.Value.SourceInventory.Symbols.Single(s => s.Symbol == "global::YAKSys_Hybrid_CPU.Core.Diagnostics.ProfileSerializerContext");
        Check(attributesType.Attributes?.Any(a => a.Type.Contains("JsonSourceGenerationOptionsAttribute", StringComparison.Ordinal) && a.Text.Contains('\n')) == true &&
            processor.Declarations.Any(d => d.Modifiers?.Contains("partial") == true) &&
            processor.Members?.Any(m => m.Accessibility is not null && m.IsStatic is not null) == true,
            "type attributes, partial modifiers and member metadata survive import");
    }
    Check(processor.Members?.Count == 87 && processor.Members.Any(m => m.Id.Contains("AllocateCompatThreadDomains", StringComparison.Ordinal) &&
        m.Kind == "Method" && m.ObservedDependencyCount == 4 && m.Locations.Any(l => l.Line == 100)),
        "Processor member identity, kind, observed dependencies and source coordinates survive import");
    Check(processor.Declarations.Sum(d => d.MemberIds?.Count ?? 0) == 170 &&
        processor.Declarations.SelectMany(d => d.MemberIds ?? Array.Empty<string>()).All(id => processor.Members!.Any(m => m.Id == id)),
        "Processor partial declarations preserve their member identities");
    if (real.Value.SourceDependencies is { } sourceDependencies)
    {
        string key = processor.Assembly + "|" + processor.Symbol + "|" +
            "M:YAKSys_Hybrid_CPU.Processor.AllocateCompatThreadDomains(YAKSys_Hybrid_CPU.ProcessorConfig)";
        Check(sourceDependencies.TryGetValue(key, out IReadOnlyList<StudioObservedDependency>? edges) && edges.Count == 4 &&
            edges.Any(e => e.Target.Contains("IOMMU.AllocateDomain", StringComparison.Ordinal) && e.Line == 110),
            "Processor observed dependency target and source coordinate survive import");
        StudioObservedDependency edge = edges!.Single(e => e.Target.Contains("IOMMU.AllocateDomain", StringComparison.Ordinal));
        SourceTypeReferenceResolver resolver = new SourceTypeReferenceResolver(real.Value.SourceInventory.Symbols);
        IReadOnlyList<StudioSourceInventorySymbol> targets = resolver.ResolveMember(edge.Assembly, edge.Target);
        Check(targets.Count == 1 && targets[0].Symbol == "global::YAKSys_Hybrid_CPU.Memory.IOMMU" &&
            resolver.ResolveMember("Different.Assembly, Version=0.0.0.0", edge.Target).Count == 0 &&
            new SourceTypeReferenceResolver(new[] { targets[0], targets[0] }).ResolveMember(edge.Assembly, edge.Target).Count == 2,
            "observed member targets require a unique simple assembly and member identity");
    }
    if (real.Value.Artifacts.Any(a => a.Artifact.Id == "windows-candidate-receipt"))
    {
        Check(real.Value.RtlText?.Contains("module scalar_addw", StringComparison.Ordinal) == true &&
            real.Value.Signals?.Signals.Any(s => s.HierarchicalName.EndsWith(".result", StringComparison.Ordinal)) == true &&
            real.Value.Timeline?.Transitions.Count > 0 && real.Value.Graph.Trust == StudioDocumentTrust.StructuralOnly,
            "imported candidate RTL and real VCD load without promoting trust");
        StudioSourceLocation source = real.Value.SourceMap!.Mappings.First(m => m.Source.Symbol == "YAKSys_Hybrid_CPU.Core.ScalarAluOps.AddWord").Source;
        Check(CapturedNodeSource.Excerpt(real.Value, source)?.Contains("AddWord", StringComparison.Ordinal) == true &&
            CapturedNodeSource.Excerpt(real.Value, source with { Commit = new string('0', 40) }) is null &&
            CapturedNodeSource.Excerpt(real.Value, source with { Symbol = "YAKSys_Hybrid_CPU.Core.ScalarAluOps.NoSuchMethod" }) is null,
            "captured source excerpt requires matching provenance and unambiguous source member");
    }
    if (real.Value.SourceInventory.CapturedSourceFiles is { } files)
        Check(processor.Declarations.All(d => files.Any(f => string.Equals(f.Path, d.File, StringComparison.OrdinalIgnoreCase))) &&
            files.Count > 1000, "captured identities cover Processor parts without claiming current freshness");
    if (real.Value.CapturedSourceTexts is { } texts)
        Check(processor.Declarations.All(d => texts.TryGetValue(d.File, out string? text) && text.Contains("partial struct Processor", StringComparison.Ordinal)) &&
            texts.Count > 1000, "captured Processor source text is available from validated artifact");
    Console.WriteLine("Real source-only inventory load PASS; no CPU HWIR claim.");
    return;
}

StudioGraphSnapshot graph = HybridCpuDemoSnapshot.Create();
Check(graph.Nodes.Count == 13 && graph.Edges.Count == 12, "demo CPU hierarchy counts");
Check(StudioSnapshotValidator.Validate(graph).Count == 0, "concept graph structurally valid");
Check(graph.Trust == StudioDocumentTrust.Untrusted, "no fraudulent hardware proof");

DotGraphExporter dot = new DotGraphExporter();
string first = dot.Export(graph);
Check(first == dot.Export(graph) && first.Contains("Lane 6", StringComparison.Ordinal),
    "deterministic DOT with typed lanes");

StudioGraphSnapshot invalid = graph with { Edges = [new("bad", "hybridcpu", "missing", StudioGraphEdgeKind.Data)] };
Check(StudioSnapshotValidator.Validate(invalid).Count > 0, "dangling edge refusal");
StudioGraphSnapshot fabricated = graph with { Trust = StudioDocumentTrust.VerifiedEvidence };
Check(StudioSnapshotValidator.Validate(fabricated).Count > 0, "fabricated verified proof refused");

string root = Path.Combine(Path.GetTempPath(), "cwstudio-smoke-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
try
{
    await File.WriteAllTextAsync(Path.Combine(root, "demo.dot"), first);
    string jsonGraph = JsonSerializer.Serialize(graph, StudioJson.Options);
    await File.WriteAllTextAsync(Path.Combine(root, "graph.json"), jsonGraph);
    JsonStudioGraphReader reader = new JsonStudioGraphReader();
    StudioLoadResult<StudioGraphSnapshot> loaded = await reader.ReadAsync(Path.Combine(root, "graph.json"));
    Check(loaded.Success && loaded.Value?.Nodes.Count == 13, "graph JSON roundtrip");

    string vcd = "$date now $end\n$scope module top $end\n" +
        "$var wire 1 ! clk $end\n$var wire 64 # result [63:0] $end\n" +
        "$upscope $end\n$enddefinitions $end\n#0\n0!\n";
    await File.WriteAllTextAsync(Path.Combine(root, "trace.vcd"), vcd);
    StudioLoadResult<StudioSignalCatalog> catalog = await new VcdCatalogReader().ReadHeaderAsync(Path.Combine(root, "trace.vcd"));
    Check(catalog.Success && catalog.Value?.Signals.Count == 2 &&
        catalog.Value.Signals[0].HierarchicalName == "top.clk" &&
        catalog.Value.HasValueTransitions == false, "read VCD declarations, not transitions");

    StudioProjectManifest manifest = new StudioProjectManifest(StudioContractVersions.Project, "demo", "Demo",
        [new("graph", StudioArtifactKind.HardwareIr, "graph.json")], "graph");
    await File.WriteAllTextAsync(Path.Combine(root, "studio.project.json"),
        JsonSerializer.Serialize(manifest, StudioJson.Options));
    StudioLoadResult<StudioProjectManifest> project = await new JsonStudioProjectReader().ReadAsync(
        Path.Combine(root, "studio.project.json"));
    Check(project.Success, "project manifest JSON roundtrip");

    // A real, previously validated publication is preferred over synthetic startup
    // contents. CLI arguments win; environment/last-opened are only existing paths.
    string publishedPath = Path.Combine(root, "studio.project.json");
    Check(StudioStartupProject.Resolve(Array.Empty<string>(), null, null) is null,
        "fresh start requires a real project, never implicit conceptual demo");
    Check(StudioStartupProject.Resolve(new[] { publishedPath }, null, null) ==
            Path.GetFullPath(publishedPath) &&
          StudioStartupProject.Resolve(new[] { "--project", publishedPath }, null, null) ==
            Path.GetFullPath(publishedPath), "explicit CLI manifest forms");
    Check(StudioStartupCommandLine.Usage.Contains("--external-tools-profile", StringComparison.Ordinal) &&
          StudioStartupCommandLine.InvalidArgumentsMessage.Contains("no tools were inspected or launched", StringComparison.OrdinalIgnoreCase),
        "invalid CLI guidance documents profile syntax and the no-launch outcome without echoing paths");
    string externalProfileArgument = Path.Combine(root, "operator-profile", "external-tools.local.json");
    StudioStartupSelection combinedStartup = StudioStartupCommandLine.Resolve(
        new[] { "--external-tools-profile", externalProfileArgument, "--project", publishedPath }, null, null);
    Check(combinedStartup.ProjectPath == Path.GetFullPath(publishedPath) &&
          combinedStartup.ExternalToolsProfilePath == externalProfileArgument,
        "project and explicit external-tools profile options compose in one launch");
    Check(StudioStartupCommandLine.Resolve(new[] { publishedPath, "--external-tools-profile", externalProfileArgument },
            null, null).ProjectPath == Path.GetFullPath(publishedPath),
        "external-tools profile option preserves legacy positional project path");
    foreach (string[] invalidProfileArguments in new[]
    {
        new[] { "--external-tools-profile" },
        new[] { "--external-tools-profile", externalProfileArgument, "--external-tools-profile", externalProfileArgument },
        new[] { "--external-tools-profile", "relative-profile.json" },
        new[] { "--external-tools-profile", Path.Combine(root, "folder", "..", "profile.json") },
        new[] { "--external-tools-profile", @"\\server\share\external-tools.local.json" },
        new[] { "--external-tools-profile", externalProfileArgument + ":stream" },
        new[] { "--external-tools-profile", externalProfileArgument + "\n" },
        new[] { "--external-tools-profile", new string('x', 4097) },
        new[] { "--unsupported-startup-option" }
    })
    {
        bool refusedProfileArgument = false;
        try { _ = StudioStartupCommandLine.Resolve(invalidProfileArguments, null, null); }
        catch (ArgumentException) { refusedProfileArgument = true; }
        Check(refusedProfileArgument, "invalid external-tools profile argument refused");
    }
    Check(StudioStartupProject.Resolve(Array.Empty<string>(), publishedPath, null) ==
            Path.GetFullPath(publishedPath), "explicit environment path autoload");
    string prefDir = Path.Combine(root, "preferences");
    Check(StudioRecentProjectStore.TryRememberValidated(publishedPath, prefDir),
        "remember only successfully opened manifest paths");
    string? recent = StudioRecentProjectStore.Read(prefDir);
    Check(recent == publishedPath &&
          StudioStartupProject.Resolve(Array.Empty<string>(), null, recent) == publishedPath,
        "relaunch reads the last validated project path without discovery");
    Check(StudioStartupProject.Resolve(Array.Empty<string>(), publishedPath, recent) == publishedPath,
        "environment overrides remembered project");
    Check(StudioStartupProject.Resolve(Array.Empty<string>(),
            Path.Combine(root, "missing", "studio.project.json"), recent) == publishedPath,
        "missing environment manifest falls back to last validated real project");
    Check(StudioStartupProject.Resolve(Array.Empty<string>(),
            Path.Combine(root, "missing", "studio.project.json"), null) is null,
        "missing source never triggers a synthetic fallback");
    bool rejectedArgs = false;
    try { StudioStartupProject.Resolve(new[] { "--project" }, null, null); }
    catch (ArgumentException) { rejectedArgs = true; }
    Check(rejectedArgs, "malformed CLI argument refused");
    rejectedArgs = false;
    try { StudioStartupProject.Resolve(new[] { Path.Combine(root, "fake.json") }, null, null); }
    catch (ArgumentException) { rejectedArgs = true; }
    Check(rejectedArgs, "non-studio manifest refused");
    string rememberedFile = Path.Combine(prefDir, "last-validated-project.txt");
    File.WriteAllText(rememberedFile, new string('x', 9000));
    Check(StudioRecentProjectStore.Read(prefDir) is null,
        "oversized remembered-project preferences refused");

    WorkspaceArtifactLocator locator = new WorkspaceArtifactLocator();
    string resolved = locator.ResolveExistingPath(root, manifest.Artifacts[0]);
    Check(resolved == Path.Combine(root, "graph.json"), "sandbox-relative artifact path");
    bool escaped = false;
    try
    {
        locator.ResolveExistingPath(root,
            new("evil", StudioArtifactKind.HardwareIr, "../outside.json"));
    }
    catch (InvalidDataException) { escaped = true; }
    Check(escaped, "path traversal rejected");

    string hwir = """
        {
          "schemaVersion":"hwir/v0.1",
          "topModule":"top",
          "modules":[
            {"id":"top","name":"top","ports":[],"nodes":[
              {"id":"add","opcode":"add_wrap","operands":["a","b"]}
            ],"instances":[
              {"id":"sub","moduleReference":"child"}
            ]},
            {"id":"child","name":"child","ports":[],"nodes":[],"instances":[]}
          ]
        }
        """;
    await File.WriteAllTextAsync(Path.Combine(root, "input.hwir.json"), hwir);
    StudioLoadResult<StudioGraphSnapshot> imported = await new HwirGraphImport().ReadAsync(Path.Combine(root, "input.hwir.json"));
    Check(imported.Success && imported.Value?.Nodes.Count == 4 &&
        imported.Value.Trust == StudioDocumentTrust.StructuralOnly,
        "read-only HWIR graph import without verification");

    // Real source-derived AddWord-style HWIR wiring must show actual dependencies,
    // not just module->node ownership lines or an invented datapath.
    string connectedHwir = """
        {
          "schemaVersion":"hwir/v0.1","topModule":"scalar_addw",
          "modules":[{
            "id":"scalar_addw","name":"scalar_addw",
            "ports":[
              {"name":"op1","direction":"input"},
              {"name":"op2","direction":"input"},
              {"name":"result","direction":"output"}],
            "nodes":[
              {"id":"n0002","opcode":"add","operands":["op1","op2"]},
              {"id":"out_driver","outputPort":"result","value":"n0002"}],
            "instances":[]
          }]
        }
        """;
    string connectedPath = Path.Combine(root, "connected.hwir.json");
    await File.WriteAllTextAsync(connectedPath, connectedHwir);
    StudioLoadResult<StudioGraphSnapshot> connectedGraph = await new HwirGraphImport().ReadAsync(connectedPath);
    Check(connectedGraph.Success && connectedGraph.Value is not null &&
          connectedGraph.Value.Trust == StudioDocumentTrust.StructuralOnly &&
          connectedGraph.Value.Edges.Any(e => e.FromId == "port:scalar_addw:op1" &&
              e.ToId == "hwir:scalar_addw:n0002" && e.Kind == StudioGraphEdgeKind.Data) &&
          connectedGraph.Value.Edges.Any(e => e.FromId == "hwir:scalar_addw:n0002" &&
              e.ToId == "hwir:scalar_addw:out_driver") &&
          connectedGraph.Value.Edges.Any(e => e.FromId == "hwir:scalar_addw:out_driver" &&
              e.ToId == "port:scalar_addw:result" && e.Kind == StudioGraphEdgeKind.Drives),
        "actual producer operand and output-drive edges retained structurally");
    string ghostHwir = connectedHwir.Replace(
        "\"operands\":[\"op1\",\"op2\"]", "\"operands\":[\"ghost\",\"op2\"]",
        StringComparison.Ordinal);
    Check(ghostHwir != connectedHwir, "broken HWIR fixture really changed");
    await File.WriteAllTextAsync(connectedPath, ghostHwir);
    StudioLoadResult<StudioGraphSnapshot> ghostGraph = await new HwirGraphImport().ReadAsync(connectedPath);
    Check(!ghostGraph.Success && ghostGraph.Error?.Contains("operand") == true,
        "unresolved HWIR input cannot fabricate a diagram connection");

    string hierarchyHwir = """
        {"schemaVersion":"hwir/v0.1","topModule":"parent","modules":[
          {"id":"parent","ports":[{"name":"a","direction":"input"},{"name":"result","direction":"output"}],
           "nodes":[],"instances":[{"id":"unit","moduleReference":"child","portConnections":{"input":"a","output":"result"}}]},
          {"id":"child","ports":[{"name":"input","direction":"input"},{"name":"output","direction":"output"}],
           "nodes":[{"id":"drive","outputPort":"output","value":"input"}],"instances":[]}]}
        """;
    await File.WriteAllTextAsync(connectedPath, hierarchyHwir);
    StudioLoadResult<StudioGraphSnapshot> hierarchyGraph = await new HwirGraphImport().ReadAsync(connectedPath);
    Check(hierarchyGraph.Success && hierarchyGraph.Value is not null &&
        hierarchyGraph.Value.Edges.Any(e => e.FromId == "port:parent:a" && e.ToId == "instance:parent:unit" && e.Label == "input") &&
        hierarchyGraph.Value.Edges.Any(e => e.FromId == "instance:parent:unit" && e.ToId == "port:parent:result" && e.Label == "output") &&
        hierarchyGraph.Value.Edges.Any(e => e.FromId == "hwir:child:drive" && e.ToId == "port:child:output"),
        "actual instance pin directions and child output drive survive import");
    await File.WriteAllTextAsync(connectedPath, hierarchyHwir.Replace("\"input\":\"a\"", "\"input\":\"ghost\"", StringComparison.Ordinal));
    StudioLoadResult<StudioGraphSnapshot> badPin = await new HwirGraphImport().ReadAsync(connectedPath);
    Check(!badPin.Success && badPin.Error?.Contains("pin mapping") == true, "missing instance pin signal is refused");
    await File.WriteAllTextAsync(connectedPath, hierarchyHwir.Replace("\"moduleReference\":\"child\"", "\"moduleReference\":\"missing_child\"", StringComparison.Ordinal));
    StudioLoadResult<StudioGraphSnapshot> missingTarget = await new HwirGraphImport().ReadAsync(connectedPath);
    Check(missingTarget.Success && missingTarget.Value?.Nodes.Single(n => n.Id == "instance:parent:unit").Properties is { } targetProperties &&
        targetProperties["targetModule"] == "missing_child" && targetProperties["targetStatus"] == "unresolved" &&
        !missingTarget.Value.Edges.Any(e => e.FromId == "instance:parent:unit" && e.Kind == StudioGraphEdgeKind.Instantiates),
        "missing instance target remains explicit and has no invented module edge");


    // Cross-repo contract test: equivalent to CircuitWeave.Visualization.Export bundle shape.
    string bundleDir = Path.Combine(root, "published");
    Directory.CreateDirectory(bundleDir);
    string preview = Path.Combine(bundleDir, "hwir-preview.json");
    string sourceMap = Path.Combine(bundleDir, "source-map.json");
    string sv = Path.Combine(bundleDir, "candidate.sv");
    string vcdPath = Path.Combine(bundleDir, "test.vcd");
    await File.WriteAllTextAsync(preview, hwir);
    await File.WriteAllTextAsync(vcdPath, vcd);
    await File.WriteAllTextAsync(sv, "module top; endmodule\n");
    await File.WriteAllTextAsync(sourceMap, """
        {
          "schemaVersion": "cwstudio.sourcemap/v1",
          "snapshotId": "published-demo",
          "completeness": "partial",
          "mappings": [
            {
              "graphNodeId": "module:top",
              "source": {
                "repository": "https://example.invalid/demo",
                "commit": "012345",
                "relativePath": "Core/Alu.cs",
                "symbol": "Alu.AddWord"
              },
              "assembly": "Demo",
              "sourceIdentityDigest": "illustrative-only",
              "role": "Primary",
              "hwirNodeId": null,
              "rtlSignal": null
            }
          ]
        }
        """);
    async Task<StudioArtifactReference> Item(string name, StudioArtifactKind kind, string filename)
    {
        byte[] data = await File.ReadAllBytesAsync(Path.Combine(bundleDir, filename));
        string sha = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(data))
            .ToLowerInvariant();
        return new(name, kind, filename, sha, data.Length);
    }
    StudioProjectManifest bundleManifest = new StudioProjectManifest(
        StudioContractVersions.Project, "published-demo", "Published (candidate only)",
        [
            await Item("hwir", StudioArtifactKind.HardwareIr, "hwir-preview.json"),
            await Item("source", StudioArtifactKind.SourceMap, "source-map.json"),
            await Item("rtl", StudioArtifactKind.SystemVerilog, "candidate.sv"),
            await Item("vcd", StudioArtifactKind.VcdWaveform, "test.vcd")
        ], "hwir");
    string publishedManifest = Path.Combine(bundleDir, "studio.project.json");
    await File.WriteAllTextAsync(publishedManifest,
        JsonSerializer.Serialize(bundleManifest, StudioJson.Options));
    StudioWorkspaceLoader workspaceLoader = new StudioWorkspaceLoader();
    StudioLoadResult<StudioWorkspaceSession> loadedWorkspace = await workspaceLoader.OpenAsync(publishedManifest);
    Check(loadedWorkspace.Success && loadedWorkspace.Value is not null,
        "published cross-repository manifest + verified integrity imports");
    StudioWorkspaceSession session = loadedWorkspace.Value!;
    byte[] originalSourceMapBytes = await File.ReadAllBytesAsync(sourceMap);
    try
    {
        string sourceMapText = System.Text.Encoding.UTF8.GetString(originalSourceMapBytes);
        foreach (string? invalidCoordinate in new[] { "\"line\":0,", "\"column\":-1," })
        {
            string changed = sourceMapText.Replace("\"symbol\": \"Alu.AddWord\"", invalidCoordinate + "\"symbol\": \"Alu.AddWord\"", StringComparison.Ordinal);
            Check(changed != sourceMapText, "source map coordinate mutant changed fixture");
            await File.WriteAllTextAsync(sourceMap, changed);
            StudioArtifactReference newSource = await Item("source", StudioArtifactKind.SourceMap, "source-map.json");
            StudioProjectManifest changedManifest = bundleManifest with { Artifacts = bundleManifest.Artifacts.Select(a => a.Id == "source" ? newSource : a).ToArray() };
            await File.WriteAllTextAsync(publishedManifest, JsonSerializer.Serialize(changedManifest, StudioJson.Options));
            StudioLoadResult<StudioWorkspaceSession> rejected = await workspaceLoader.OpenAsync(publishedManifest);
            Check(!rejected.Success && rejected.Error?.Contains("coordinates must be positive", StringComparison.Ordinal) == true,
                "source map refuses nonpositive coordinates with matching artifact hash");
        }
    }
    finally
    {
        await File.WriteAllBytesAsync(sourceMap, originalSourceMapBytes);
        await File.WriteAllTextAsync(publishedManifest, JsonSerializer.Serialize(bundleManifest, StudioJson.Options));
    }
    StudioArtifactInspection publishedWaveform = session.Artifacts.Single(a =>
        a.Artifact.Kind == StudioArtifactKind.VcdWaveform);
    StudioWaveformArtifactSelection waveformSelection =
        StudioWaveformArtifactSelection.Capture(session, publishedWaveform);
    Check(waveformSelection.IsCurrent(session),
        "published waveform selection binds to the exact inspected project snapshot");
    Check((await waveformSelection.CaptureVcdIndexAsync(session)).Index.Catalog.Signals.Count == 2,
        "project waveform index accepts captured bytes");
    byte[] originalWaveBytes = await File.ReadAllBytesAsync(publishedWaveform.AbsolutePath);
    try
    {
        await File.AppendAllTextAsync(publishedWaveform.AbsolutePath, "\n");
        bool staleRefused = false;
        try { _ = await waveformSelection.CaptureVcdIndexAsync(session); }
        catch (InvalidDataException) { staleRefused = true; }
        Check(staleRefused, "project waveform indexing refuses modified bytes even with a current session");
    }
    finally { await File.WriteAllBytesAsync(publishedWaveform.AbsolutePath, originalWaveBytes); }
    Check(!waveformSelection.IsCurrent(session with { Project = session.Project with { ProjectId = "replacement-project" } }),
        "published waveform selection becomes stale after project switch");
    Check(!waveformSelection.IsCurrent(session with
        { Artifacts = session.Artifacts.Select(a => a.Artifact.Id == publishedWaveform.Artifact.Id
            ? a with { ActualSha256 = new string('0', 64) } : a).ToArray() }),
        "published waveform selection becomes stale after artifact byte change");
    bool unlistedWaveformRefused = false;
    try
    {
        StudioArtifactReference unlistedReference = await Item("unlisted-vcd", StudioArtifactKind.VcdWaveform, "test.vcd");
        StudioArtifactInspection unlisted = new(unlistedReference, Path.Combine(bundleDir, "test.vcd"),
            unlistedReference.Sha256!, true, unlistedReference.ByteLength!.Value);
        _ = StudioWaveformArtifactSelection.Capture(session, unlisted);
    }
    catch (InvalidDataException) { unlistedWaveformRefused = true; }
    Check(unlistedWaveformRefused, "unlisted waveform cannot claim project provenance");
    Check(session.Graph.Trust == StudioDocumentTrust.StructuralOnly,
        "no proof status promoted from manifest");
    Check(session.SourceMap?.Mappings.Count == 1 &&
        session.SourceMap.Mappings[0].GraphNodeId == "module:top" &&
        session.SourceMap.Mappings[0].RtlSignal is null,
        "exact source map retained without fabricating RTL signal");
    Check(session.Signals?.Signals.Count == 2 &&
        session.RtlText?.Contains("module top", StringComparison.Ordinal) == true,
        "VCD header and small candidate RTL inspected");
    Check(session.Artifacts.All(a => a.HasDeclaredDigest), "every declared hash checked");
    Check(session.Diagnostics.Any(d => d.Contains("not RTL equivalence", StringComparison.Ordinal)),
        "integrity never mistaken for equivalence");
    string bridgeFile = Path.Combine(bundleDir, "bridge.json");
    string bridgeJson = """
        {"schema":"circuitweave.bridge-hwir-provenance/v1","status":"candidateUnqualified",
         "originalSourceSha256":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
         "metadataSha256":"bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb",
         "hwirSha256":"cccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccc",
         "scope":"Candidate only", "sourceSnapshot":{"schema":"hybridcpu.hardwarebridge.source-snapshot/v1",
         "snapshotDigest":"dddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddd",
         "documents":[{"virtualPath":"src/Model.cs","sha256":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"}]}}
        """;
    await File.WriteAllTextAsync(bridgeFile, bridgeJson);
    StudioArtifactReference bridgeItem = await Item("bridge", StudioArtifactKind.BridgeProvenance, "bridge.json");
    StudioProjectManifest bridgeManifest = bundleManifest with { Artifacts = bundleManifest.Artifacts.Append(bridgeItem).ToArray() };
    await File.WriteAllTextAsync(publishedManifest, JsonSerializer.Serialize(bridgeManifest, StudioJson.Options));
    StudioLoadResult<StudioWorkspaceSession> bridgeLoaded = await workspaceLoader.OpenAsync(publishedManifest);
    Check(bridgeLoaded.Success && bridgeLoaded.Value?.BridgeProvenance?.SourcePath == "src/Model.cs" &&
        bridgeLoaded.Value.Graph.Trust == StudioDocumentTrust.StructuralOnly, "bridge provenance is unqualified");
    await File.WriteAllTextAsync(bridgeFile, bridgeJson.Replace("candidateUnqualified", "verified", StringComparison.Ordinal));
    bridgeItem = await Item("bridge", StudioArtifactKind.BridgeProvenance, "bridge.json");
    bridgeManifest = bridgeManifest with { Artifacts = bundleManifest.Artifacts.Append(bridgeItem).ToArray() };
    await File.WriteAllTextAsync(publishedManifest, JsonSerializer.Serialize(bridgeManifest, StudioJson.Options));
    Check(!(await workspaceLoader.OpenAsync(publishedManifest)).Success, "verified bridge assertion refused");
    await File.WriteAllTextAsync(publishedManifest, JsonSerializer.Serialize(bundleManifest, StudioJson.Options));

    string inventoryFile = Path.Combine(bundleDir, "inventory.json");
    string sourceInventoryJson = """
        {"schema":"circuitweave.source-coverage-index/v1","disposition":"incomplete-unqualified",
         "semanticReportSha256":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
         "project":"C:/model/test.csproj","configuration":"Debug","symbols":[
           {"symbol":"global::Demo.Processor","assembly":"Demo","kind":"Struct",
            "declarations":[{"location":{"file":"C:/model/A.cs","startLine":3,"startColumn":4},"memberIds":["F:Demo.Processor.A"]}],
            "members":[{"id":"F:Demo.Processor.A"}]}]}
        """;
    await File.WriteAllTextAsync(inventoryFile, sourceInventoryJson);
    StudioArtifactReference inventoryItem = await Item("inventory", StudioArtifactKind.SourceInventory, "inventory.json");
    StudioProjectManifest inventoryManifest = bundleManifest with { Artifacts = bundleManifest.Artifacts.Append(inventoryItem).ToArray() };
    await File.WriteAllTextAsync(publishedManifest, JsonSerializer.Serialize(inventoryManifest, StudioJson.Options));
    StudioLoadResult<StudioWorkspaceSession> inventoryLoaded = await workspaceLoader.OpenAsync(publishedManifest);
    Check(inventoryLoaded.Success && inventoryLoaded.Value?.SourceInventory?.Symbols.Single().Declarations.Single().Line == 3 &&
          inventoryLoaded.Value.Graph.Nodes.Count == session.Graph.Nodes.Count, "source-only inventory is separate from HWIR graph");
    JsonNode partialReference = System.Text.Json.Nodes.JsonNode.Parse(sourceInventoryJson)!;
    partialReference["symbols"]![0]!["declarations"]![0]!["memberIds"] = new JsonArray("F:Demo.Processor.NotCaptured");
    await File.WriteAllTextAsync(inventoryFile, partialReference.ToJsonString());
    inventoryItem = await Item("inventory", StudioArtifactKind.SourceInventory, "inventory.json");
    inventoryManifest = inventoryManifest with { Artifacts = bundleManifest.Artifacts.Append(inventoryItem).ToArray() };
    await File.WriteAllTextAsync(publishedManifest, JsonSerializer.Serialize(inventoryManifest, StudioJson.Options));
    StudioLoadResult<StudioWorkspaceSession> unresolvedInventory = await workspaceLoader.OpenAsync(publishedManifest);
    StudioWorkspaceSession? unresolvedInventoryWorkspace = unresolvedInventory.Value;
    Check(unresolvedInventory.Success && unresolvedInventoryWorkspace is not null &&
          unresolvedInventoryWorkspace.SourceInventory is null &&
          unresolvedInventoryWorkspace.Diagnostics.Any(d => d.Contains("Source inventory/captured-source linkage is unavailable", StringComparison.Ordinal)),
        "unresolved optional inventory is omitted while the structurally valid workspace remains usable");
    partialReference["symbols"]![0]!["coverage"] = new JsonObject
    {
        ["inventory"] = "partial-semantic", ["hardwareRole"] = "unclassified", ["hwir"] = "not-established",
        ["rtl"] = "not-established", ["simulation"] = "not-run", ["independentVerification"] = "not-run", ["studio"] = "not-published"
    };
    await File.WriteAllTextAsync(inventoryFile, partialReference.ToJsonString());
    inventoryItem = await Item("inventory", StudioArtifactKind.SourceInventory, "inventory.json");
    inventoryManifest = inventoryManifest with { Artifacts = bundleManifest.Artifacts.Append(inventoryItem).ToArray() };
    await File.WriteAllTextAsync(publishedManifest, JsonSerializer.Serialize(inventoryManifest, StudioJson.Options));
    StudioLoadResult<StudioWorkspaceSession> partialInventory = await workspaceLoader.OpenAsync(publishedManifest);
    Check(partialInventory.Success && partialInventory.Value?.SourceInventory?.Symbols.Single().Coverage?.Inventory == "partial-semantic" &&
        partialInventory.Value.SourceInventory.Symbols.Single().Declarations.Single().MemberIds!.Single() == "F:Demo.Processor.NotCaptured",
        "explicit partial-semantic coverage preserves an inert declaration-wide member reference");
    JsonNode annotated = System.Text.Json.Nodes.JsonNode.Parse(sourceInventoryJson)!;
    annotated["captureVerification"] = new System.Text.Json.Nodes.JsonObject
    {
        ["schema"] = "circuitweave.source-capture-check/v1",
        ["status"] = "producer-reported-listed-inputs-match",
        ["semanticReportSha256"] = new string('a', 64),
        ["sourceCaptureSha256"] = new string('b', 64),
        ["rootProject"] = "matched",
        ["projectGraphSha256"] = new string('c', 64),
        ["checkedFiles"] = 2,
        ["scope"] = "Producer reported only; not hardware proof."
    };
    await File.WriteAllTextAsync(inventoryFile, annotated.ToJsonString());
    inventoryItem = await Item("inventory", StudioArtifactKind.SourceInventory, "inventory.json");
    inventoryManifest = inventoryManifest with { Artifacts = bundleManifest.Artifacts.Append(inventoryItem).ToArray() };
    await File.WriteAllTextAsync(publishedManifest, JsonSerializer.Serialize(inventoryManifest, StudioJson.Options));
    StudioLoadResult<StudioWorkspaceSession> withProducerReport = await workspaceLoader.OpenAsync(publishedManifest);
    Check(withProducerReport.Success && withProducerReport.Value?.SourceInventory?.ProducerCheckedFiles == 2 &&
        withProducerReport.Value.SourceInventory.ProducerRootProjectStatus == "matched" &&
        withProducerReport.Value.SourceInventory.SourceCaptureSha256 == new string('b', 64) &&
        withProducerReport.Value.Graph.Trust == StudioDocumentTrust.StructuralOnly,
        "capture report stays unqualified; loader diagnostic: " +
        (withProducerReport.Error ?? string.Join("; ", withProducerReport.Value?.Diagnostics ?? Array.Empty<string>())));
    Check(withProducerReport.Value!.SourceInventory!.ProducerMetadataReferenceMode is null &&
        withProducerReport.Value.SourceInventory.ProducerMetadataReferenceCount is null,
        "older capture report has no invented metadata reference mode");
    async Task<StudioLoadResult<StudioWorkspaceSession>> LoadAnnotatedReferenceFixture()
    {
        await File.WriteAllTextAsync(inventoryFile, annotated.ToJsonString());
        inventoryItem = await Item("inventory", StudioArtifactKind.SourceInventory, "inventory.json");
        inventoryManifest = inventoryManifest with { Artifacts = bundleManifest.Artifacts.Append(inventoryItem).ToArray() };
        await File.WriteAllTextAsync(publishedManifest, JsonSerializer.Serialize(inventoryManifest, StudioJson.Options));
        return await workspaceLoader.OpenAsync(publishedManifest);
    }
    bool OptionalInventoryFallsBack(StudioLoadResult<StudioWorkspaceSession> result) =>
        result.Success && result.Value is { SourceInventory: null } &&
        result.Value.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
        result.Value.Diagnostics.Any(d => d.Contains(
            "Source inventory/captured-source linkage is unavailable", StringComparison.Ordinal));
    JsonObject referenceClaim = annotated["captureVerification"]!.AsObject();
    // Root-project capture status is required by the ordinary reader. A matching
    // producer report is only structural; missing/inconsistent fields cannot
    // authorize inventory or source joins even when artifact pins are refreshed.
    foreach ((string? rootStatus, string? captureHash, string label) in new (string?, string?, string)[]
    {
        (null, new string('b', 64), "missing rootProject"),
        ("matched", null, "matched root without capture digest"),
        ("not-captured", new string('b', 64), "not-captured with capture digest"),
        ("verified", new string('b', 64), "unsupported rootProject status"),
        ("matched", "invalid-digest", "malformed capture digest")
    })
    {
        referenceClaim.Remove("rootProject");
        referenceClaim.Remove("sourceCaptureSha256");
        if (rootStatus is not null) referenceClaim["rootProject"] = rootStatus;
        if (captureHash is not null) referenceClaim["sourceCaptureSha256"] = captureHash;
        Check(OptionalInventoryFallsBack(await LoadAnnotatedReferenceFixture()),
            "invalid producer root capture claim omitted safely: " + label);
    }
    referenceClaim["rootProject"] = "not-captured";
    referenceClaim.Remove("sourceCaptureSha256");
    StudioLoadResult<StudioWorkspaceSession> notCaptured = await LoadAnnotatedReferenceFixture();
    Check(notCaptured.Success && notCaptured.Value?.SourceInventory is
        { ProducerRootProjectStatus: "not-captured", SourceCaptureSha256: null, ProducerCheckedFiles: 2 } &&
        notCaptured.Value.Graph.Trust == StudioDocumentTrust.StructuralOnly,
        "explicit not-captured report with no capture digest remains unqualified");
    referenceClaim["sourceCaptureSha256"] = null;
    StudioLoadResult<StudioWorkspaceSession> explicitNullCapture = await LoadAnnotatedReferenceFixture();
    Check(explicitNullCapture.Success && explicitNullCapture.Value?.SourceInventory is
        { ProducerRootProjectStatus: "not-captured", SourceCaptureSha256: null } &&
        explicitNullCapture.Value.Graph.Trust == StudioDocumentTrust.StructuralOnly,
        "explicit null capture digest remains unqualified for not-captured root");
    referenceClaim["rootProject"] = "matched";
    referenceClaim["sourceCaptureSha256"] = new string('b', 64);
    referenceClaim["metadataReferenceMode"] = "executing-runtime";
    referenceClaim["metadataReferenceCount"] = 184;
    StudioLoadResult<StudioWorkspaceSession> withReferences = await LoadAnnotatedReferenceFixture();
    Check(withReferences.Success && withReferences.Value?.SourceInventory?.ProducerMetadataReferenceMode == "executing-runtime" &&
        withReferences.Value.SourceInventory.ProducerMetadataReferenceCount == 184 && withReferences.Value.Graph.Trust == StudioDocumentTrust.StructuralOnly,
        "valid runtime metadata provenance is retained as unqualified producer data");
    foreach ((JsonNode? mode, JsonNode? count, string? label) in new (JsonNode?, JsonNode?, string)[] {
        (null, JsonValue.Create(1), "count without mode"),
        (JsonValue.Create("framework"), JsonValue.Create(1), "unknown mode"),
        (JsonValue.Create("executing-runtime"), null, "missing count"),
        (JsonValue.Create("executing-runtime"), JsonValue.Create("184"), "non-numeric count"),
        (JsonValue.Create("executing-runtime"), JsonValue.Create(-1), "negative count"),
        (JsonValue.Create("executing-runtime"), JsonValue.Create(20001), "oversized count") })
    {
        referenceClaim.Remove("metadataReferenceMode"); referenceClaim.Remove("metadataReferenceCount");
        if (mode is not null) referenceClaim["metadataReferenceMode"] = mode;
        if (count is not null) referenceClaim["metadataReferenceCount"] = count;
        Check(OptionalInventoryFallsBack(await LoadAnnotatedReferenceFixture()),
            "invalid optional reference provenance is omitted safely: " + label);
    }
    referenceClaim.Remove("metadataReferenceMode"); referenceClaim.Remove("metadataReferenceCount");
    string identityPath = Path.GetFullPath(Path.Combine(bundleDir, "A.cs"));
    JsonObject identity = new System.Text.Json.Nodes.JsonObject { ["path"] = identityPath, ["sha256"] = new string('e', 64), ["length"] = 42 };
    annotated["capturedSourceFiles"] = new System.Text.Json.Nodes.JsonArray(identity);
    await File.WriteAllTextAsync(inventoryFile, annotated.ToJsonString());
    inventoryItem = await Item("inventory", StudioArtifactKind.SourceInventory, "inventory.json");
    inventoryManifest = inventoryManifest with { Artifacts = bundleManifest.Artifacts.Append(inventoryItem).ToArray() };
    await File.WriteAllTextAsync(publishedManifest, JsonSerializer.Serialize(inventoryManifest, StudioJson.Options));
    StudioLoadResult<StudioWorkspaceSession> withSourceIdentity = await workspaceLoader.OpenAsync(publishedManifest);
    Check(withSourceIdentity.Success && withSourceIdentity.Value?.SourceInventory?.CapturedSourceFiles?.Single().Sha256 == new string('e', 64),
        "captured source identity loaded as producer data without reading source");
    annotated["capturedSourceFiles"]!.AsArray().Add(identity.DeepClone());
    await File.WriteAllTextAsync(inventoryFile, annotated.ToJsonString());
    inventoryItem = await Item("inventory", StudioArtifactKind.SourceInventory, "inventory.json");
    inventoryManifest = inventoryManifest with { Artifacts = bundleManifest.Artifacts.Append(inventoryItem).ToArray() };
    await File.WriteAllTextAsync(publishedManifest, JsonSerializer.Serialize(inventoryManifest, StudioJson.Options));
    Check(OptionalInventoryFallsBack(await workspaceLoader.OpenAsync(publishedManifest)),
        "duplicate optional captured source identity is omitted safely");
    annotated["capturedSourceFiles"]!.AsArray().RemoveAt(1);
    await File.WriteAllTextAsync(inventoryFile, annotated.ToJsonString());
    inventoryItem = await Item("inventory", StudioArtifactKind.SourceInventory, "inventory.json");
    inventoryManifest = inventoryManifest with { Artifacts = bundleManifest.Artifacts.Append(inventoryItem).ToArray() };
    await File.WriteAllTextAsync(publishedManifest, JsonSerializer.Serialize(inventoryManifest, StudioJson.Options));
    JsonNode capturedBridge = System.Text.Json.Nodes.JsonNode.Parse(bridgeJson)!;
    capturedBridge["sourceKind"] = "capturedWorkingTree";
    capturedBridge["baseCommit"] = new string('1', 40);
    capturedBridge["sourceCaptureSha256"] = new string('d', 64);
    capturedBridge["sourceSnapshot"]!["languageHostMode"] = "roslyn-captured-working-tree";
    capturedBridge["sourceSnapshot"]!["documents"]![0]!["virtualPath"] = "Core/Alu.cs";
    await File.WriteAllTextAsync(bridgeFile, capturedBridge.ToJsonString());
    bridgeItem = await Item("bridge", StudioArtifactKind.BridgeProvenance, "bridge.json");
    StudioProjectManifest both = bundleManifest with { Artifacts = bundleManifest.Artifacts.Append(inventoryItem).Append(bridgeItem).ToArray() };
    await File.WriteAllTextAsync(publishedManifest, JsonSerializer.Serialize(both, StudioJson.Options));
    Check(!(await workspaceLoader.OpenAsync(publishedManifest)).Success, "mismatched captured bridge/inventory refused");
    string originalMap = await File.ReadAllTextAsync(sourceMap);
    await File.WriteAllTextAsync(sourceMap, originalMap.Replace("012345", new string('1', 40), StringComparison.Ordinal));
    StudioArtifactReference workingMap = await Item("source", StudioArtifactKind.SourceMap, "source-map.json");
    capturedBridge["sourceCaptureSha256"] = new string('b', 64);
    await File.WriteAllTextAsync(bridgeFile, capturedBridge.ToJsonString());
    bridgeItem = await Item("bridge", StudioArtifactKind.BridgeProvenance, "bridge.json");
    both = both with { Artifacts = bundleManifest.Artifacts.Select(a => a.Id == "source" ? workingMap : a).Append(inventoryItem).Append(bridgeItem).ToArray() };
    await File.WriteAllTextAsync(publishedManifest, JsonSerializer.Serialize(both, StudioJson.Options));
    StudioLoadResult<StudioWorkspaceSession> workingLoaded = await workspaceLoader.OpenAsync(publishedManifest);
    Check(workingLoaded.Success && workingLoaded.Value?.BridgeProvenance?.SourceKind == "capturedWorkingTree" &&
        workingLoaded.Value.Graph.Trust == StudioDocumentTrust.StructuralOnly, "captured working tree remains source-only candidate");
    await File.WriteAllTextAsync(sourceMap, originalMap);
    await File.WriteAllTextAsync(publishedManifest, JsonSerializer.Serialize(inventoryManifest, StudioJson.Options));
    annotated["captureVerification"]!["semanticReportSha256"] = new string('d', 64);
    await File.WriteAllTextAsync(inventoryFile, annotated.ToJsonString());
    inventoryItem = await Item("inventory", StudioArtifactKind.SourceInventory, "inventory.json");
    inventoryManifest = inventoryManifest with { Artifacts = bundleManifest.Artifacts.Append(inventoryItem).ToArray() };
    await File.WriteAllTextAsync(publishedManifest, JsonSerializer.Serialize(inventoryManifest, StudioJson.Options));
    Check(OptionalInventoryFallsBack(await workspaceLoader.OpenAsync(publishedManifest)),
        "mismatched optional capture report identity is omitted safely");
    await File.WriteAllTextAsync(inventoryFile, sourceInventoryJson);
    inventoryItem = await Item("inventory", StudioArtifactKind.SourceInventory, "inventory.json");
    inventoryManifest = inventoryManifest with { Artifacts = bundleManifest.Artifacts.Append(inventoryItem).ToArray() };
    await File.WriteAllTextAsync(publishedManifest, JsonSerializer.Serialize(inventoryManifest, StudioJson.Options));
    await File.WriteAllTextAsync(inventoryFile, sourceInventoryJson.Replace("incomplete-unqualified", "verified", StringComparison.Ordinal));
    StudioLoadResult<StudioWorkspaceSession> altered = await workspaceLoader.OpenAsync(publishedManifest);
    Check(!altered.Success, "changed inventory digest refused");
    inventoryItem = await Item("inventory", StudioArtifactKind.SourceInventory, "inventory.json");
    inventoryManifest = inventoryManifest with { Artifacts = bundleManifest.Artifacts.Append(inventoryItem).ToArray() };
    await File.WriteAllTextAsync(publishedManifest, JsonSerializer.Serialize(inventoryManifest, StudioJson.Options));
    StudioLoadResult<StudioWorkspaceSession> forgedInventory = await workspaceLoader.OpenAsync(publishedManifest);
    Check(OptionalInventoryFallsBack(forgedInventory),
        "qualified optional inventory is omitted even with matching digest");
    await File.WriteAllTextAsync(inventoryFile, "{\"schema\":\"circuitweave.source-coverage-index/v1\"}");
    inventoryItem = await Item("inventory", StudioArtifactKind.SourceInventory, "inventory.json");
    inventoryManifest = inventoryManifest with { Artifacts = bundleManifest.Artifacts.Append(inventoryItem).ToArray() };
    await File.WriteAllTextAsync(publishedManifest, JsonSerializer.Serialize(inventoryManifest, StudioJson.Options));
    Check(OptionalInventoryFallsBack(await workspaceLoader.OpenAsync(publishedManifest)),
        "missing optional inventory fields are omitted while the project remains usable");
    await File.WriteAllTextAsync(publishedManifest, JsonSerializer.Serialize(bundleManifest, StudioJson.Options));
    await File.AppendAllTextAsync(sv, "// tampered\n");
    StudioLoadResult<StudioWorkspaceSession> tampered = await workspaceLoader.OpenAsync(publishedManifest);
    Check(!tampered.Success &&
          (tampered.Error?.Contains("SHA-256", StringComparison.Ordinal) == true ||
           tampered.Error?.Contains("byte length differs", StringComparison.OrdinalIgnoreCase) == true),
        "tampered RTL fails closed");
    await File.WriteAllTextAsync(sv, "module top; endmodule\n");

    string brokenMap = await File.ReadAllTextAsync(sourceMap);
    await File.WriteAllTextAsync(sourceMap, brokenMap.Replace(
        "published-demo", "different-snapshot", StringComparison.Ordinal));
    // Recalculate its digest: a valid hash cannot cover wrong semantic ownership.
    StudioArtifactReference updatedSource = await Item("source", StudioArtifactKind.SourceMap, "source-map.json");
    StudioProjectManifest wrongManifest = bundleManifest with
    {
        Artifacts = bundleManifest.Artifacts.Select(a =>
            a.Id == "source" ? updatedSource : a).ToArray()
    };
    await File.WriteAllTextAsync(publishedManifest,
        JsonSerializer.Serialize(wrongManifest, StudioJson.Options));
    StudioLoadResult<StudioWorkspaceSession> mismatch = await workspaceLoader.OpenAsync(publishedManifest);
    Check(!mismatch.Success &&
        mismatch.Error?.Contains("snapshotId", StringComparison.Ordinal) == true,
        "signed-off local hashes do not permit mismatched source map ownership");

    // Selection of a directory / unrelated JSON must never run arbitrary scripts.
    StudioLoadResult<StudioWorkspaceSession> wrongName = await workspaceLoader.OpenAsync(preview);
    Check(!wrongName.Success, "open only explicit studio.project.json");


    // CW-STUDIO-06 producer-style immutable snapshot layout + candidate trace/waveform preview.
    string publishedRoot = Path.Combine(root, "immutable-workspace");
    string snapshotDigest = new string('b', 64);
    string snapshotFolder = Path.Combine(publishedRoot, "snapshots", snapshotDigest);
    Directory.CreateDirectory(snapshotFolder);
    await File.WriteAllTextAsync(Path.Combine(snapshotFolder, "hwir-preview.json"), hwir);
    string valueVcd = "$scope module top $end\n$var wire 1 ! clk $end\n" +
        "$var wire 4 # bus [3:0] $end\n$upscope $end\n$enddefinitions $end\n" +
        "#0\nx!\nb10xz #\n#5\n1!\n#8\nb0010 #\n";
    await File.WriteAllTextAsync(Path.Combine(snapshotFolder, "signals.vcd"), valueVcd);
    string goldenJsonl = """
        {"schemaVersion":"cwstudio.retire-trace/v1","sourceKind":"golden","evidenceDigest":null,"disposition":"candidateUnqualified"}
        {"sequence":0,"contextId":0,"pc":18446744073709551615,"instruction":5,"slotClass":"scalar","registerWrite":"r1=5","memoryEffects":"","trap":""}
        {"sequence":1,"contextId":2,"pc":8,"instruction":7,"slotClass":"branch","registerWrite":"","memoryEffects":"","trap":""}
        """ + "\n";
    string rtlJsonl = goldenJsonl.Replace("\"sourceKind\":\"golden\"", "\"sourceKind\":\"rtl\"")
        .Replace("\"r1=5\"", "\"r1=6\"");
    await File.WriteAllTextAsync(Path.Combine(snapshotFolder, "golden.jsonl"), goldenJsonl);
    await File.WriteAllTextAsync(Path.Combine(snapshotFolder, "rtl.jsonl"), rtlJsonl);
    string buildStatePath = Path.Combine(snapshotFolder, "studio-build-state.json");
    string diagnosticState = JsonSerializer.Serialize(new
    {
        schemaVersion = "cwstudio.build-state/v1",
        projectId = "published-candidate",
        buildId = "build-123",
        status = "candidateOnly",
        hwirDigest = new string('c', 64),
        sourceDigest = (string?)null,
        bindingsLockDigest = (string?)null,
        targetName = "portable",
        targetFamily = "generic",
        backendId = "circt-cli",
        toolchainDigest = (string?)null,
        stages = new[] { new
        {
            stage = "HardwareIrValidation",
            status = "completed",
            message = "synthetic test input, not an admitted Golden body"
        }},
        notice = "Diagnostic only, unqualified"
    }, StudioJson.Options);
    await File.WriteAllTextAsync(buildStatePath, diagnosticState);

    async Task<StudioArtifactReference> Published(
        string id, StudioArtifactKind kind, string filename)
    {
        byte[] bytes = await File.ReadAllBytesAsync(Path.Combine(snapshotFolder, filename));
        return new(id, kind, "snapshots/" + snapshotDigest + "/" + filename,
            Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes))
                .ToLowerInvariant(), bytes.LongLength);
    }
    StudioProjectManifest publishedProject = new StudioProjectManifest(
        StudioContractVersions.Project, "published-candidate", "Candidate CPU",
        [
            await Published("hwir", StudioArtifactKind.HardwareIr, "hwir-preview.json"),
            await Published("wave", StudioArtifactKind.VcdWaveform, "signals.vcd"),
            await Published("golden", StudioArtifactKind.RetireTrace, "golden.jsonl"),
            await Published("rtl-trace", StudioArtifactKind.RetireTrace, "rtl.jsonl")
        ], "hwir");
    string publishedPointer = Path.Combine(publishedRoot, "studio.project.json");
    await File.WriteAllTextAsync(publishedPointer,
        JsonSerializer.Serialize(publishedProject, StudioJson.Options));
    StudioLoadResult<StudioWorkspaceSession> actual = await new StudioWorkspaceLoader().OpenAsync(publishedPointer);
    Check(actual.Success && actual.Value is not null, "CircuitWeave immutable snapshot imported");
    Check(actual.Value!.Graph.Trust == StudioDocumentTrust.StructuralOnly,
        "import cannot promote candidate to independent proof");
    Check(actual.Value.BuildState?.BuildId == "build-123" &&
        actual.Value.BuildState.Status == "candidateOnly" &&
        actual.Value.BuildState.Stages[0].Status == "completed",
        "unreferenced compiler stage diagnostics imported without proof promotion");
    Check(actual.Value.Timeline?.Transitions.Count == 4 &&
        actual.Value.Timeline.Transitions[0].Value == "X" &&
        actual.Value.Timeline.Transitions[1].Value == "10XZ" &&
        actual.Value.Timeline.Transitions[3].Timestamp == 8,
        "actual 0/1/X/Z waveform values and timestamps preserved");
    Check(actual.Value.RetireTraces?.Count == 2 &&
        actual.Value.RetireTraces.All(t => t.Disposition == "candidateUnqualified") &&
        actual.Value.RetireTraces[0].Events[0].Pc == "0xffffffffffffffff",
        "producer's ordered ulong retire events parsed without precision loss");

    IReadOnlyList<StudioRetireEvent> goldenEvents = actual.Value.RetireTraces![0].Events;
    IReadOnlyList<StudioRetireEvent> rtlEvents = actual.Value.RetireTraces[1].Events;
    StudioTraceComparison diff = new StudioCandidateRetireDiff().Describe(goldenEvents, rtlEvents, null);
    Check(diff.Status == StudioEvidenceStatus.NotRun &&
        diff.FirstMismatchSequence == 0, "local first mismatch is diagnostic, never PASS");
    StudioTraceComparison match = new StudioCandidateRetireDiff().Describe(goldenEvents, goldenEvents, null);
    Check(match.Status == StudioEvidenceStatus.NotRun &&
        match.FirstMismatchSequence is null, "even matching retire traces are NOT VERIFIED");

    await File.WriteAllTextAsync(buildStatePath,
        diagnosticState.Replace("\"candidateOnly\"", "\"verifiedEvidence\""));
    StudioLoadResult<StudioWorkspaceSession> forgedState = await new StudioWorkspaceLoader().OpenAsync(publishedPointer);
    Check(forgedState.Success && forgedState.Value?.BuildState is null &&
        forgedState.Value?.Diagnostics.Any(d => d.Contains("Build-state unavailable",
            StringComparison.Ordinal)) == true, "forged diagnostic status never accepted as attestation");
    await File.WriteAllTextAsync(buildStatePath, diagnosticState);
    await File.WriteAllBytesAsync(buildStatePath, new byte[256 * 1024 + 1]);
    StudioLoadResult<StudioWorkspaceSession> oversizedBuildState = await new StudioWorkspaceLoader().OpenAsync(publishedPointer);
    Check(oversizedBuildState.Success && oversizedBuildState.Value?.BuildState is null &&
        oversizedBuildState.Value?.Diagnostics.Any(d => d.Contains("Build-state unavailable",
            StringComparison.Ordinal)) == true, "oversized unindexed build-state stays optional and bounded");
    await File.WriteAllTextAsync(buildStatePath, diagnosticState);

    await File.AppendAllTextAsync(Path.Combine(snapshotFolder, "rtl.jsonl"), "//tampered");
    StudioLoadResult<StudioWorkspaceSession> corruptedTrace = await new StudioWorkspaceLoader().OpenAsync(publishedPointer);
    Check(!corruptedTrace.Success &&
        (corruptedTrace.Error?.Contains("SHA-256", StringComparison.Ordinal) == true ||
         corruptedTrace.Error?.Contains("byte length differs", StringComparison.OrdinalIgnoreCase) == true),
        "referenced trace SHA-256 mismatch fails closed");
    await File.WriteAllTextAsync(Path.Combine(snapshotFolder, "rtl.jsonl"), rtlJsonl);

    string badVcd = Path.Combine(root, "bad-signals.vcd");
    await File.WriteAllTextAsync(badVcd, valueVcd.Replace("#8", "#3"));
    StudioLoadResult<StudioVcdTimeline> badTimes = await new VcdTimelineReader().ReadAsync(badVcd);
    Check(!badTimes.Success, "non-monotonic VCD time refused");
    await File.WriteAllTextAsync(badVcd, valueVcd.Replace("b10xz #", "b10102 #"));
    StudioLoadResult<StudioVcdTimeline> badBits = await new VcdTimelineReader().ReadAsync(badVcd);
    Check(!badBits.Success, "unsupported VCD 5-state bit pattern refused");

    string badTrace = Path.Combine(root, "bad-retire.jsonl");
    await File.WriteAllTextAsync(badTrace, goldenJsonl.Replace(
        "\"candidateUnqualified\"", "\"passed\""));
    StudioLoadResult<StudioRetireTraceDocument> bogusProof = await new StudioCandidateRetireTraceReader().ReadDocumentAsync(badTrace);
    Check(!bogusProof.Success, "retire trace cannot self-assert a passing disposition");
    await File.WriteAllTextAsync(badTrace, goldenJsonl.Replace("\"sequence\":1", "\"sequence\":0"));
    StudioLoadResult<StudioRetireTraceDocument> unordered = await new StudioCandidateRetireTraceReader().ReadDocumentAsync(badTrace);
    Check(!unordered.Success, "duplicate retire sequence refused");

    StudioProjectManifest noDigestProject = publishedProject with
    {
        Artifacts = publishedProject.Artifacts.Select(a =>
            a.Id == "hwir" ? a with { Sha256 = null } : a).ToArray()
    };
    await File.WriteAllTextAsync(publishedPointer,
        JsonSerializer.Serialize(noDigestProject, StudioJson.Options));
    StudioLoadResult<StudioWorkspaceSession> noHash = await new StudioWorkspaceLoader().OpenAsync(publishedPointer);
    Check(!noHash.Success, "snapshots require declared integrity hashes");

    StudioWorkspaceController controller = new StudioWorkspaceController();
    controller.OpenPreview(graph);
    controller.SelectNode("lane6");
    Check(controller.State.Selection.NodeId == "lane6", "UI-independent selection state");
    StudioPanelDescriptor rows = new HierarchyPanelPresenter().Describe(controller.State);
    Check(rows.Available && rows.Rows.Any(x => x.Contains("Lane 6", StringComparison.Ordinal)),
        "hierarchy view model");
    StudioPanelDescriptor verification = new VerificationPanelPresenter().Describe(controller.State);
    Check(!verification.Available, "no invented verification evidence");
}
finally
{
    Directory.Delete(root, recursive: true);
}

Console.WriteLine("Studio cross-platform smoke PASS. No RTL or Windows UI qualification claimed.");

sealed class CancellingReadStream : Stream
{
    private readonly MemoryStream _inner;
    private readonly CancellationTokenSource _cancellation;
    private int _reads;

    public CancellingReadStream(byte[] bytes, CancellationTokenSource cancellation)
    {
        _inner = new MemoryStream(bytes, writable: false);
        _cancellation = cancellation;
    }

    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => _inner.Length;
    public override long Position { get => _inner.Position; set => throw new NotSupportedException(); }
    public override void Flush() { }
    public override int Read(byte[] buffer, int offset, int count) => _inner.Read(buffer, offset, count);
    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (_reads++ > 0) _cancellation.Cancel();
        return _inner.ReadAsync(buffer, cancellationToken);
    }
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
