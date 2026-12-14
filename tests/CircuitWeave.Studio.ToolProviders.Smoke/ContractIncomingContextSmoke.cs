using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.ToolProviders.External;

// Synthetic incoming-edge controls, not capture or compiler admission evidence.
internal static class ContractIncomingContextSmoke
{
    private static string Pin(char c) => new(c, 64);
    private static byte[] Bytes(JsonObject obj) => System.Text.Encoding.UTF8.GetBytes(obj.ToJsonString());
    private static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static JsonObject Row(string name, string value) => new() { ["name"] = name, ["value"] = value };
    private static JsonObject Node(string? id, char pin, JsonArray children, JsonArray? properties = null)
    {
        JsonObject node = new()
        {
            ["projectSha256"] = Pin(pin), ["targetFramework"] = "net11.0",
            ["languageVersion"] = "15.0", ["outputType"] = "Library",
            ["nullableMode"] = "enable", ["implicitUsingsMode"] = "disable", ["compileItemMode"] = "SdkDefaults",
            ["sources"] = new JsonArray(), ["metadataReferences"] = new JsonArray(), ["projectReferences"] = children,
            ["generatorInputs"] = null
        };
        if (id is null) node["coverage"] = "ProjectEvaluated";
        else
        {
            node["projectId"] = id; node["configuration"] = "Release";
            node["globalPropertiesToRemove"] = new JsonArray();
            node["globalPropertiesToAdd"] = properties ?? new JsonArray();
        }
        return node;
    }
    private static JsonObject Snapshot() => Node(null, 'a', new JsonArray(
        Node("child", 'b', new JsonArray(Node("grandchild", 'c', new JsonArray())),
            new JsonArray(Row("LangVersion", "15.0"), Row("Nullable", "enable")))));
    private static JsonObject Capture() => new()
    {
        ["schemaVersion"] = "circuitweave.csharp-hls-sdk-project-capture/v11",
        ["status"] = "CapturedSdkEvaluatedCompileItems", ["coverage"] = "ProjectEvaluated",
        ["configuration"] = "Release", ["targetFramework"] = "net11.0", ["sdkVersion"] = "11.0.101",
        ["projectSha256"] = Pin('a'), ["graphRoot"] = "/frozen", ["useSdkRoslynForCompanion"] = false,
        ["snapshot"] = Snapshot()
    };
    private static JsonObject Request(JsonObject capture, string profile = "hwp-scalar-v1") => new()
    {
        ["schemaVersion"] = "circuitweave.csharp-hls-request/v17", ["profileId"] = profile,
        ["configuration"] = "Release", ["captureSha256"] = Sha(Bytes(capture)),
        ["toolchain"] = new JsonObject { ["sdkVersion"] = "11.0.101" },
        ["snapshot"] = capture["snapshot"]!.DeepClone()
    };
    private static JsonObject First(JsonObject envelope) => envelope["snapshot"]!["projectReferences"]![0]!.AsObject();
    private static StudioCSharpHlsIncomingContextExpectedV1 Expected(byte[] capture, byte[] request, string profile) =>
        new(Sha(capture), Sha(request), Pin('a'), "Release", "net11.0", "11.0.101", "/frozen", profile);

    public static void Run()
    {
        foreach (string profile in new[] { "hwp-scalar-v1", "hwp-packed-transition-v1" })
        {
            var capture = Capture(); var request = Request(capture, profile);
            byte[] c = Bytes(capture), r = Bytes(request);
            var expected = Expected(c, r, profile);
            var read = CSharpHlsIncomingContextReaderV1.Read(c, r, expected);
            Check(read.ProfileId == profile && read.Edges.Count == 2 &&
                read.Edges[0].Properties.Count == 2 && read.Edges[1].ParentProjectId == "child" &&
                read.Edges[1].Properties.Count == 0 && !read.CanAuthorizeExecution, "typed edge identity only");
            Refuse(c, [.. r, (byte)' '], expected);
            Refuse([.. c, (byte)' '], r, expected);
            Refuse(c, r, expected with { GraphRoot = "/other" });
            Refuse(c, r, expected with { ProfileId = profile == "hwp-scalar-v1" ? "hwp-packed-transition-v1" : "hwp-scalar-v1" });
            Refuse(c, r, expected with { SdkVersion = "other" });
            Refuse(c, r, expected with { ProjectSha256 = Pin('d') });
            // Recompute external pins on malformed capture+request; structural
            // validation must reject even when both envelopes agree.
            foreach (Action<JsonObject> mutate in new Action<JsonObject>[]
            {
                x => First(x).Remove("globalPropertiesToAdd"),
                x => First(x)["globalPropertiesToAdd"] = null,
                x => First(x)["globalPropertiesToAdd"] = new JsonArray(Row("Nullable", "enable"), Row("LangVersion", "15.0")),
                x => First(x)["globalPropertiesToAdd"] = new JsonArray(Row("Nullable", "enable"), Row("Nullable", "disable")),
                x => First(x)["globalPropertiesToAdd"] = new JsonArray(Row("nullable", "enable")),
                x => First(x)["globalPropertiesToAdd"] = new JsonArray(Row("DefineConstants", "DEBUG")),
                x => First(x)["globalPropertiesToAdd"] = new JsonArray(Row("LangVersion", "latest")),
                x => First(x)["globalPropertiesToAdd"] = new JsonArray(Row("Nullable", "enable"), new JsonObject { ["name"] = "OutputType", ["value"] = "Exe", ["extra"] = true }),
                x => First(x)["globalPropertiesToAdd"] = new JsonArray(),
                x => First(x)["projectReferences"]![0]!["projectReferences"] = null,
                x => First(x)["projectReferences"]![0]!["projectId"] = "child",
                x => First(x)["globalPropertiesToRemove"] = null,
                x => First(x)["globalPropertiesToRemove"] = new JsonArray(JsonValue.Create("Nullable"), JsonValue.Create("nullable")),
                x => First(x)["generatorInputs"] = new JsonObject { ["nuGetBuildEffects"] = null },
                x => First(x)["generatorInputs"] = "not-an-object",
                x => First(x)["nullableMode"] = "unknown",
                x => x["snapshot"]!["globalPropertiesToAdd"] = new JsonArray(),
                x => x["snapshot"]!["unexpected"] = new JsonObject { ["globalPropertiesToAdd"] = null },
                x => x["useSdkRoslynForCompanion"] = true
            })
            {
                var changed = Capture(); mutate(changed);
                byte[] cc = Bytes(changed), rr = Bytes(Request(changed, profile));
                Refuse(cc, rr, Expected(cc, rr, profile));
            }
            var changedRequest = Request(capture, profile);
            First(changedRequest)["globalPropertiesToAdd"] = new JsonArray(Row("LangVersion", "13.0"));
            byte[] changedBytes = Bytes(changedRequest);
            Refuse(c, changedBytes, Expected(c, changedBytes, profile));
            changedRequest = Request(capture, profile);
            First(changedRequest)["globalPropertiesToRemove"] = new JsonArray(JsonValue.Create("Nullable"));
            changedBytes = Bytes(changedRequest); Refuse(c, changedBytes, Expected(c, changedBytes, profile));
            // Exact raw duplicate fields must refuse even with a recomputed pin.
            changedBytes = System.Text.Encoding.UTF8.GetBytes(System.Text.Encoding.UTF8.GetString(r)[..^1] + ",\"profileId\":\"hwp-scalar-v1\"}");
            Refuse(c, changedBytes, Expected(c, changedBytes, profile));
            changedRequest = Request(capture, profile); changedRequest["schemaVersion"] = "circuitweave.csharp-hls-request/v16";
            changedBytes = Bytes(changedRequest); Refuse(c, changedBytes, Expected(c, changedBytes, profile));
            var older = Capture(); older["schemaVersion"] = "circuitweave.csharp-hls-sdk-project-capture/v10";
            byte[] oldCapture = Bytes(older), oldRequest = Bytes(Request(older, profile));
            Refuse(oldCapture, oldRequest, Expected(oldCapture, oldRequest, profile));
            // No upper-bound-only bump: both existing execution boundaries still refuse.
            bool legacyRefused = false;
            try { _ = StudioCSharpHlsRequestCaptureScope.Describe(r); }
            catch (InvalidDataException) { legacyRefused = true; }
            Check(legacyRefused, "legacy approval scope refuses request v17");
            legacyRefused = false;
            try { _ = CSharpHlsProjectCaptureHost.ValidateCaptureEnvelope(c, "net11.0", "Release", "/frozen"); }
            catch (InvalidDataException) { legacyRefused = true; }
            Check(legacyRefused, "legacy capture host refuses capture v11");
        }
        // Existing two-argument legacy profile validation remains strict.
        using var nullGenerator = JsonDocument.Parse("""{"generatorInputs":null}""");
        CSharpHlsNuGetBuildEffectProfileReaderV1.ValidateTree(nullGenerator.RootElement, false, true);
        bool legacyNullRefused = false;
        try { CSharpHlsNuGetBuildEffectProfileReaderV1.ValidateTree(nullGenerator.RootElement, false); }
        catch (InvalidDataException) { legacyNullRefused = true; }
        Check(legacyNullRefused, "legacy null generator input guard unchanged");
        Console.WriteLine("PASS managed ContractIncomingContextSmoke (synthetic incoming-edge controls).");
    }

    private static void Refuse(byte[] c, byte[] r, StudioCSharpHlsIncomingContextExpectedV1 expected)
    {
        try { _ = CSharpHlsIncomingContextReaderV1.Read(c, r, expected); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException("Incoming context negative control accepted.");
    }
    private static void Check(bool value, string message)
    {
        if (!value) throw new InvalidOperationException("Incoming context smoke: " + message);
    }
}
