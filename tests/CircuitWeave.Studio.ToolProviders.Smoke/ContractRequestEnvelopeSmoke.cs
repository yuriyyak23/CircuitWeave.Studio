using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.ToolProviders.External;

// Wire fixtures only; not Roslyn compilation, source admission or execution.
internal static class ContractRequestEnvelopeSmoke
{
    private static string Pin(char c) => new(c, 64);
    private static byte[] Bytes(JsonNode value) => Encoding.UTF8.GetBytes(value.ToJsonString());
    private static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static JsonObject Source()
    {
        byte[] raw = Encoding.UTF8.GetBytes("synthetic source bytes");
        return new() { ["path"] = "Source.cs", ["sha256"] = Sha(raw), ["base64"] = Convert.ToBase64String(raw) };
    }
    private static JsonObject CompanionRoot(string id, string member, string module, string semantic) => new()
    {
        ["rootId"] = id, ["assemblyName"] = "A", ["sourcePath"] = "Source.cs", ["sourceSha256"] = Source()["sha256"]!.GetValue<string>(),
        ["declarationStart"] = 0, ["declarationLength"] = 4, ["metadataType"] = "A.T", ["member"] = member,
        ["memberKind"] = "method", ["genericArity"] = 0, ["parameterTypes"] = new JsonArray(JsonValue.Create("System.Int32")),
        ["returnType"] = "System.Int32", ["moduleName"] = module, ["semanticId"] = semantic,
        ["resultWidth"] = 32, ["signedness"] = "signed", ["overflow"] = "wrap", ["latencyCycles"] = 0, ["initiationInterval"] = 1
    };
    private static JsonObject Companion() => new()
    {
        ["schemaVersion"] = "circuitweave.csharp-hls-companions/v1", ["profileId"] = "hwp-scalar-v1",
        ["snapshotSha256"] = Pin('a'), ["roots"] = new JsonArray(
            CompanionRoot("r1", "Next", "Next", "next"), CompanionRoot("r2", "Other", "Other", "other"))
    };
    private static JsonObject Request(byte[] payload, bool packed = false) => new()
    {
        ["schemaVersion"] = "circuitweave.csharp-hls-request/v17",
        ["profileId"] = packed ? "hwp-packed-transition-v1" : "hwp-scalar-v1",
        ["snapshot"] = new JsonObject { ["assemblyName"] = "A", ["sources"] = new JsonArray(Source()), ["projectReferences"] = new JsonArray() },
        ["root"] = new JsonObject { ["metadataType"] = "A.T", ["member"] = packed ? "Step" : "Next",
            ["parameterTypes"] = new JsonArray(JsonValue.Create(packed ? "A.State" : "System.Int32")),
            ["returnType"] = packed ? "System.Void" : "System.Int32", ["genericArity"] = 0 },
        ["intent"] = new JsonObject { ["moduleName"] = packed ? "Step" : "Next", ["semanticId"] = packed ? "step" : "next",
            ["resultWidth"] = 32, ["signedness"] = packed ? "unsigned" : "signed", ["overflow"] = "wrap",
            ["latencyCycles"] = packed ? 1 : 0, ["initiationInterval"] = 1 },
        ["companion"] = new JsonObject { ["sha256"] = Sha(payload), ["base64"] = Convert.ToBase64String(payload) }
    };
    private static JsonObject Clocked() => new()
    {
        ["moduleName"] = "Clocked", ["semanticId"] = "clocked", ["clockPort"] = "clk", ["resetPort"] = "rst",
        ["resetBits"] = new string('0', 32), ["enablePort"] = "en", ["results"] = new JsonArray(
            new JsonObject { ["rootId"] = "r1", ["stateParameter"] = "s1", ["outputPort"] = "q1" },
            new JsonObject { ["rootId"] = "r2", ["stateParameter"] = "s2", ["outputPort"] = "q2" })
    };
    private static JsonObject Packed() => new()
    {
        ["schema"] = "circuitweave.packed-transition/v1", ["moduleName"] = "Step", ["semanticId"] = "step",
        ["clockPort"] = "clk", ["resetPort"] = "rst", ["resetBits"] = new string('0', 16), ["enablePort"] = "en",
        ["selection"] = new JsonObject { ["assemblyName"] = "A", ["sourcePath"] = "Source.cs",
            ["sourceSha256"] = Source()["sha256"]!.GetValue<string>(), ["methodDocumentationId"] = "M:A.T.Step(A.State@)",
            ["stateOrdinal"] = 0, ["stateRefKind"] = "Ref", ["packedWidth"] = 32, ["fields"] = new JsonArray(
                new JsonObject { ["fieldName"] = "Low", ["leastSignificantBit"] = 0, ["width"] = 16 },
                new JsonObject { ["fieldName"] = "High", ["leastSignificantBit"] = 16, ["width"] = 16 }) },
        ["outputPorts"] = new JsonObject { ["Low"] = "lo", ["High"] = "hi" }
    };
    private static byte[] Wrap(byte[] inner, byte[] contract, string? pin = null) =>
        Encoding.UTF8.GetBytes("{\"schemaVersion\":\"circuitweave.csharp-hls-transition-request/v1\",\"transition\":" +
            Encoding.UTF8.GetString(contract) + ",\"requestSha256\":\"" + (pin ?? Sha(inner)) + "\",\"request\":" +
            Encoding.UTF8.GetString(inner) + "}");
    private static StudioCSharpHlsRequestEnvelopeExpectedV1 Expected(byte[] request, byte[] companion, StudioCSharpHlsCaptureRequestForm form) =>
        new(form, Sha(request), Sha(companion), form == StudioCSharpHlsCaptureRequestForm.DirectPacked ? null : Pin('a'));

    public static void Run()
    {
        byte[] payload = Bytes(Companion()), inner = Bytes(Request(payload));
        byte[] clock = Bytes(Clocked()), outer = Wrap(inner, clock);
        var scalar = CSharpHlsRequestEnvelopeReader.Read(inner, Expected(inner, payload, StudioCSharpHlsCaptureRequestForm.Scalar));
        Check(scalar.SelectedRootId == "r1" && scalar.Transition is null && scalar.ScalarRequestSha256 is null &&
            scalar.CompanionProjection == StudioCSharpHlsCompanionProjection.CanonicalJsonSelectorMatched && !scalar.CanAuthorizeExecution, "scalar selector");
        var explicitExpected = Expected(outer, payload, StudioCSharpHlsCaptureRequestForm.ExplicitTransition);
        var wrapped = CSharpHlsRequestEnvelopeReader.Read(outer, explicitExpected);
        Check(wrapped.RequestSha256 == Sha(outer) && wrapped.ScalarRequestSha256 == Sha(inner) &&
            wrapped.ProfileId == "hwp-clocked-sync-enable-v1" && wrapped.Transition?.Equations.Count == 2 &&
            wrapped.Transition.Equations[1].RootId == "r2" && !wrapped.CanAuthorizeExecution, "outer and inner identities");
        Refuse(outer, explicitExpected with { RequestSha256 = Pin('f') });
        Refuse(outer, explicitExpected with { CompanionSha256 = Pin('f') });
        Refuse(outer, explicitExpected with { CoreSnapshotSha256 = Pin('f') });
        Refuse(outer, explicitExpected with { Form = StudioCSharpHlsCaptureRequestForm.Scalar });
        byte[] wrongPin = Wrap(inner, clock, Pin('f'));
        Refuse(wrongPin, Expected(wrongPin, payload, StudioCSharpHlsCaptureRequestForm.ExplicitTransition));
        byte[] paddedInner = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(inner).Insert(1, " "));
        byte[] paddedOuter = Wrap(paddedInner, clock);
        Check(CSharpHlsRequestEnvelopeReader.Read(paddedOuter, Expected(paddedOuter, payload, StudioCSharpHlsCaptureRequestForm.ExplicitTransition))
            .ScalarRequestSha256 == Sha(paddedInner), "exact raw inner whitespace preserved");
        Refuse(Wrap(paddedInner, clock, Sha(inner)), Expected(Wrap(paddedInner, clock, Sha(inner)), payload, StudioCSharpHlsCaptureRequestForm.ExplicitTransition));
        var wrongContract = Clocked(); wrongContract["results"]![0]!["rootId"] = "r2";
        foreach (Action<JsonObject> mutate in new Action<JsonObject>[]
        {
            x => x["results"]![0]!["rootId"] = "missing",
            x => x["results"]![1]!["rootId"] = "r1",
            x => x["results"]![1]!["outputPort"] = "clk",
            x => x["resetBits"] = "010",
            x => x["extra"] = true
        })
        {
            var changed = Clocked(); mutate(changed);
            byte[] candidate = Wrap(inner, Bytes(changed));
            Refuse(candidate, Expected(candidate, payload, StudioCSharpHlsCaptureRequestForm.ExplicitTransition));
        }
        byte[] wrongFirst = Wrap(inner, Bytes(wrongContract));
        Refuse(wrongFirst, Expected(wrongFirst, payload, StudioCSharpHlsCaptureRequestForm.ExplicitTransition));
        byte[] noncanonical = Wrap(inner, Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(clock).Insert(1, " ")));
        Refuse(noncanonical, Expected(noncanonical, payload, StudioCSharpHlsCaptureRequestForm.ExplicitTransition));
        byte[] extraOuter = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(outer)[..^1] + ",\"extra\":true}");
        Refuse(extraOuter, Expected(extraOuter, payload, StudioCSharpHlsCaptureRequestForm.ExplicitTransition));

        byte[] opaque = Encoding.UTF8.GetBytes("// opaque source companion; not verified");
        byte[] opaqueInner = Bytes(Request(opaque)), opaqueOuter = Wrap(opaqueInner, clock);
        var opaqueResult = CSharpHlsRequestEnvelopeReader.Read(opaqueOuter, Expected(opaqueOuter, opaque, StudioCSharpHlsCaptureRequestForm.ExplicitTransition));
        Check(opaqueResult.CompanionProjection == StudioCSharpHlsCompanionProjection.OpaqueCompanionBytesOnly &&
            opaqueResult.SelectedRootId is null && !opaqueResult.CanAuthorizeExecution, "opaque companion is never promoted");

        byte[] packed = Bytes(Packed()), direct = Bytes(Request(packed, true));
        var packedExpected = Expected(direct, packed, StudioCSharpHlsCaptureRequestForm.DirectPacked);
        var packedResult = CSharpHlsRequestEnvelopeReader.Read(direct, packedExpected);
        Check(packedResult.CompanionProjection == StudioCSharpHlsCompanionProjection.PackedSelectorMatched &&
            packedResult.ScalarRequestSha256 is null && packedResult.Transition?.PackedMethodDocumentationId == "M:A.T.Step(A.State@)" &&
            packedResult.Transition.PackedStateOrdinal == 0 && packedResult.Transition.PackedFields.Count == 2 &&
            !packedResult.CanAuthorizeExecution, "direct packed exact ref selector and fields");
        JsonObject explicitNullV1 = Packed();
        explicitNullV1["registerControls"] = null;
        byte[] explicitNullPayload = Bytes(explicitNullV1);
        byte[] explicitNullRequest = Bytes(Request(explicitNullPayload, true));
        var explicitNullProjection = CSharpHlsRequestEnvelopeReader.Read(explicitNullRequest,
            Expected(explicitNullRequest, explicitNullPayload, StudioCSharpHlsCaptureRequestForm.DirectPacked));
        Check(explicitNullProjection.Transition?.PackedSchema == "circuitweave.packed-transition/v1" &&
            explicitNullProjection.Transition.PackedFields.Count == 2, "v1 explicit null registerControls");
        void RefuseV1PackedMutation(Action<JsonObject> mutate)
        {
            JsonObject invalid = Packed();
            mutate(invalid);
            byte[] bad = Bytes(invalid), badRequest = Bytes(Request(bad, true));
            Refuse(badRequest, Expected(badRequest, bad, StudioCSharpHlsCaptureRequestForm.DirectPacked));
        }
        RefuseV1PackedMutation(x => x.Remove("resetBits"));
        RefuseV1PackedMutation(x => x["resetBits"] = null);
        RefuseV1PackedMutation(x => x["resetBits"] = "0");
        foreach (string version in new[] { "v2", "v3" })
        {
            JsonObject descriptor = Packed();
            descriptor["schema"] = "circuitweave.packed-transition/" + version;
            descriptor["resetBits"] = null;
            descriptor["registerControls"] = new JsonObject
            {
                ["Low"] = new JsonObject { ["resetBits"] = new string('0', 16), ["enablePort"] = null },
                ["High"] = new JsonObject { ["resetBits"] = new string('1', 16), ["enablePort"] = "en_high" }
            };
            JsonObject request = Request(Bytes(descriptor), true);
            if (version == "v3")
            {
                descriptor["selection"]!["stateRefKind"] = "None";
                descriptor["selection"]!["receiverDomain"] = "NonNullSelectedPaths";
                descriptor["selection"]!["methodDocumentationId"] = "M:A.T.Step(A.State)";
                request = Request(Bytes(descriptor), true);
            }
            byte[] companion = Bytes(descriptor), candidate = Bytes(request);
            var projection = CSharpHlsRequestEnvelopeReader.Read(candidate,
                Expected(candidate, companion, StudioCSharpHlsCaptureRequestForm.DirectPacked));
            Check(projection.Transition?.PackedSchema == "circuitweave.packed-transition/" + version &&
                projection.Transition.PackedFields[1].ResetBits == new string('1', 16), "per-register reset");
            void RefusePackedMutation(Action<JsonObject> mutate)
            {
                JsonObject invalid = (JsonObject)descriptor.DeepClone();
                mutate(invalid);
                byte[] bad = Bytes(invalid), badRequest = Bytes(Request(bad, true));
                Refuse(badRequest, Expected(badRequest, bad, StudioCSharpHlsCaptureRequestForm.DirectPacked));
            }
            RefusePackedMutation(x => x.Remove("resetBits"));

            RefusePackedMutation(x => x["resetBits"] = new string('0', 32));
            if (version is "v2" or "v3")
            {
                RefusePackedMutation(x => x.Remove("registerControls"));
                RefusePackedMutation(x => x["registerControls"] = null);
                RefusePackedMutation(x => x["registerControls"]!["Low"]!["resetBits"] = "0");
            }
        }
        foreach (Action<JsonObject> mutate in new Action<JsonObject>[]
        {
            x => x["schema"] = "circuitweave.packed-transition/v2",
            x => x["selection"]!["methodDocumentationId"] = "M:A.T.Step(A.State)",
            x => x["selection"]!["stateOrdinal"] = 1,
            x => x["selection"]!["stateRefKind"] = "In",
            x => x["selection"]!["stateRefKind"] = 1,
            x => x["selection"]!["sourceSha256"] = Pin('e'),
            x => x["selection"]!["fields"]![1]!["leastSignificantBit"] = 8,
            x => x["selection"]!["fields"]![1]!["width"] = 8,
            x => x["outputPorts"]!["High"] = "clk",
            x => x["selection"]!["extra"] = true
        })
        {
            var changed = Packed(); mutate(changed);
            byte[] changedPayload = Bytes(changed), changedRequest = Bytes(Request(changedPayload, true));
            Refuse(changedRequest, Expected(changedRequest, changedPayload, StudioCSharpHlsCaptureRequestForm.DirectPacked));
        }
        var badSource = Request(packed, true);
        badSource["snapshot"]!["sources"]![0]!["base64"] = Convert.ToBase64String(Encoding.UTF8.GetBytes("changed source"));
        byte[] badSourceBytes = Bytes(badSource);
        Refuse(badSourceBytes, Expected(badSourceBytes, packed, StudioCSharpHlsCaptureRequestForm.DirectPacked));
        Refuse(direct, packedExpected with { Form = StudioCSharpHlsCaptureRequestForm.ExplicitTransition });
        Refuse(direct, packedExpected with { Form = StudioCSharpHlsCaptureRequestForm.Scalar });
        var badSelector = Request(payload); badSelector["root"]!["member"] = "Missing";
        byte[] badSelectorBytes = Bytes(badSelector);
        Refuse(badSelectorBytes, Expected(badSelectorBytes, payload, StudioCSharpHlsCaptureRequestForm.Scalar));
        bool legacyRefused = false;
        try { _ = StudioCSharpHlsRequestCaptureScope.Describe(outer); }
        catch (InvalidDataException) { legacyRefused = true; }
        Check(legacyRefused, "legacy scalar approval still refuses wrapper");
        Console.WriteLine("PASS managed ContractRequestEnvelopeSmoke (synthetic wire controls, no semantic admission).");
    }
    private static void Refuse(byte[] bytes, StudioCSharpHlsRequestEnvelopeExpectedV1 expected)
    {
        try { _ = CSharpHlsRequestEnvelopeReader.Read(bytes, expected); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException("Request envelope negative control accepted.");
    }
    private static void Check(bool value, string message)
    {
        if (!value) throw new InvalidOperationException("Request envelope smoke: " + message);
    }
}



