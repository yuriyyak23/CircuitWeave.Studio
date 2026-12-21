using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;

internal static class HierarchyIdentitySmoke
{
    public static void Run(Action<bool, string> check)
    {
        // Synthetic HWIR declarations and their matching Graph v2 projection.
        using var hwir = JsonDocument.Parse("""
            {"topModule":"top","modules":[
              {"id":"top","name":"Top","nodes":[],"ports":[
                {"name":"a","direction":"Input","kind":"Data","type":{"width":8,"signedness":"Unsigned","fourState":false}},
                {"name":"b","direction":"Input","kind":"Data","type":{"width":8,"signedness":"Unsigned","fourState":false}}],
               "instances":[{"id":"u0","moduleReference":"leaf","portConnections":{"x":"a"}},
                            {"id":"u1","moduleReference":"leaf","portConnections":{"x":"b"}}]},
              {"id":"leaf","name":"Leaf","nodes":[],"instances":[],"ports":[
                {"name":"x","direction":"Input","kind":"Data","type":{"width":8,"signedness":"Unsigned","fourState":false}}]}]}
            """);

        static string PathId(params string[] segments) =>
            "instance-path:" + Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(segments)));
        string topPath = PathId("top");
        string leftPath = PathId("top", "u0");
        string rightPath = PathId("top", "u1");
        var target = new Dictionary<string, string> { ["targetModule"] = "leaf", ["targetStatus"] = "present" };
        var instances = new StudioHierarchyInstance[]
        {
            new(topPath, null, "top", null, null), new(leftPath, topPath, "leaf", "u0", null),
            new(rightPath, topPath, "leaf", "u1", null)
        };
        var ports = new StudioHierarchyPortBinding[]
        {
            new(topPath, leftPath, "x", "port:top:a", "Bound", "Input", 8, "Unsigned", false, "Data"),
            new(topPath, rightPath, "x", "port:top:b", "Bound", "Input", 8, "Unsigned", false, "Data")
        };
        var hierarchy = new StudioHierarchy("StructuralOnly", topPath,
            instances.OrderBy(i => i.InstancePathId, StringComparer.Ordinal).ToArray(),
            ports.OrderBy(p => p.InstancePathId, StringComparer.Ordinal).ToArray(), []);
        var graph = new StudioGraphSnapshot(StudioContractVersions.GraphV2, "hierarchy-fixture", "module:top", "Hierarchy",
            [new("module:top", "Top", StudioGraphNodeKind.Module), new("module:leaf", "Leaf", StudioGraphNodeKind.Module),
             new("port:top:a", "a", StudioGraphNodeKind.InputPort, "top", "8"),
             new("port:top:b", "b", StudioGraphNodeKind.InputPort, "top", "8"),
             new("port:leaf:x", "x", StudioGraphNodeKind.InputPort, "leaf", "8"),
             new("instance:top:u0", "u0", StudioGraphNodeKind.Instance, "top", Properties: target),
             new("instance:top:u1", "u1", StudioGraphNodeKind.Instance, "top", Properties: target)],
            [new("owns:port:top:a", "module:top", "port:top:a", StudioGraphEdgeKind.Data),
             new("owns:port:top:b", "module:top", "port:top:b", StudioGraphEdgeKind.Data),
             new("owns:port:leaf:x", "module:leaf", "port:leaf:x", StudioGraphEdgeKind.Data),
             new("owns:instance:top:u0", "module:top", "instance:top:u0", StudioGraphEdgeKind.Instantiates),
             new("owns:instance:top:u1", "module:top", "instance:top:u1", StudioGraphEdgeKind.Instantiates),
             new("target:instance:top:u0", "instance:top:u0", "module:leaf", StudioGraphEdgeKind.Instantiates),
             new("target:instance:top:u1", "instance:top:u1", "module:leaf", StudioGraphEdgeKind.Instantiates),
             new("pin:top:u0:x", "port:top:a", "instance:top:u0", StudioGraphEdgeKind.Data, "x"),
             new("pin:top:u1:x", "port:top:b", "instance:top:u1", StudioGraphEdgeKind.Data, "x")],
            Trust: StudioDocumentTrust.StructuralOnly) { Hierarchy = hierarchy };

        var facts = StudioHierarchyValidator.Validate(graph, hwir.RootElement, CancellationToken.None);
        check(facts.Count == 0, "matching HWIR hierarchy does not add undeclared clock and reset facts");
        foreach (string matchedKind in new[] { "Clock", "Reset" })
        {
            using var matched = JsonDocument.Parse(Kinded(matchedKind, matchedKind));
            var matchedGraph = graph with { Hierarchy = hierarchy with
            {
                PortBindings = hierarchy.PortBindings.Select(p => p with { SignalKind = matchedKind }).ToArray()
            } };
            check(StudioHierarchyValidator.Validate(matchedGraph, matched.RootElement, CancellationToken.None).Count > 0,
                "matching " + matchedKind + " parent and child ports are accepted");
        }
        foreach (string parentKind in new[] { "Clock", "Reset" })
        foreach (string childKind in new[] { "Data", "Channel", "Memory" })
        {
            using var mismatch = JsonDocument.Parse(Kinded(parentKind, childKind));
            var mismatchGraph = graph with { Hierarchy = hierarchy with
            {
                PortBindings = hierarchy.PortBindings.Select(p => p with { SignalKind = childKind }).ToArray()
            } };
            bool refused = false;
            try { _ = StudioHierarchyValidator.Validate(mismatchGraph, mismatch.RootElement, CancellationToken.None); }
            catch (InvalidDataException) { refused = true; }
            check(refused, parentKind + " parent cannot connect to same-width " + childKind + " child");
        }
        using (var inout = JsonDocument.Parse(Kinded("Data", "Data", "InOut")))
        {
            bool refused = false;
            try { _ = StudioHierarchyValidator.Validate(graph, inout.RootElement, CancellationToken.None); }
            catch (InvalidDataException) { refused = true; }
            check(refused, "GraphV2 refuses root InOut port");
        }
        Refuse(graph with { TopModuleId = "module:leaf" }, "hierarchy must name the HWIR top module");
        Refuse(graph with { Hierarchy = hierarchy with { TopInstancePathId = leftPath } }, "child occurrence cannot replace root occurrence");
        RefusePort(ports[0] with { ParentSignalId = "port:top:b" }, "same-type port from another occurrence connection is refused");
        RefusePort(ports[0] with { PortId = "y" }, "undeclared child port is refused");
        foreach (string mutation in new[] { "output-parent", "wrong-width", "wrong-signedness", "internal-net" })
        {
            JsonNode changed = JsonNode.Parse(hwir.RootElement.GetRawText())!;
            JsonNode parent = changed["modules"]![0]!["ports"]![0]!;
            switch (mutation)
            {
                case "output-parent": parent["direction"] = "Output"; break;
                case "wrong-width": changed["modules"]![1]!["ports"]![0]!["type"]!["width"] = 16; break;
                case "wrong-signedness": changed["modules"]![1]!["ports"]![0]!["type"]!["signedness"] = "Signed"; break;
                case "internal-net": changed["modules"]![0]!["ports"]!.AsArray().RemoveAt(0); break;
            }
            using var invalid = JsonDocument.Parse(changed.ToJsonString());
            bool refused = false;
            try { _ = StudioHierarchyValidator.Validate(graph, invalid.RootElement, CancellationToken.None); }
            catch (InvalidDataException) { refused = true; }
            check(refused, mutation + " hierarchy binding refused");
        }

        void RefusePort(StudioHierarchyPortBinding changed, string message) => Refuse(graph with
        {
            Hierarchy = hierarchy with { PortBindings = hierarchy.PortBindings.Select(p => p.InstancePathId == leftPath ? changed : p).ToArray() }
        }, message);

        void Refuse(StudioGraphSnapshot candidate, string message)
        {
            bool refused = false;
            try { _ = StudioHierarchyValidator.Validate(candidate, hwir.RootElement, CancellationToken.None); }
            catch (InvalidDataException) { refused = true; }
            check(refused, message);
        }

        static byte[] Kinded(string parentKind, string childKind, string? direction = null)
        {
            JsonNode root = JsonNode.Parse("""
                {"topModule":"top","modules":[
                  {"id":"top","name":"Top","nodes":[],"ports":[
                    {"name":"a","direction":"Input","kind":"Data","type":{"width":8,"signedness":"Unsigned","fourState":false}},
                    {"name":"b","direction":"Input","kind":"Data","type":{"width":8,"signedness":"Unsigned","fourState":false}}],
                   "instances":[{"id":"u0","moduleReference":"leaf","portConnections":{"x":"a"}},
                                {"id":"u1","moduleReference":"leaf","portConnections":{"x":"b"}}]},
                  {"id":"leaf","name":"Leaf","nodes":[],"instances":[],"ports":[
                    {"name":"x","direction":"Input","kind":"Data","type":{"width":8,"signedness":"Unsigned","fourState":false}}]}]}
                """)!;
            var topPorts = root["modules"]![0]!["ports"]!.AsArray();
            var leafPort = root["modules"]![1]!["ports"]![0]!;
            topPorts[0]!["kind"] = parentKind;
            topPorts[1]!["kind"] = parentKind;
            leafPort["kind"] = childKind;
            if (direction is not null) topPorts[0]!["direction"] = direction;
            return JsonSerializer.SerializeToUtf8Bytes(root);
        }
    }
}
