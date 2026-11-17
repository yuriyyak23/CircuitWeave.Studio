using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Model;

/// <summary>Illustrative lane hierarchy only: NO Golden extraction or verified RTL.</summary>
public static class HybridCpuDemoSnapshot
{
    public static StudioGraphSnapshot Create()
    {
        List<StudioGraphNode> nodes = new List<StudioGraphNode>
        {
            new("hybridcpu", "HybridCPU-v2 (concept)", StudioGraphNodeKind.Module),
            new("execution", "Execution lanes", StudioGraphNodeKind.Module, "hybridcpu"),
            new("scheduler", "MicroOpScheduler", StudioGraphNodeKind.Instance, "hybridcpu"),
            new("srf", "StreamRegisterFile", StudioGraphNodeKind.Memory, "hybridcpu"),
            new("smt", "4 SMT contexts", StudioGraphNodeKind.Register, "hybridcpu")
        };
        List<StudioGraphEdge> edges = new List<StudioGraphEdge>();
        void Link(string id, string from, string to) =>
            edges.Add(new StudioGraphEdge(id, from, to, StudioGraphEdgeKind.Instantiates));
        Link("top-exec", "hybridcpu", "execution");
        Link("top-scheduler", "hybridcpu", "scheduler");
        Link("top-srf", "hybridcpu", "srf");
        Link("top-smt", "hybridcpu", "smt");

        for (int lane = 0; lane < 8; lane++)
        {
            string kind = lane switch
            {
                <= 3 => "ALU",
                <= 5 => "LSU",
                6 => "DMA/MatrixTile (HardPinned)",
                _ => "Branch/System"
            };
            string id = $"lane{lane}";
            nodes.Add(new(id, $"Lane {lane} — {kind}", StudioGraphNodeKind.Instance, "execution"));
            Link("exec-" + id, "execution", id);
        }

        return new StudioGraphSnapshot(
            StudioContractVersions.Graph, "hybridcpu-demo", "hybridcpu",
            "HybridCPU-v2 conceptual composition",
            nodes, edges, null, StudioDocumentTrust.Untrusted,
            "Illustrative topology, not extracted from Golden ISE; not synthesizable or verified.");
    }
}
