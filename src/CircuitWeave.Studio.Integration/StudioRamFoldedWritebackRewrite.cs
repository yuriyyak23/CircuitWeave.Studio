using System.Text.Json.Nodes;

namespace CircuitWeave.Studio.Integration;

/// <summary>Independently reconstructs the Core header fusion before accepting its HWIR.</summary>
internal static class StudioRamFoldedWritebackRewrite
{
    internal static bool Matches(JsonObject pending, JsonObject lowered, StudioRamWritebackPlan plan,
        StudioRamAllocation allocation, IReadOnlyList<StudioRamWritebackPhiTransfer> transfers, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        try { return Check(); }
        catch (InvalidDataException) { return false; }
        catch (InvalidOperationException) { return false; }
        catch (ArgumentException) { return false; }
        catch (FormatException) { return false; }

        bool Check()
        {
            static InvalidDataException Invalid() => new("Unsupported folded HWIR.");
            static string S(JsonObject o, string key) => o[key]?.GetValue<string>() ?? throw Invalid();
            static string Edge(int a, int b) => FormattableString.Invariant($"cw_edge_{a}_{b}");
            static string Pc(int a) => FormattableString.Invariant($"cw_pc_{a}");
            static string Phi(int a) => FormattableString.Invariant($"cw_phi_{a}");
            static JsonObject Copy(JsonObject n) => n.DeepClone().AsObject();
            if (pending["modules"] is not JsonArray { Count: 1 } modules ||
                modules[0] is not JsonObject module || module["nodes"] is not JsonArray { Count: <= 4096 } nodes ||
                lowered["modules"] is not JsonArray { Count: 1 } lowModules ||
                lowModules[0] is not JsonObject lowModule || lowModule["nodes"] is not JsonArray { Count: <= 4096 })
                return false;
            Dictionary<string, JsonObject> original = new Dictionary<string, JsonObject>(StringComparer.Ordinal);
            foreach (JsonNode? item in nodes)
            {
                token.ThrowIfCancellationRequested();
                JsonObject n = item?.AsObject() ?? throw Invalid();
                original.Add(S(n, "id"), n);
            }
            JsonObject Node(string id, string kind) => original.TryGetValue(id, out JsonObject? n) &&
                S(n, "kind") == kind ? n : throw Invalid();
            int header = plan.HeaderPhase, latch = plan.LatchPhase;
            Dictionary<(int From, int To), JsonObject> edges = new Dictionary<(int From, int To), JsonObject>();
            foreach ((string? id, JsonObject? n) in original)
            {
                token.ThrowIfCancellationRequested();
                if (!id.StartsWith("cw_edge_", StringComparison.Ordinal)) continue;
                string[] parts = id.Split('_');
                if (parts.Length != 4 || !int.TryParse(parts[2], out int a) || !int.TryParse(parts[3], out int b) ||
                    id != Edge(a, b) || S(n, "kind") != "mux" || S(n, "condition") != Pc(a) ||
                    S(Node(S(n, "whenFalse"), "const"), "bitPattern") != "0") throw Invalid();
                edges.Add((a, b), n);
            }
            if (!edges.TryGetValue((latch, header), out JsonObject? back)) return false;
            if (S(Node(S(back, "whenTrue"), "const"), "bitPattern") != "1") return false;
            Dictionary<int, StudioRamControlPhase> phases = allocation.ControlPhases.ToDictionary(phase => phase.Phase);
            if (allocation.ControlPhases.Count is < 2 or > 64 ||
                !allocation.ControlPhases.Select(p => p.Phase).SequenceEqual(
                    Enumerable.Range(1, allocation.ControlPhases.Count)) ||
                allocation.ControlPhases.Select(p => p.Block).Distinct(StringComparer.Ordinal).Count() != allocation.ControlPhases.Count)
                return false;
            Dictionary<string, int> phaseByBlock = allocation.ControlPhases.ToDictionary(p => p.Block, p => p.Phase, StringComparer.Ordinal);
            HashSet<(int From, int To)> expectedEdges = new HashSet<(int From, int To)> { (0, 1) };
            foreach (StudioRamControlPhase phase in allocation.ControlPhases)
            {
                token.ThrowIfCancellationRequested();
                if (phase.TrueTarget is not null && !phaseByBlock.ContainsKey(phase.TrueTarget) ||
                    phase.FalseTarget is not null && !phaseByBlock.ContainsKey(phase.FalseTarget)) return false;
                expectedEdges.Add((phase.Phase, phase.TrueTarget is null ? 0 : phaseByBlock[phase.TrueTarget]));
                if (phase.FalseTarget is not null) expectedEdges.Add((phase.Phase, phaseByBlock[phase.FalseTarget]));
            }
            if (!expectedEdges.SetEquals(edges.Keys) ||
                S(Node(S(edges[(0, 1)], "whenTrue"), "const"), "bitPattern") != "1") return false;
            bool IsInverse(string a, string b) => original.TryGetValue(a, out JsonObject? n) &&
                S(n, "kind") == "op" && S(n, "opcode") == "not" && n["operands"] is JsonArray { Count: 1 } args &&
                args[0]?.GetValue<string>() == b;
            foreach (StudioRamControlPhase phase in allocation.ControlPhases)
            {
                token.ThrowIfCancellationRequested();
                JsonObject trueEdge = edges[(phase.Phase, phase.TrueTarget is null ? 0 : phaseByBlock[phase.TrueTarget])];
                string trueValue = S(trueEdge, "whenTrue");
                if (phase.FalseTarget is null)
                {
                    if (S(Node(trueValue, "const"), "bitPattern") != "1") return false;
                }
                else
                {
                    JsonObject falseEdge = edges[(phase.Phase, phaseByBlock[phase.FalseTarget])];
                    if (!IsInverse(S(falseEdge, "whenTrue"), trueValue)) return false;
                }
            }
            if (!phases.TryGetValue(header, out StudioRamControlPhase? headerPhase) ||
                headerPhase.TrueTarget is not { } yesBlock || headerPhase.FalseTarget is not { } noBlock ||
                !phases.TryGetValue(latch, out StudioRamControlPhase? latchPhase) ||
                latchPhase.TrueTarget != headerPhase.Block || latchPhase.FalseTarget is not null)
                return false;
            int yes = phaseByBlock[yesBlock], no = phaseByBlock[noBlock];
            StudioRamControlPhase[] preheaders = allocation.ControlPhases.Where(p => p.Phase != latch &&
                (p.TrueTarget == headerPhase.Block || p.FalseTarget == headerPhase.Block)).ToArray();
            if (preheaders.Length != 1) return false;
            int preheader = preheaders[0].Phase;
            if (preheader >= header) return false;
            string predicate = S(edges[(header, yes)], "whenTrue");
            Dictionary<int, HashSet<int>> incoming = edges.Keys.GroupBy(e => e.To).ToDictionary(g => g.Key, g => g.Select(e => e.From).ToHashSet());
            if (!incoming.TryGetValue(header, out HashSet<int>? headerIncoming) || headerIncoming.Count != 2 ||
                !headerIncoming.SetEquals(new[] { preheader, latch }) || new[] { header, latch, yes, no, preheader }.Distinct().Count() != 5 ||
                edges.ContainsKey((latch, yes)) || edges.ContainsKey((latch, no))) return false;
            string PhiInput(int ordinal, int target, int from)
            {
                if (ordinal < 0 || !incoming.TryGetValue(target, out HashSet<int>? predecessors) || !predecessors.Contains(from))
                    throw Invalid();
                string id = Phi(ordinal);
                JsonObject reg = Node(id, "register");
                HashSet<string> required = predecessors.Select(p => Edge(p, target)).ToHashSet(StringComparer.Ordinal);
                string cursor = S(reg, "nextValue");
                string? selected = null;
                while (cursor != id)
                {
                    token.ThrowIfCancellationRequested();
                    JsonObject mux = Node(cursor, "mux");
                    string condition = S(mux, "condition");
                    if (!JsonNode.DeepEquals(mux["resultType"], reg["type"]) || !required.Remove(condition)) throw Invalid();
                    if (condition == Edge(from, target)) selected = S(mux, "whenTrue");
                    cursor = S(mux, "whenFalse");
                }
                return required.Count == 0 && selected is not null ? selected : throw Invalid();
            }
            Dictionary<string, string> substitutions = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (StudioRamWritebackPhiTransfer? t in transfers.Where(t => t.ConsumerPhase == header && t.ProducerPhase == latch))
            {
                token.ThrowIfCancellationRequested();
                int ordinal = t.ArgumentOrdinal;
                substitutions.Add(Phi(ordinal), PhiInput(ordinal, header, latch));
            }
            HashSet<int> headerOrdinals = transfers.Where(t => t.ConsumerPhase == header).Select(t => t.ArgumentOrdinal).ToHashSet();
            if (headerOrdinals.Count != substitutions.Count) return false;
            const string pulse = "cw_wb_header_capture_pulse";
            if (original.ContainsKey(pulse)) return false;
            string oldEdge = Edge(latch, header);
            string Rename(string id) => id == oldEdge ? pulse : id;
            SortedDictionary<string, JsonObject> result = new SortedDictionary<string, JsonObject>(StringComparer.Ordinal);
            void Add(JsonObject n) => result.Add(S(n, "id"), n);
            void Rewrite(JsonObject n, string key) => n[key] = Rename(S(n, key));
            foreach (JsonObject n in original.Values)
            {
                token.ThrowIfCancellationRequested();
                JsonObject copy = Copy(n);
                switch (S(copy, "kind"))
                {
                    case "mux":
                        Rewrite(copy, "id"); Rewrite(copy, "condition"); Rewrite(copy, "whenTrue"); Rewrite(copy, "whenFalse");
                        break;
                    case "op":
                        JsonArray operands = copy["operands"]!.AsArray();
                        for (int i = 0; i < operands.Count; ++i) operands[i] = Rename(operands[i]!.GetValue<string>());
                        break;
                    case "register": Rewrite(copy, "nextValue"); break;
                    case "romRead": Rewrite(copy, "address"); break;
                    case "drive" when S(copy, "value") != oldEdge:
                    case "const": break;
                    default: return false;
                }
                Add(copy);
            }
            int sequence = 0;
            string Fresh()
            {
                if (++sequence > 4096) throw Invalid();
                string id = FormattableString.Invariant($"cw_wb_fused_{sequence}");
                return original.ContainsKey(id) ? throw Invalid() : id;
            }
            Dictionary<string, string> memo = new Dictionary<string, string>(StringComparer.Ordinal);
            HashSet<string> active = new HashSet<string>(StringComparer.Ordinal);
            HashSet<string> sharedNodes = new HashSet<string>(StringComparer.Ordinal);
            foreach (StudioRamSharedUnit unit in allocation.Units)
            {
                token.ThrowIfCancellationRequested();
                sharedNodes.Add(unit.Id);
                foreach (StudioRamUnitUse use in unit.Uses)
                {
                    if (use.LeftMux is { } left) sharedNodes.Add(left);
                    if (use.RightMux is { } right) sharedNodes.Add(right);
                }
            }
            string Translate(string id, int depth = 0)
            {
                token.ThrowIfCancellationRequested();
                if (depth > 256) throw Invalid();
                if (substitutions.TryGetValue(id, out string? value)) return Rename(value);
                if (sharedNodes.Contains(id)) throw Invalid();
                if (memo.TryGetValue(id, out value)) return value;
                if (!active.Add(id) || !original.TryGetValue(id, out JsonObject? n)) throw Invalid();
                string translated;
                switch (S(n, "kind"))
                {
                    case "const": translated = id; break;
                    case "op" when S(n, "faults") == "None":
                        string[] operands = n["operands"]!.AsArray().Select(v => Translate(v!.GetValue<string>(), depth + 1)).ToArray();
                        translated = Fresh();
                        JsonObject op = Copy(n); op["id"] = translated; op["operands"] = new JsonArray(operands.Select(v => (JsonNode?)JsonValue.Create(v)).ToArray());
                        Add(op);
                        break;
                    case "mux":
                        string condition = Translate(S(n, "condition"), depth + 1);
                        string whenTrue = Translate(S(n, "whenTrue"), depth + 1);
                        string whenFalse = Translate(S(n, "whenFalse"), depth + 1);
                        translated = Fresh();
                        JsonObject mux = Copy(n); mux["id"] = translated; mux["condition"] = condition;
                        mux["whenTrue"] = whenTrue; mux["whenFalse"] = whenFalse; Add(mux);
                        break;
                    default: throw Invalid();
                }
                active.Remove(id); memo.Add(id, translated); return translated;
            }
            JsonNode bit = Node(Pc(latch), "register")["type"] ?? throw Invalid();
            JsonObject Mux(string id, string condition, string yesValue, string noValue, JsonNode type) => new()
            {
                ["kind"] = "mux", ["id"] = id, ["condition"] = condition, ["whenTrue"] = yesValue,
                ["whenFalse"] = noValue, ["resultType"] = type.DeepClone(), ["origin"] = null
            };
            JsonObject Op(string id, string opcode, string a, string? b = null)
            {
                JsonArray operands = new JsonArray(JsonValue.Create(a));
                if (b is not null) operands.Add(b);
                return new JsonObject
                {
                    ["kind"] = "op", ["id"] = id, ["opcode"] = opcode, ["operands"] = operands,
                    ["resultType"] = bit.DeepClone(), ["overflow"] = "Wrap", ["faults"] = "None", ["origin"] = null
                };
            }
            string test = Translate(predicate);
            string notTest = Fresh();
            Add(Op(notTest, "not", test));
            Add(Mux(Edge(latch, yes), Pc(latch), test, S(back, "whenFalse"), bit));
            Add(Mux(Edge(latch, no), Pc(latch), notTest, S(back, "whenFalse"), bit));
            foreach (StudioRamWritebackPhiTransfer? t in transfers.Where(t => t.ProducerPhase == header && (t.ConsumerPhase == yes || t.ConsumerPhase == no)))
            {
                token.ThrowIfCancellationRequested();
                int ordinal = t.ArgumentOrdinal;
                string id = Phi(ordinal);
                JsonObject reg = Node(id, "register");
                string translated = Translate(PhiInput(ordinal, t.ConsumerPhase, header));
                string mux = Fresh();
                Add(Mux(mux, Edge(latch, t.ConsumerPhase), translated, Rename(S(reg, "nextValue")), reg["type"]!));
                result[id]["nextValue"] = mux;
            }
            foreach (int target in new[] { header, yes, no })
            {
                token.ThrowIfCancellationRequested();
                List<string> edgeIds = original.Keys.Where(id => id.StartsWith("cw_edge_", StringComparison.Ordinal) &&
                    id != oldEdge && id.EndsWith(FormattableString.Invariant($"_{target}"), StringComparison.Ordinal))
                    .Order(StringComparer.Ordinal).ToList();
                if (target != header) edgeIds.Add(Edge(latch, target));
                if (edgeIds.Count == 0) return false;
                _ = Node(Pc(target), "register");
                string next = edgeIds[0];
                foreach (string edge in edgeIds.Skip(1))
                {
                    string join = Fresh(); Add(Op(join, "or", next, edge)); next = join;
                }
                result[Pc(target)]["nextValue"] = next;
            }
            JsonObject expected = pending.DeepClone().AsObject();
            expected["modules"]![0]!["nodes"] = new JsonArray(result.Values.ToArray());
            expected["evidence"] = new JsonArray();
            return JsonNode.DeepEquals(expected, lowered);
        }
    }
}

