using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.ToolProviders.External;

// Synthetic response/provenance controls only, not Core execution or publication.
internal static class ContractTransitionResultSmoke
{
    private static string Pin(char c) => new(c, 64);
    private static byte[] Bytes(JsonObject row) => Encoding.UTF8.GetBytes(row.ToJsonString());
    private static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    public static void Run()
    {
        RunPackedDescriptorVersionFixtures();
        foreach (var profile in Enum.GetValues<StudioCSharpHlsTransitionProfile>())
        foreach (bool emit in new[] { false, true })
        {
            bool packed = profile == StudioCSharpHlsTransitionProfile.DirectPacked;
            var expected = new StudioCSharpHlsTransitionExpectedV1(profile, Pin('1'), Pin('2'), Pin('3'),
                Pin('4'), Pin('5'), Pin('6'), Pin('7'), packed ? null : Pin('8'), emit);
            JsonObject provenance = new()
            {
                ["schema"] = packed ? "circuitweave.csharp-hls-packed-transition-candidate/v1" : "circuitweave.csharp-hls-transition-candidate/v1",
                ["status"] = "CandidateOnly", ["requestSha256"] = Pin('1'), ["snapshotSha256"] = Pin('2'),
                ["captureSha256"] = Pin('6'), ["companionSha256"] = Pin('3'), ["producerImageSha256"] = Pin('4'),
                ["producerSourceSnapshotSha256"] = Pin('5'), ["captureReceiptSha256"] = Pin('7'),
                ["matchedPackedStateSha256"] = packed ? null : Pin('8'),
                ["profileId"] = packed ? "hwp-packed-transition-v1" : "hwp-clocked-sync-enable-v1",
                ["transition"] = packed ? PackedDescriptor("v1") : new JsonObject(), ["writes"] = new JsonArray(),
                ["latencyCycles"] = 1, ["initiationInterval"] = 1, ["hwirSha256"] = Pin('9'),
                ["validatorDigest"] = Pin('a'), ["rtl"] = emit ? "CandidateOnly" : "NotRun",
                ["rtlSha256"] = emit ? Pin('b') : null, ["emitter"] = emit ? "managed-clocked-systemverilog/v1" : null,
                ["verification"] = "NotRun", ["independentlyVerified"] = false
            };
            byte[] proof = Bytes(provenance);
            JsonObject response = new()
            {
                ["status"] = "CandidateOnly", ["code"] = "CWHLS0000", ["publication"] = "/untrusted/studio.project.json",
                ["studioSnapshot"] = Pin('c'), ["snapshotDigest"] = Pin('2'), ["hwirSha256"] = Pin('9'),
                ["requestSha256"] = Pin('1'), ["publicationStatus"] = "Blocked", ["provenanceSha256"] = Sha(proof),
                ["rtlEmitted"] = emit, ["rtlSha256"] = emit ? Pin('b') : null, ["independentlyVerified"] = false
            };
            byte[] stdout = Bytes(response);
            var result = CSharpHlsTransitionResultReader.Read(0, stdout, proof, expected);
            Check(result.Profile == profile && result.PublicationStatus == StudioCSharpHlsTransitionPublicationStatus.Blocked &&
                result.EvidenceStatus == StudioCSharpHlsTransitionEvidenceStatus.ProvenancePinsMatched &&
                result.CoreSnapshotSha256 == Pin('2') && result.StudioSnapshotSha256 == Pin('c') &&
                result.ValidatorDigest == Pin('a') && result.StdoutBytesSha256 == Sha(stdout) &&
                result.ManagedRtl == (emit ? StudioCSharpHlsTransitionRtlReport.ManagedCandidateReported : StudioCSharpHlsTransitionRtlReport.NotRun) &&
                !result.CanAdmitPublication && !result.IndependentlyVerified, "matched provenance remains diagnostic and Blocked");
            // Explicit nulls preserve optional capture/selection absence;
            // supplied invalid evidence is never treated as missing.
            var noCapture = (JsonObject)provenance.DeepClone();
            noCapture["captureSha256"] = null;
            noCapture["captureReceiptSha256"] = null;
            noCapture["matchedPackedStateSha256"] = null;
            byte[] noCaptureBytes = Bytes(noCapture);
            var noCaptureResponse = (JsonObject)response.DeepClone();
            noCaptureResponse["provenanceSha256"] = Sha(noCaptureBytes);
            var noCaptureExpected = expected with { CaptureSha256 = null, CaptureReceiptBytesSha256 = null,
                PackedStateSelectionBytesSha256 = null };
            Check(CSharpHlsTransitionResultReader.Read(0, Bytes(noCaptureResponse), noCaptureBytes, noCaptureExpected)
                .EvidenceStatus == StudioCSharpHlsTransitionEvidenceStatus.ProvenancePinsMatched, "explicit null optional context");
            Refuse(0, Bytes(noCaptureResponse), noCaptureBytes, expected);
            Refuse(0, stdout, [(byte)0xff], expected);
            var absent = CSharpHlsTransitionResultReader.Read(0, stdout, [], expected);
            Check(absent.EvidenceStatus == StudioCSharpHlsTransitionEvidenceStatus.StdoutOnly &&
                absent.ValidatorDigest is null && !absent.CanAdmitPublication, "absent provenance not promoted");
            var candidate = (JsonObject)response.DeepClone(); candidate["publicationStatus"] = "CandidateOnly";
            Check(!CSharpHlsTransitionResultReader.Read(0, Bytes(candidate), proof, expected).CanAdmitPublication,
                "even candidate publication report cannot admit");
            Refuse(2, stdout, proof, expected);
            Refuse(0, stdout, [.. proof, (byte)' '], expected);
            Refuse(0, new byte[CSharpHlsTransitionResultReader.MaximumStdoutBytes + 1], proof, expected);
            Refuse(0, stdout, new byte[CSharpHlsTransitionResultReader.MaximumProvenanceBytes + 1], expected);
            Refuse(0, stdout, proof, expected with { RequestSha256 = Pin('d') });
            Refuse(0, stdout, proof, expected with { CoreSnapshotSha256 = Pin('d') });
            Refuse(0, stdout, proof, expected with { ManagedRtlRequested = !emit });
            // Re-pin forged provenance to prove that semantic context is checked
            // independently, rather than trusting a self-consistent producer pair.
            foreach (string field in new[] { "schema", "profileId", "status", "requestSha256", "snapshotSha256",
                "captureSha256", "companionSha256", "producerImageSha256", "producerSourceSnapshotSha256",
                "captureReceiptSha256", "matchedPackedStateSha256", "hwirSha256", "rtlSha256", "rtl", "emitter", "verification" })
            {
                var changed = (JsonObject)provenance.DeepClone();
                changed[field] = field.EndsWith("Sha256", StringComparison.Ordinal) ? Pin('d') : "Qualified";
                RefuseRebound(response, Bytes(changed), expected);
            }
            var promoted = (JsonObject)provenance.DeepClone(); promoted["independentlyVerified"] = true;
            RefuseRebound(response, Bytes(promoted), expected);
            promoted = (JsonObject)provenance.DeepClone(); promoted["latencyCycles"] = 2;
            RefuseRebound(response, Bytes(promoted), expected);
            promoted = (JsonObject)provenance.DeepClone(); promoted.Remove("captureReceiptSha256");
            RefuseRebound(response, Bytes(promoted), expected);
            promoted = (JsonObject)provenance.DeepClone(); promoted["unexpected"] = true;
            RefuseRebound(response, Bytes(promoted), expected);
            foreach (string field in response.Select(x => x.Key).ToArray())
            {
                var missing = (JsonObject)response.DeepClone(); missing.Remove(field);
                Refuse(0, Bytes(missing), proof, expected);
            }
            var mixed = (JsonObject)response.DeepClone();
            mixed["receipt"] = new JsonObject { ["schema"] = "circuitweave.csharp-hls-receipt/v1" };
            Refuse(0, Bytes(mixed), proof, expected);
            mixed = (JsonObject)response.DeepClone(); mixed["publicationStatus"] = "Qualified";
            Refuse(0, Bytes(mixed), proof, expected);
            mixed = (JsonObject)response.DeepClone(); mixed["independentlyVerified"] = true;
            Refuse(0, Bytes(mixed), proof, expected);
            mixed = (JsonObject)response.DeepClone(); mixed["rtlEmitted"] = !emit;
            Refuse(0, Bytes(mixed), proof, expected);
            byte[] duplicate = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(stdout)[..^1] + ",\"status\":\"CandidateOnly\"}");
            Refuse(0, duplicate, proof, expected);
            byte[] duplicateNested = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(proof).Replace(
                "\"transition\":{", "\"transition\":{\"x\":1,\"x\":2" + (packed ? "," : ""), StringComparison.Ordinal));
            RefuseRebound(response, duplicateNested, expected);
            // Legacy HOST still refuses actual transition stdout; no scalar receipt is synthesized.
            bool legacyRefused = false;
            try { _ = CSharpHlsProducerHost.ReadProducerResponse(stdout); }
            catch (InvalidDataException) { legacyRefused = true; }
            Check(legacyRefused, "legacy producer gate remains closed");
        }
        Console.WriteLine("PASS managed ContractTransitionResultSmoke (diagnostic-only synthetic wire controls).");
    }

    private static JsonObject PackedDescriptor(string version)
    {
        bool individual = version is "v2" or "v3";
        JsonObject selection = new()
        {
            ["assemblyName"] = "PackedFixture",
            ["sourcePath"] = "fixtures/PackedFixture.cs",
            ["sourceSha256"] = Pin('d'),
            ["methodDocumentationId"] = version == "v3" ? "M:PackedFixture.Step(PackedFixture.State)" : "M:PackedFixture.Step(PackedFixture.State@)",
            ["stateOrdinal"] = 0,
            ["stateRefKind"] = "Ref",
            ["packedWidth"] = 8,
            ["fields"] = new JsonArray
            {
                new JsonObject { ["fieldName"] = "Low", ["leastSignificantBit"] = 0, ["width"] = 4 },
                new JsonObject { ["fieldName"] = "High", ["leastSignificantBit"] = 4, ["width"] = 4 }
            }
        };
        if (version == "v3")
        {
            selection["stateRefKind"] = "None";
            selection["receiverDomain"] = "NonNullSelectedPaths";
        }
        JsonObject transition = new()
        {
            ["schema"] = "circuitweave.packed-transition/" + version,
            ["moduleName"] = "packed_fixture",
            ["semanticId"] = "packed-fixture-" + version,
            ["clockPort"] = "clk", ["resetPort"] = "reset", ["resetBits"] = individual ? null : "0000",
            ["enablePort"] = "enable", ["selection"] = selection,
            ["outputPorts"] = new JsonObject { ["Low"] = "low_out", ["High"] = "high_out" }
        };
        if (individual)
        {
            transition["registerControls"] = new JsonObject
            {
                ["Low"] = new JsonObject { ["resetBits"] = "0000", ["enablePort"] = "enable_low" },
                ["High"] = new JsonObject { ["resetBits"] = "0000", ["enablePort"] = "enable_high" }
            };
        }
        if (version == "v3") transition["returnPort"] = "result";

        return transition;
    }

    private static void RunPackedDescriptorVersionFixtures()
    {
        var expected = new StudioCSharpHlsTransitionExpectedV1(StudioCSharpHlsTransitionProfile.DirectPacked,
            Pin('1'), Pin('2'), Pin('3'), Pin('4'), Pin('5'), Pin('6'), Pin('7'), null, false);
        RefusePackedDescriptor(new JsonObject(), expected);
        foreach (string version in new[] { "v1", "v2", "v3" })
        {
            JsonObject transition = PackedDescriptor(version);
            JsonObject provenance = new()
            {
                ["schema"] = CSharpHlsTransitionResultReader.PackedSchema,
                ["status"] = "CandidateOnly", ["requestSha256"] = Pin('1'), ["snapshotSha256"] = Pin('2'),
                ["captureSha256"] = Pin('6'), ["companionSha256"] = Pin('3'),
                ["producerImageSha256"] = Pin('4'), ["producerSourceSnapshotSha256"] = Pin('5'),
                ["captureReceiptSha256"] = Pin('7'), ["matchedPackedStateSha256"] = null,
                ["profileId"] = CSharpHlsTransitionResultReader.PackedProfile,
                ["transition"] = transition, ["writes"] = new JsonArray(), ["latencyCycles"] = 1,
                ["initiationInterval"] = 1, ["hwirSha256"] = Pin('9'), ["validatorDigest"] = Pin('a'),
                ["rtl"] = "NotRun", ["rtlSha256"] = null, ["emitter"] = null,
                ["verification"] = "NotRun", ["independentlyVerified"] = false
            };
            byte[] proof = Bytes(provenance);
            JsonObject response = new()
            {
                ["status"] = "CandidateOnly", ["code"] = "CWHLS0000", ["publication"] = "/untrusted/packed.json",
                ["studioSnapshot"] = Pin('c'), ["snapshotDigest"] = Pin('2'), ["hwirSha256"] = Pin('9'),
                ["requestSha256"] = Pin('1'), ["publicationStatus"] = "Blocked", ["provenanceSha256"] = Sha(proof),
                ["rtlEmitted"] = false, ["rtlSha256"] = null, ["independentlyVerified"] = false
            };
            StudioCSharpHlsTransitionResultV1 result = CSharpHlsTransitionResultReader.Read(
                0, Bytes(response), proof, expected);
            Check(result.Profile == StudioCSharpHlsTransitionProfile.DirectPacked &&
                result.EvidenceStatus == StudioCSharpHlsTransitionEvidenceStatus.ProvenancePinsMatched &&
                result.PublicationStatus == StudioCSharpHlsTransitionPublicationStatus.Blocked &&
                !result.CanAdmitPublication && !result.IndependentlyVerified,
                $"packed descriptor {version} accepted as diagnostic provenance only");
            JsonObject wrongReset = (JsonObject)transition.DeepClone();
            if (version != "v1")
                wrongReset["registerControls"]!["Low"]!["resetBits"] = "000";
            else
                wrongReset["resetBits"] = "000";
            RefusePackedDescriptor(wrongReset, expected);
            JsonObject contradictory = (JsonObject)transition.DeepClone();
            if (version != "v1")
                contradictory["resetBits"] = "0000";
            else
                contradictory["registerControls"] = new JsonObject();
            RefusePackedDescriptor(contradictory, expected);
            JsonObject collidingPort = (JsonObject)transition.DeepClone();
            collidingPort["outputPorts"]!["Low"] = "clk";
            RefusePackedDescriptor(collidingPort, expected);
            if (version == "v3")
            {
                JsonObject collidingReturn = (JsonObject)transition.DeepClone();
                collidingReturn["returnPort"] = "low_out";
                RefusePackedDescriptor(collidingReturn, expected);
            }
        }

        // Keep the new v3 positive paired with a strict receiver-domain refusal.
        var wrongDomain = new StudioCSharpHlsTransitionExpectedV1(StudioCSharpHlsTransitionProfile.DirectPacked,
            Pin('1'), Pin('2'), Pin('3'), Pin('4'), Pin('5'), Pin('6'), Pin('7'), null, false);
        JsonObject bad = new()
        {
            ["schema"] = "circuitweave.packed-transition/v3", ["moduleName"] = "packed_fixture",
            ["semanticId"] = "packed-v3-bad", ["clockPort"] = "clk", ["resetPort"] = "reset",
            ["enablePort"] = "enable", ["returnPort"] = "result",
            ["selection"] = new JsonObject { ["assemblyName"] = "PackedFixture", ["sourcePath"] = "fixture.cs",
                ["sourceSha256"] = Pin('d'), ["methodDocumentationId"] = "M:PackedFixture.Step()",
                ["stateOrdinal"] = 0, ["stateRefKind"] = "None", ["receiverDomain"] = "Unknown",
                ["packedWidth"] = 8, ["fields"] = new JsonArray { new JsonObject
                    { ["fieldName"] = "Byte", ["leastSignificantBit"] = 0, ["width"] = 8 } } },
            ["outputPorts"] = new JsonObject { ["Byte"] = "byte_out" }, ["resetBits"] = null,
            ["registerControls"] = new JsonObject { ["Byte"] = new JsonObject
                { ["resetBits"] = "00000000", ["enablePort"] = "enable_byte" } }
        };
        RefusePackedDescriptor(bad, wrongDomain);
    }

    private static void RefusePackedDescriptor(JsonObject transition,
        StudioCSharpHlsTransitionExpectedV1 expected)
    {
        JsonObject provenance = new()
        {
            ["schema"] = CSharpHlsTransitionResultReader.PackedSchema, ["status"] = "CandidateOnly",
            ["requestSha256"] = Pin('1'), ["snapshotSha256"] = Pin('2'), ["captureSha256"] = Pin('6'),
            ["companionSha256"] = Pin('3'), ["producerImageSha256"] = Pin('4'),
            ["producerSourceSnapshotSha256"] = Pin('5'), ["captureReceiptSha256"] = Pin('7'),
            ["matchedPackedStateSha256"] = null, ["profileId"] = CSharpHlsTransitionResultReader.PackedProfile,
            ["transition"] = transition, ["writes"] = new JsonArray(), ["latencyCycles"] = 1,
            ["initiationInterval"] = 1, ["hwirSha256"] = Pin('9'), ["validatorDigest"] = Pin('a'),
            ["rtl"] = "NotRun", ["rtlSha256"] = null, ["emitter"] = null,
            ["verification"] = "NotRun", ["independentlyVerified"] = false
        };
        byte[] proof = Bytes(provenance);
        JsonObject response = new()
        {
            ["status"] = "CandidateOnly", ["code"] = "CWHLS0000", ["publication"] = "/untrusted/packed.json",
            ["studioSnapshot"] = Pin('c'), ["snapshotDigest"] = Pin('2'), ["hwirSha256"] = Pin('9'),
            ["requestSha256"] = Pin('1'), ["publicationStatus"] = "Blocked", ["provenanceSha256"] = Sha(proof),
            ["rtlEmitted"] = false, ["rtlSha256"] = null, ["independentlyVerified"] = false
        };
        Refuse(0, Bytes(response), proof, expected);
    }

    private static void RefuseRebound(JsonObject stdout, byte[] changed, StudioCSharpHlsTransitionExpectedV1 expected)
    {
        var rebound = (JsonObject)stdout.DeepClone();
        rebound["provenanceSha256"] = Sha(changed);
        Refuse(0, Bytes(rebound), changed, expected);
    }
    private static void Refuse(int code, byte[] stdout, byte[] provenance, StudioCSharpHlsTransitionExpectedV1 expected)
    {
        try { _ = CSharpHlsTransitionResultReader.Read(code, stdout, provenance, expected); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException("Transition negative control was accepted.");
    }
    private static void Check(bool value, string message)
    {
        if (!value) throw new InvalidOperationException("Transition diagnostic smoke: " + message);
    }
}
