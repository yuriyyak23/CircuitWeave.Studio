using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Linq;
using System.Text.Json;
using System.Threading;
using CircuitWeave.Studio.Integration;

internal static class RamMeasurementBindingSmoke
{
    public static void Run(Action<bool, string> check)
    {
        // Synthetic pins exercise the review consumer without granting catalog admission.
        static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
        static string Pin(char digit) => new(digit, 64);
        var physical = new StudioRamPhysicalPins("selection", Pin('1'), Pin('2'), Pin('3'), Pin('4'), Pin('5'));
        var row = new StudioRamVariantRowV1(physical.Selection, physical.ArchitectureCheckpointSha256,
            physical.HwirCheckpointSha256, Pin('6'), [], null)
        {
            HwirSha256 = physical.HwirSha256, RtlSha256 = Pin('7')
        };
        var comparison = new StudioRamVariantComparisonV1(StudioRamVariantComparisonReaderV1.Schema,
            "CandidateOnly", Pin('8'), Pin('9'), physical.BirSha256, [row], "EvidenceUnavailable");
        var subject = StudioRamTargetSubject.FromPinnedComparison(physical, comparison);
        var invocation = Guid.Parse("12345678-1234-1234-1234-123456789abc");
        var candidate = new StudioRamCandidateReviewPin(invocation, Pin('a'));
        byte[] firstArtifact = [1, 2, 3];
        byte[] secondArtifact = [4, 5, 6];
        byte[] Encode<T>(T value) => JsonSerializer.SerializeToUtf8Bytes(value);
        var manifest = new
        {
            schema = "circuitweave.ram-external-evidence/v2",
            runId = "run", scope = "Target", producer = "producer", target = "target",
            requestSha256 = subject.RequestSha256, snapshotSha256 = subject.SnapshotSha256,
            birSha256 = physical.BirSha256, selection = physical.Selection, hwirSha256 = physical.HwirSha256,
            rtlSha256 = subject.RtlSha256, toolSha256 = Pin('c'), constraintsSha256 = subject.ConstraintsSha256,
            invocationSha256 = Pin('e'), artifacts = new[] { Hash(firstArtifact), Hash(secondArtifact) },
            measurements = new Dictionary<string, int> { ["latencyCycles"] = 4, ["initiationIntervalCycles"] = 1 }
        };
        byte[] validManifest = Encode(manifest);
        var binding = new
        {
            schema = "circuitweave.ram-evidence-binding/v3",
            compilerInvocation = invocation.ToString("D"),
            candidateSha256 = candidate.CandidateSha256,
            runId = "run",
            manifestSha256 = Hash(validManifest),
            scope = "Target",
            producer = "producer",
            target = "target",
            toolSha256 = Pin('c'),
            measurementContextSha256 = Pin('d'),
            constraintsSha256 = subject.ConstraintsSha256
        };
        RamTargetReviewV1 Read(byte[] bindingBytes, byte[]? manifestBytes = null, bool requireAdmission = false)
        {
            var review = new
            {
                schema = RamTargetReviewV1.SchemaId, compilerInvocation = invocation,
                candidateSha256 = candidate.CandidateSha256, bindingSha256 = Hash(bindingBytes),
                manifestSha256 = Hash(manifestBytes ?? validManifest), requestSha256 = subject.RequestSha256,
                snapshotSha256 = subject.SnapshotSha256, birSha256 = physical.BirSha256,
                selection = physical.Selection, runId = binding.runId, hwirSha256 = physical.HwirSha256,
                rtlSha256 = subject.RtlSha256, scope = binding.scope, producer = binding.producer,
                target = binding.target, toolSha256 = binding.toolSha256,
                constraintsSha256 = subject.ConstraintsSha256,
                measurementContextSha256 = binding.measurementContextSha256, invocationSha256 = Pin('e'),
                artifacts = manifest.artifacts,
                measurements = new Dictionary<string, int> { ["latencyCycles"] = 4, ["initiationIntervalCycles"] = 1 },
                verification = "NotRun"
            };
            byte[] bytes = Encode(review);
            return requireAdmission
                ? RamTargetReviewV1.ReadForAdmittedCandidate(bytes, Hash(bytes), subject, subject.ConstraintsSha256, candidate)
                : RamTargetReviewV1.Read(bytes, Hash(bytes), subject, subject.ConstraintsSha256, candidate);
        }
        void Refuses(Action action, string message)
        {
            bool refused = false;
            try { action(); }
            catch (InvalidDataException) { refused = true; }
            check(refused, message);
        }

        byte[] valid = Encode(binding);
        var accepted = Read(valid);
        accepted.VerifyMeasurementBinding(valid);
        check(accepted.Verification == "NotRun" && accepted.Status == "EvidenceUnavailable" &&
            comparison.Status == "CandidateOnly", "valid synthetic review preserves candidate and evidence statuses");
        Refuses(() => Read(valid, requireAdmission: true), "matching synthetic pins do not provide catalog admission");
        byte[] wrongBytes = Encode(binding with { measurementContextSha256 = Pin('0') });
        Refuses(() => accepted.VerifyMeasurementBinding(wrongBytes), "changed binding bytes rejected");
        var repinned = Read(wrongBytes);
        Refuses(() => repinned.VerifyMeasurementBinding(wrongBytes), "repinned mismatched context rejected");
        byte[] wrongCandidate = Encode(binding with { candidateSha256 = Pin('0') });
        var other = Read(wrongCandidate);
        Refuses(() => other.VerifyMeasurementBinding(wrongCandidate), "repinned mismatched candidate rejected");
        byte[] wrongSchema = Encode(binding with { schema = "circuitweave.ram-evidence-binding/v2" });
        var legacy = Read(wrongSchema);
        Refuses(() => legacy.VerifyMeasurementBinding(wrongSchema), "legacy binding cannot claim v3 context");
        accepted.VerifyMeasurementManifest(validManifest);
        check(accepted.Measurements.Length == 2, "valid original manifest accepted");
        byte[] wrongManifest = Encode(manifest with
        {
            measurements = new Dictionary<string, int> { ["latencyCycles"] = 5, ["initiationIntervalCycles"] = 1 }
        });
        Refuses(() => accepted.VerifyMeasurementManifest(wrongManifest), "changed manifest bytes rejected");
        var wrongMetricReview = Read(valid, wrongManifest);
        Refuses(() => wrongMetricReview.VerifyMeasurementManifest(wrongManifest), "repinned mismatched metric rejected");
        byte[] reversedArtifacts = Encode(manifest with { artifacts = manifest.artifacts.Reverse().ToArray() });
        var wrongOrderReview = Read(valid, reversedArtifacts);
        Refuses(() => wrongOrderReview.VerifyMeasurementManifest(reversedArtifacts), "repinned reordered artifacts rejected");
        string directory = Path.Combine(Path.GetTempPath(), "cw-ram-artifacts-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string first = Path.Combine(directory, "first.bin");
            string second = Path.Combine(directory, "second.bin");
            File.WriteAllBytes(first, firstArtifact);
            File.WriteAllBytes(second, secondArtifact);
            void Verify(string[] paths, CancellationToken token = default) =>
                accepted.VerifyMeasurementArtifactsAsync(paths, token).GetAwaiter().GetResult();
            Verify([second, first]);
            check(true, "complete artifact inventory accepted in picker order");
            Refuses(() => Verify([first]), "missing artifact rejected");
            Refuses(() => Verify([first, first]), "duplicate artifact rejected");
            File.WriteAllBytes(second, [7, 8, 9]);
            Refuses(() => Verify([first, second]), "replacement artifact rejected");
            File.WriteAllBytes(second, secondArtifact);
            using var cancelled = new CancellationTokenSource();
            cancelled.Cancel();
            bool cancellationObserved = false;
            try { Verify([first, second], cancelled.Token); }
            catch (OperationCanceledException) { cancellationObserved = true; }
            check(cancellationObserved, "cancelled artifact verification observed");
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
