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
        foreach (var profile in Enum.GetValues<StudioCSharpHlsTransitionProfile>())
        foreach (bool emit in new[] { false, true })
        {
            bool packed = profile == StudioCSharpHlsTransitionProfile.DirectPacked;
            bool clocked = profile == StudioCSharpHlsTransitionProfile.ExplicitClocked;
            bool ram = profile == StudioCSharpHlsTransitionProfile.BoundedRam;
            bool scheduled = profile == StudioCSharpHlsTransitionProfile.RetainedSchedule;
            var expected = new StudioCSharpHlsTransitionExpectedV1(profile, Pin('1'), Pin('2'), Pin('3'),
                Pin('4'), Pin('5'), Pin('6'), Pin('7'), clocked ? Pin('8') : null, emit,
                scheduled ? Pin('e') : null, scheduled ? 3 : 1);
            JsonObject provenance = new()
            {
                ["schema"] = profile switch
                {
                    StudioCSharpHlsTransitionProfile.DirectPacked => "circuitweave.csharp-hls-packed-transition-candidate/v1",
                    StudioCSharpHlsTransitionProfile.BoundedRam => "circuitweave.csharp-hls-ram-candidate/v1",
                    StudioCSharpHlsTransitionProfile.RetainedSchedule => "circuitweave.csharp-hls-scheduled-candidate/v1",
                    _ => "circuitweave.csharp-hls-transition-candidate/v1"
                },
                ["status"] = "CandidateOnly", ["requestSha256"] = Pin('1'), ["snapshotSha256"] = Pin('2'),
                ["captureSha256"] = Pin('6'), ["companionSha256"] = Pin('3'), ["producerImageSha256"] = Pin('4'),
                ["producerSourceSnapshotSha256"] = Pin('5'), ["captureReceiptSha256"] = Pin('7'),
                ["matchedPackedStateSha256"] = clocked ? Pin('8') : null,
                ["profileId"] = profile switch
                {
                    StudioCSharpHlsTransitionProfile.DirectPacked => "hwp-packed-transition-v1",
                    StudioCSharpHlsTransitionProfile.BoundedRam => "hwp-bounded-ram-1r1w-v1",
                    StudioCSharpHlsTransitionProfile.RetainedSchedule => "hwp-clocked-fixed-pipeline-v1",
                    _ => "hwp-clocked-sync-enable-v1"
                },
                ["transition"] = scheduled ? null : new JsonObject(), ["writes"] = new JsonArray(),
                ["scheduleSha256"] = scheduled ? Pin('e') : null,
                ["latencyCycles"] = scheduled ? 3 : 1, ["initiationInterval"] = 1, ["hwirSha256"] = Pin('9'),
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
                result.ProfileProvenanceMatched && result.ReportedLatencyCycles == expected.ExpectedLatencyCycles &&
                result.ReportedInitiationInterval == 1 && result.RetainedScheduleBytesSha256 == expected.RetainedScheduleBytesSha256 &&
                !result.CanAdmitPublication && !result.IndependentlyVerified, "matched provenance remains diagnostic and Blocked");
            var legacyProof = (JsonObject)provenance.DeepClone();
            legacyProof.Remove("scheduleSha256");
            byte[] legacyBytes = Bytes(legacyProof);
            var legacyResponse = (JsonObject)response.DeepClone();
            legacyResponse["provenanceSha256"] = Sha(legacyBytes);
            if (clocked || packed)
                Check(CSharpHlsTransitionResultReader.Read(0, Bytes(legacyResponse), legacyBytes, expected).ProfileProvenanceMatched,
                    "legacy clocked and packed shape remains supported");
            else Refuse(0, Bytes(legacyResponse), legacyBytes, expected);
            var wrongSchedule = (JsonObject)provenance.DeepClone();
            wrongSchedule["scheduleSha256"] = Pin('f');
            RefuseRebound(response, Bytes(wrongSchedule), expected);
            wrongSchedule["scheduleSha256"] = true;
            RefuseRebound(response, Bytes(wrongSchedule), expected);
            if (scheduled)
            {
                wrongSchedule["scheduleSha256"] = null;
                RefuseRebound(response, Bytes(wrongSchedule), expected);
                Refuse(0, stdout, proof, expected with { RetainedScheduleBytesSha256 = null });
                Refuse(0, stdout, proof, expected with { ExpectedLatencyCycles = 65 });
                Refuse(0, stdout, proof, expected with { ExpectedLatencyCycles = 0 });
            }
            else
                Refuse(0, stdout, proof, expected with { RetainedScheduleBytesSha256 = Pin('e') });
            var mixedShape = (JsonObject)provenance.DeepClone();
            mixedShape["transition"] = scheduled ? new JsonObject() : null;
            RefuseRebound(response, Bytes(mixedShape), expected);
            if (ram || scheduled)
            {
                mixedShape = (JsonObject)provenance.DeepClone();
                mixedShape["writes"] = new JsonArray(new JsonObject());
                RefuseRebound(response, Bytes(mixedShape), expected);
            }
            // Same stdout shape is shared by all profiles; only provenance
            // establishes the profile. Rebinding bytes to the wrong profile refuses.
            var wrongProfile = (JsonObject)provenance.DeepClone();
            wrongProfile["profileId"] = clocked ? "hwp-bounded-ram-1r1w-v1" : "hwp-clocked-sync-enable-v1";
            RefuseRebound(response, Bytes(wrongProfile), expected);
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
                absent.ValidatorDigest is null && absent.RetainedScheduleBytesSha256 is null &&
                absent.ReportedLatencyCycles is null && absent.ReportedInitiationInterval is null &&
                !absent.ProfileProvenanceMatched && !absent.CanAdmitPublication, "absent provenance not promoted");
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
                scheduled ? "\"transition\":null" : "\"transition\":{}", "\"transition\":{\"x\":1,\"x\":2}", StringComparison.Ordinal));
            RefuseRebound(response, duplicateNested, expected);
            // Legacy HOST still refuses actual transition stdout; no scalar receipt is synthesized.
            bool legacyRefused = false;
            try { _ = CSharpHlsProducerHost.ReadProducerResponse(stdout); }
            catch (InvalidDataException) { legacyRefused = true; }
            Check(legacyRefused, "legacy producer gate remains closed");
        }
        Console.WriteLine("PASS managed ContractTransitionResultSmoke (diagnostic-only synthetic wire controls).");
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
