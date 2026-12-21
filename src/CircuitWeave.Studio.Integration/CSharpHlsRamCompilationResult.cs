using System.Text.Json;

namespace CircuitWeave.Studio.Integration;

/// <summary>Independent input pins from the approved structural row and its retained stage chain.</summary>
public sealed record StudioRamPhysicalPins(string Selection, string BirSha256, string BirCheckpointSha256,
    string ArchitectureCheckpointSha256, string HwirCheckpointSha256, string HwirSha256);

public static partial class CSharpHlsTransitionResultReader
{
    public const string RamCompilationSchemaV2 = "circuitweave.ram-compilation-result/v2";

    // Both the live host and catalog must additionally compare request/toolchain and actual manifest bytes.
    public static void ValidateRamV2(JsonElement root, StudioRamPhysicalPins expected)
    {
        Fields(root, ["schema", "status", "code", "profileId", "requestSha256", "snapshotSha256",
            "captureSha256", "companionSha256", "producerImageSha256", "producerSourceSnapshotSha256",
            "toolchain", "policy", "verification", "independentlyVerified", "publication", "manifestSha256",
            "studioSnapshot", "publicationStatus", "defaultRootId", "hwirSha256", "scheduleSha256",
            "constraintsSha256", "scheduledArchitecture", "transactionCompletion", "producerReceipt",
            "publicationEvidence", "atomicReceipt", "roots", "stages", "artifacts", "physical", "transactionTiming"]);
        Match(Text(root, "schema", 96), RamCompilationSchemaV2, "RAM compilation");
        Match(Text(root, "profileId", 96), TransactionFsmProfile, "RAM physical profile");
        Match(Text(root, "status", 32), "CandidateOnly", "RAM compilation outcome");
        Match(Text(root, "code", 32), "CWHLS0000", "RAM compilation code");
        Match(Text(root, "policy", 32), "NotEstablished", "RAM policy");
        Match(Text(root, "verification", 32), "NotRun", "RAM verification");
        if (root.GetProperty("independentlyVerified").ValueKind != JsonValueKind.False ||
            root.GetProperty("producerReceipt").ValueKind != JsonValueKind.Null ||
            root.GetProperty("publicationEvidence").ValueKind != JsonValueKind.Null ||
            root.GetProperty("atomicReceipt").ValueKind != JsonValueKind.Null)
            throw new InvalidDataException("RAM candidate cannot claim independent verification or scalar receipts.");
        Match(Text(root, "publicationStatus", 32), "CandidateOnly", "RAM publication status");
        StudioCSharpHlsTransactionCompletionV1? completion = ReadTransactionCompletion(root, StudioCSharpHlsTransitionProfile.TransactionFsm);
        ValidateTransactionTiming(root, completion, StudioCSharpHlsTransitionProfile.TransactionFsm);
        if (StudioRamStagedPolicy.Parse(expected.Selection) is null ||
            new HashSet<string>(StringComparer.Ordinal) { expected.BirCheckpointSha256,
                expected.ArchitectureCheckpointSha256, expected.HwirCheckpointSha256 }.Count != 3)
            throw new InvalidDataException("Expected distinct RAM checkpoints and an explicit staged policy.");
        JsonElement plan = root.GetProperty("physical");
        Fields(plan, ["selection", "birSha256", "birCheckpointSha256", "architectureCheckpointSha256",
            "hwirCheckpointSha256", "hwirSha256", "rtlSha256", "allocationSha256", "lineageSha256"]);
        Match(Text(plan, "selection", 128), expected.Selection, "selected policy");
        Match(Hash(plan, "birSha256"), expected.BirSha256, "physical BIR");
        Match(Hash(plan, "birCheckpointSha256"), expected.BirCheckpointSha256, "BIR checkpoint");
        Match(Hash(plan, "architectureCheckpointSha256"), expected.ArchitectureCheckpointSha256, "Architecture checkpoint");
        Match(Hash(plan, "hwirCheckpointSha256"), expected.HwirCheckpointSha256, "HWIR checkpoint");
        Match(Hash(plan, "hwirSha256"), expected.HwirSha256, "physical HWIR");
        Match(Hash(root, "hwirSha256"), expected.HwirSha256, "published HWIR");
        Dictionary<string, string> inventory = new Dictionary<string, string>(StringComparer.Ordinal);
        HashSet<string> paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (JsonElement artifact in root.GetProperty("artifacts").EnumerateArray())
        {
            Fields(artifact, ["id", "kind", "relativePath", "byteLength", "sha256"]);
            _ = Text(artifact, "kind", 128);
            string path = Text(artifact, "relativePath", 4096);
            if (Path.IsPathRooted(path) || path.Contains(':') || path.Split('/', '\\').Any(p => p is "" or "." or ".."))
                throw new InvalidDataException("Unsafe RAM artifact path.");
            if (!inventory.TryAdd(Text(artifact, "id", 128), Hash(artifact, "sha256")) ||
                !paths.Add(path) || artifact.GetProperty("byteLength").GetInt64() < 1)
                throw new InvalidDataException("Invalid RAM publication artifact inventory.");
        }
        void Require(string id, string digest) => Match(inventory.GetValueOrDefault(id), digest, id);
        Require("ram-allocation", Hash(plan, "allocationSha256"));
        Require("ram-architecture-lineage", Hash(plan, "lineageSha256"));
        Require("transition-design", expected.HwirSha256);
        Require("transition-rtl", Hash(plan, "rtlSha256"));
        Require("ram-transition", Hash(root, "companionSha256"));
        if (!inventory.ContainsKey("ram-loop-bound") || !inventory.ContainsKey("transition-provenance") ||
            !inventory.ContainsKey("csharp-hls-design-index") || root.GetProperty("roots").GetArrayLength() != 1)
            throw new InvalidDataException("Incomplete RAM candidate inventory.");
        JsonElement row = root.GetProperty("roots")[0];
        Fields(row, ["rootId", "status", "code", "symbolIdentitySha256", "designArtifactId",
            "designArtifactSha256", "rtlStatus", "rtlArtifactId", "rtlArtifactSha256"]);
        Match(Text(row, "status", 64), "CandidateHwirPublished", "RAM root status");
        Match(Text(row, "code", 32), "CWHLS0000", "RAM root code");
        Match(Text(row, "rtlStatus", 32), "CandidateOnly", "RAM root RTL");
        _ = Hash(row, "symbolIdentitySha256");
        Match(Text(row, "rootId", 256), Text(root, "defaultRootId", 256), "RAM default root");
        Match(Text(row, "designArtifactId", 128), "transition-design", "RAM design");
        Match(Text(row, "rtlArtifactId", 128), "transition-rtl", "RAM RTL");
        Require("transition-design", Hash(row, "designArtifactSha256"));
        Require("transition-rtl", Hash(row, "rtlArtifactSha256"));
        ValidateStageRows(root, TransactionFsmProfile, "Completed");
    }
}
