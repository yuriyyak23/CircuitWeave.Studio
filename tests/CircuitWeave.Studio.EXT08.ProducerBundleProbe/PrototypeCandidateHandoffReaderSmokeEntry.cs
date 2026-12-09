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
        string? actualHandoffPath = null;
        if (args.Length > 1 && args[1] == "--exact-run" && args.Length != 3)
            throw new ArgumentException("Usage: --prototype-candidate-handoff-reader --exact-run <run-dir>");
        if (args.Length == 3 && args[1] == "--exact-run")
        {
            string runDirectory = Path.GetFullPath(args[2]);
            string manifestPath = Path.Combine(runDirectory, "run-manifest.json");
            string roslynPath = Path.Combine(runDirectory, "roslyn-result.json");
            string handoffPath = Path.Combine(runDirectory, "candidate-handoff.json");
            using var manifest = System.Text.Json.JsonDocument.Parse(File.ReadAllBytes(manifestPath));
            using var roslyn = System.Text.Json.JsonDocument.Parse(File.ReadAllBytes(roslynPath));
            var manifestRoot = manifest.RootElement;
            var roslynRoot = roslyn.RootElement;
            var handoffPin = manifestRoot.GetProperty("candidateHandoff");
            var roslynPin = manifestRoot.GetProperty("roslynResult");
            byte[] handoffBytes = File.ReadAllBytes(handoffPath);
            byte[] roslynBytes = File.ReadAllBytes(roslynPath);
            static string Sha256(byte[] bytes) => Convert.ToHexStringLower(
                System.Security.Cryptography.SHA256.HashData(bytes));
            string handoffSha = Sha256(handoffBytes);
            string roslynSha = Sha256(roslynBytes);
            if (handoffPin.GetProperty("path").GetString() != "candidate-handoff.json" ||
                handoffPin.GetProperty("sha256").GetString() != handoffSha ||
                handoffPin.GetProperty("bytes").GetInt64() != handoffBytes.Length ||
                roslynPin.GetProperty("path").GetString() != "roslyn-result.json" ||
                roslynPin.GetProperty("sha256").GetString() != roslynSha ||
                (roslynPin.TryGetProperty("bytes", out var roslynBytesPin) && roslynBytesPin.GetInt64() != roslynBytes.Length) ||
                roslynRoot.GetProperty("candidateOnly").GetBoolean() != true ||
                roslynRoot.GetProperty("outcome").GetString() != "Passed" ||
                roslynRoot.GetProperty("requestSha256").GetString() != expectedCoreVector.RequestSha256 ||
                roslynRoot.GetProperty("candidateStatus").GetString() != "CandidateOnly" ||
                roslynRoot.GetProperty("canonicalHwirStatus").GetString() != "NotRun" ||
                roslynRoot.GetProperty("candidateHandoff").GetProperty("path").GetString() != "candidate-handoff.json" ||
                roslynRoot.GetProperty("candidateHandoff").GetProperty("sha256").GetString() != handoffSha ||
                roslynRoot.GetProperty("candidateHandoff").GetProperty("bytes").GetInt64() != handoffBytes.Length ||
                roslynRoot.GetProperty("candidateHandoff").GetProperty("status").GetString() != "CandidateOnly" ||
                roslynRoot.GetProperty("candidateHandoff").GetProperty("canonicalHwirStatus").GetString() != "NotRun" ||
                roslynRoot.GetProperty("prototypeBinding").GetProperty("SelectedSymbolSha256").GetString() != expectedCoreVector.SelectedSymbolSha256)
                throw new InvalidDataException("Fresh-run manifest/Roslyn-result/handoff pins did not join.");
            actualHandoffPath = handoffPath;
            Console.WriteLine("Fresh run join: manifest + Roslyn result + handoff byte SHA/size passed.");
        }
        else if (args.Length > 1 && args[1] != "--exact-run")
        {
            actualHandoffPath = args[1];
        }
        if (actualHandoffPath is not null)
        {
            var actual = CircuitWeave.Studio.Integration.PrototypeCandidateHandoffV2Reader.Read(
                File.ReadAllBytes(actualHandoffPath), expectedCoreVector);
            if (actual.Status != "CandidateOnly" || actual.CanonicalHwirStatus != "NotRun")
                throw new InvalidDataException("Actual candidate handoff was not kept at CandidateOnly / NotRun.");
            Console.WriteLine("Actual Core handoff: read-only CandidateOnly projection passed.");
        }
    }
}
