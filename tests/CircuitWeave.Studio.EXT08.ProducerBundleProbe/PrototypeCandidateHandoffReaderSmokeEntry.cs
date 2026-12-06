internal static class PrototypeCandidateHandoffReaderSmokeEntry
{
    public static void Run(string[] args)
    {
        PrototypeCandidateHandoffReaderSmoke.Run();
        var fixturePath = Path.Combine(AppContext.BaseDirectory, "Fixtures", "core-run-20261206-candidate-handoff-v2.json");
        var coreVectorBytes = File.ReadAllBytes(fixturePath);
        if (Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(coreVectorBytes)) !=
            "5b31455abe3dda477c349851c33dc9fec56f6d682a59596988ebaadcb00f5033")
            throw new InvalidDataException("Retained Core handoff vector SHA-256 changed.");
        var expectedCoreVector = new CircuitWeave.Studio.Integration.PrototypeCandidateHandoffExpectationV2(
            "6db19cd061def462749567a598cdfbc02ba36b20f5951df9512f10deaabbbade",
            "2b683885b75fed35339b020296989d57fab913a8a74824ce872dc40de54d9d21",
            "emu8080.Core/Utils.cs", "emu8080.Core.Utils", "GetLow(System.UInt16):System.Byte",
            "1f8e84a067973e2629bf33d8ae128984a25ade69bab9c21fec1e0b114caf77b6",
            "a84023dfcfd3bdc652fcd738045a17b3b1d4548c3edf62191993d04d375c41c3");
        var coreVector = CircuitWeave.Studio.Integration.PrototypeCandidateHandoffV2Reader.Read(
            coreVectorBytes, expectedCoreVector);
        if (coreVector.Status != "CandidateOnly" || coreVector.CanonicalHwirStatus != "NotRun" ||
            coreVector.SourceRevision != "NotEstablished" || coreVector.SemanticValidation != "NotPerformedByStudio")
            throw new InvalidDataException("Retained Core vector was not kept as a read-only candidate projection.");
        Console.WriteLine("Retained Core v2 byte vector: CandidateOnly / NotRun projection passed.");
        if (args.Length > 1)
        {
            var actual = CircuitWeave.Studio.Integration.PrototypeCandidateHandoffV2Reader.Read(
                File.ReadAllBytes(args[1]), expectedCoreVector);
            if (actual.Status != "CandidateOnly" || actual.CanonicalHwirStatus != "NotRun")
                throw new InvalidDataException("Actual candidate handoff was not kept at CandidateOnly / NotRun.");
            Console.WriteLine("Actual Core handoff: read-only CandidateOnly projection passed.");
        }
    }
}
