using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Import;
using CircuitWeave.Studio.UIv2.Settings;
using CircuitWeave.Studio.UIv2.Services;
using CircuitWeave.Studio.ToolProviders.External;

namespace CircuitWeave.Studio.UIv2.Evidence;

internal sealed record PolicyHistoryEvidence(string ArtifactId, string Sha256);
internal sealed record PolicyHistoryHostPins(string RequestSha256, string ResponseSha256);
internal sealed record PolicyHistoryBackendFailure(string RequestSha256, string SnapshotSha256,
    string? PartialHwirSha256, string? CheckpointSha256 = null);
internal sealed record PolicyHistoryProvenance(string RootId, string RequestSha256, string SnapshotSha256,
    string ProducerImageSha256, string ProducerSourceSnapshotSha256, string ProducerReceiptSha256);

internal sealed record PolicyHistoryEntry(int Version, string WorkspaceKey, Guid AttemptId,
    long ProjectRevision, DateTimeOffset ObservedUtc, string Mode, string Profile, string AppliedPolicy,
    string Compilation, string Qualification, string Refusal, string? ImplementationSha256,
    PolicyHistoryEvidence[] Evidence, string? ManifestSha256 = null, PolicyHistoryProvenance? Provenance = null,
    string? TransitionProvenanceSha256 = null, PolicyHistoryHostPins? HostPins = null,
    PolicyHistoryBackendFailure? BackendFailure = null);

internal sealed record PolicyHistoryPage(IReadOnlyList<PolicyHistoryEntry> Entries, string? OlderThan, int UnavailableCount);

internal static class PolicyAttemptHistory
{
    private const int Version = 1;
    private const int MaximumEntryBytes = 16 * 1024;
    private const int MaximumVisibleEntries = 32;
    private static readonly JsonSerializerOptions RecordReaderOptions = new()
    {
        AllowDuplicateProperties = false,
        MaxDepth = 16,
        UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow
    };

    internal static void RecordRefusal(StudioWorkspaceSession session, CSharpHlsBuildCoordinator.PolicyAttempt attempt)
    {
        if (attempt.Refusal is null) throw new ArgumentException("Expected a refused policy attempt.", nameof(attempt));
        Append(new PolicyHistoryEntry(Version, WorkspaceKey(session), attempt.AttemptId, attempt.ProjectRevision,
            attempt.ObservedUtc,
            attempt.Mode is { } mode && Enum.IsDefined(mode) ? mode.ToString() : "Unknown",
            attempt.Profile is { } profile && Enum.IsDefined(profile) ? profile.ToString() : "Unknown",
            "None", "NotRun", "NotRun", attempt.Refusal, null, []));
    }

    internal static void RecordScalarPublication(StudioWorkspaceSession session,
        PreparedScalarPublication prepared, long projectRevision)
    {
        if (prepared.ConfirmedAttemptId is not { } attempt ||
            session.CSharpHlsProducerReceipt is not { } receipt ||
            !ReferenceEquals(receipt, prepared.Session.CSharpHlsProducerReceipt) ||
            !string.Equals(session.ProjectManifestSha256, receipt.ManifestSha256, StringComparison.OrdinalIgnoreCase))
            return;

        var root = session.CSharpHlsDesignIndex?.Roots.SingleOrDefault(item => item.RootId == receipt.DefaultRootId);
        if (root is not { RtlArtifactId: { } rtlId, RtlSha256: { } rtlSha, HwirArtifactId: { } hwirId,
            HwirSha256: { } hwirSha } || rtlId == hwirId || !ValidDigest(rtlSha) || !ValidDigest(hwirSha) ||
            !ValidDigest(receipt.ManifestSha256) ||
            !ContainsPin(session, rtlId, rtlSha) || !ContainsPin(session, hwirId, hwirSha))
            return;
        var provenance = new PolicyHistoryProvenance(receipt.DefaultRootId, receipt.RequestSha256, receipt.SnapshotSha256,
            receipt.ProducerImageSha256 ?? "", receipt.ProducerSourceSnapshotSha256 ?? "",
            Convert.ToHexStringLower(SHA256.HashData(prepared.ReceiptBytes.Span)));
        bool hasProvenance = ValidProvenance(provenance);
        Append(new PolicyHistoryEntry(hasProvenance ? 3 : 2,
            WorkspaceKey(session), attempt, projectRevision, prepared.ObservedUtc,
            "LegacyStrict", "Unknown", "Unknown", "CandidateOnly", "Unknown", "", rtlSha,
            [new(hwirId, hwirSha), new(rtlId, rtlSha)], receipt.ManifestSha256,
            hasProvenance ? provenance : null));
    }

    internal static void RecordBackendFailure(StudioWorkspaceSession session, StudioCSharpHlsBackendFailure failure,
        long projectRevision)
    {
        if (failure.Invocation == Guid.Empty || failure.SnapshotBinding != StudioCSharpHlsFailureSnapshotBinding.MatchedExpected ||
            failure.Publication != "NotRun" || failure.Verification != "NotRun" ||
            !ValidDigest(failure.RequestSha256) || !ValidDigest(failure.SnapshotSha256) ||
            failure.HwirSha256 is { } hwir && !ValidDigest(hwir) ||
            failure.CheckpointSha256 is { } checkpoint && !ValidDigest(checkpoint))
            return;
        Append(new PolicyHistoryEntry(failure.CheckpointSha256 is null ? 8 : 9,
            WorkspaceKey(session), failure.Invocation, projectRevision, DateTimeOffset.UtcNow,
            "LegacyStrict", "Unknown", "Unknown", "BackendFailed", "NotRun", "", null, [],
            BackendFailure: new(failure.RequestSha256, failure.SnapshotSha256, failure.HwirSha256, failure.CheckpointSha256)));
    }

    private static bool ContainsPin(StudioWorkspaceSession session, string artifactId, string sha256) =>
        session.Artifacts.Any(item => item.Artifact.Id == artifactId &&
            string.Equals(item.ActualSha256, sha256, StringComparison.OrdinalIgnoreCase));

    internal static void RecordScheduledPublication(StudioWorkspaceSession session,
        CSharpHlsAuthenticatedCommitEvidence commit, long projectRevision)
    {
        if (commit is not { ProcessExitCode: 0, OutputTruncated: false, PublicationClaimAttemptId: { } attempt } ||
            attempt == Guid.Empty || session.ScheduledCandidate is not
                { PublicationStatus: StudioCSharpHlsTransitionPublicationStatus.CandidateOnly,
                  EvidenceStatus: StudioCSharpHlsTransitionEvidenceStatus.ProvenancePinsMatched } result ||
            !string.Equals(session.ProjectManifestSha256, commit.ManifestSha256, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(result.RequestSha256, commit.RequestSha256, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(result.StdoutBytesSha256, commit.ResponseSha256, StringComparison.OrdinalIgnoreCase))
            return;

        PolicyHistoryEvidence[] pins = result.RtlSha256 is { } rtl
            ? [new("transition-design", result.HwirSha256), new("transition-rtl", rtl)]
            : [new("transition-design", result.HwirSha256)];
        if (!pins.All(pin => ValidDigest(pin.Sha256) && ContainsPin(session, pin.ArtifactId, pin.Sha256)))
            return;
        if (!ValidDigest(result.ProvenanceSha256) || !ContainsPin(session, "transition-provenance", result.ProvenanceSha256))
            return;
        Append(new PolicyHistoryEntry(6, WorkspaceKey(session), attempt, projectRevision, DateTimeOffset.UtcNow,
            "LegacyStrict", "Unknown", "Unknown", "CandidateOnly", "Unknown", "", pins[^1].Sha256,
            pins, commit.ManifestSha256, TransitionProvenanceSha256: result.ProvenanceSha256,
            HostPins: new(commit.RequestSha256.ToLowerInvariant(), commit.ResponseSha256.ToLowerInvariant())));
    }

    private static void Append(PolicyHistoryEntry entry)
    {
        string directory = DirectoryFor(entry.WorkspaceKey);
        EnsureLocal(directory);
        Directory.CreateDirectory(directory);
        EnsureLocal(directory);
        using var appendGate = new Mutex(false, "Local\\CircuitWeaveStudio.PolicyHistory." + entry.WorkspaceKey);
        try
        {
            if (!appendGate.WaitOne(TimeSpan.FromMilliseconds(250)))
                throw new IOException("The policy attempt history is busy.");
        }
        catch (AbandonedMutexException)
        {
            // The previous writer may have left a private temporary file. Only published entries count.
        }
        try { PublishEntry(directory, entry); }
        finally { appendGate.ReleaseMutex(); }
    }

    internal static void RecordPackedPublication(StudioWorkspaceSession session, CSharpHlsPackedRunPins run,
        CSharpHlsAuthenticatedCommitEvidence commit, long projectRevision)
    {
        if (commit is not { ProcessExitCode: 0, OutputTruncated: false, PublicationClaimAttemptId: { } attempt } ||
            attempt == Guid.Empty || run.HostExitCode != 0 ||
            !string.Equals(session.ProjectManifestSha256, commit.ManifestSha256, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(run.ManifestSha256, commit.ManifestSha256, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(run.RequestSha256, commit.RequestSha256, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(run.HostResponseSha256, commit.ResponseSha256, StringComparison.OrdinalIgnoreCase) ||
            PackedEvidence(session) is not { } pins)
            return;

        string? provenance = session.Artifacts.SingleOrDefault(item =>
            item.Artifact.Id == "transition-provenance" &&
            item.Artifact.Kind == CircuitWeave.Studio.Contracts.StudioArtifactKind.CandidateRunProvenance)?.ActualSha256;
        if (!ValidDigest(provenance)) return;
        Append(new PolicyHistoryEntry(7, WorkspaceKey(session), attempt, projectRevision, DateTimeOffset.UtcNow,
            "LegacyStrict", "Unknown", "Unknown", "CandidateOnly", "Unknown", "", pins[1].Sha256,
            pins, commit.ManifestSha256, TransitionProvenanceSha256: provenance,
            HostPins: new(commit.RequestSha256.ToLowerInvariant(), commit.ResponseSha256.ToLowerInvariant())));
    }

    internal static PolicyHistoryEvidence[]? PackedEvidence(StudioWorkspaceSession session)
    {
        if (!session.Artifacts.Any(item => item.Artifact.Id == "packed-transition") ||
            CompiledDesignCatalog.Project(session)?.Designs is not [var design] ||
            design.Hwir is not { ArtifactId: { } hwirId, RawSha256: { } hwirSha } ||
            design.Rtl is not { ArtifactId: { } rtlId, RawSha256: { } rtlSha } ||
            hwirId == rtlId || !ValidDigest(hwirSha) || !ValidDigest(rtlSha) ||
            !ContainsPin(session, hwirId, hwirSha) || !ContainsPin(session, rtlId, rtlSha))
            return null;
        return [new(hwirId, hwirSha), new(rtlId, rtlSha)];
    }

    private static void PublishEntry(string directory, PolicyHistoryEntry entry)
    {
        bool alreadyRecorded = false;
        foreach (string previous in EnumerateAttemptFiles(directory, entry.AttemptId))
        {
            PolicyHistoryEntry existing = ReadEntry(previous, entry.WorkspaceKey);
            if (existing.AttemptId == entry.AttemptId && existing.Refusal == entry.Refusal &&
                (entry.Refusal.Length == 0 || existing.ProjectRevision == entry.ProjectRevision) &&
                existing.Mode == entry.Mode && existing.Profile == entry.Profile &&
                string.Equals(existing.ManifestSha256, entry.ManifestSha256, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(existing.ImplementationSha256, entry.ImplementationSha256, StringComparison.OrdinalIgnoreCase) &&
                existing.Evidence.SequenceEqual(entry.Evidence) &&
                (existing.BackendFailure == entry.BackendFailure ||
                    existing.Version == 8 && entry.Version == 9 && entry.BackendFailure is { } backend &&
                    existing.BackendFailure == (backend with { CheckpointSha256 = null })) &&
                (existing.HostPins is null || existing.HostPins == entry.HostPins) &&
                (existing.TransitionProvenanceSha256 is null ||
                    string.Equals(existing.TransitionProvenanceSha256, entry.TransitionProvenanceSha256, StringComparison.OrdinalIgnoreCase)) &&
                (existing.Version < entry.Version || existing.Provenance == entry.Provenance))
            {
                if (alreadyRecorded)
                    throw new InvalidDataException("This policy attempt has multiple history entries.");
                alreadyRecorded = true;
                continue;
            }
            throw new InvalidDataException("This policy attempt already has a different history entry.");
        }
        if (alreadyRecorded) return;
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(entry);
        if (bytes.Length > MaximumEntryBytes) throw new InvalidDataException("Policy attempt history entry exceeds its limit.");
        string destination = Path.Combine(directory, FileName(entry));
        EnsureLocal(destination);
        string staging = Path.Combine(directory, "." + Guid.NewGuid().ToString("N") + ".tmp");
        bool ownsStaging = false;
        try
        {
            using (var stream = new FileStream(staging, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                4096, FileOptions.WriteThrough))
            {
                ownsStaging = true;
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
            }
            EnsureLocal(directory);
            File.Move(staging, destination, overwrite: false);
        }
        finally
        {
            if (ownsStaging && File.Exists(staging)) File.Delete(staging);
        }
    }

    internal static PolicyHistoryPage Read(StudioWorkspaceSession session, string? before,
        string? identity, CancellationToken token)
    {
        string key = WorkspaceKey(session);
        string directory = DirectoryFor(key);
        EnsureLocal(directory);
        if (!Directory.Exists(directory)) return new([], null, 0);

        var latest = new SortedSet<string>(StringComparer.Ordinal);
        Guid? attempt = Guid.TryParseExact(identity, "N", out Guid parsed) ? parsed : null;
        string? attemptSuffix = attempt is { } id ? "-" + id.ToString("N") + ".json" : null;
        int unavailable = 0;
        foreach (string file in Directory.EnumerateFiles(directory, "*.json"))
        {
            token.ThrowIfCancellationRequested();
            string name = Path.GetFileName(file);
            if (name.Length != 57)
            {
                unavailable++;
                continue;
            }
            if (attemptSuffix is not null && !name.EndsWith(attemptSuffix, StringComparison.Ordinal))
            {
                try { ReadEntry(file, key); }
                catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or JsonException)
                {
                    unavailable++;
                }
                continue;
            }
            if (before is not null && string.CompareOrdinal(name, before) >= 0)
                continue;
            if (identity is not null && attempt is null)
            {
                try
                {
                    if (!string.Equals(ReadEntry(file, key).ImplementationSha256, identity, StringComparison.OrdinalIgnoreCase))
                        continue;
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or JsonException)
                {
                    unavailable++;
                    continue;
                }
            }
            latest.Add(file);
            if (latest.Count > MaximumVisibleEntries + 1) latest.Remove(latest.Min!);
        }
        var entries = new List<PolicyHistoryEntry>(Math.Min(latest.Count, MaximumVisibleEntries));
        string? last = null;
        foreach (string path in latest.Reverse().Take(MaximumVisibleEntries))
        {
            token.ThrowIfCancellationRequested();
            last = Path.GetFileName(path);
            try
            {
                PolicyHistoryEntry entry = ReadEntry(path, key);
                if (attempt is { } expectedAttempt && entry.AttemptId != expectedAttempt ||
                    attempt is null && identity is not null &&
                    !string.Equals(entry.ImplementationSha256, identity, StringComparison.OrdinalIgnoreCase))
                {
                    unavailable++;
                    continue;
                }
                if (EnumerateAttemptFiles(directory, entry.AttemptId).Skip(1).Any())
                {
                    unavailable++;
                    continue;
                }
                entries.Add(entry);
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or JsonException)
            {
                unavailable++;
            }
        }
        return new(entries.AsReadOnly(), latest.Count > MaximumVisibleEntries ? last : null, unavailable);
    }

    private static IEnumerable<string> EnumerateAttemptFiles(string directory, Guid attemptId) =>
        Directory.EnumerateFiles(directory, "*-" + attemptId.ToString("N") + ".json");

    private static PolicyHistoryEntry ReadEntry(string path, string key)
    {
        EnsureLocal(path);
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length is < 1 or > MaximumEntryBytes)
            throw new InvalidDataException("Invalid policy attempt history entry size.");
        byte[] bytes = new byte[(int)stream.Length];
        stream.ReadExactly(bytes);
        if (stream.ReadByte() != -1) throw new InvalidDataException("Policy attempt history changed during read.");

        var entry = JsonSerializer.Deserialize<PolicyHistoryEntry>(bytes, RecordReaderOptions);
        if (entry is null || entry.WorkspaceKey != key ||
            entry.AttemptId == Guid.Empty || entry.ProjectRevision < 0 ||
            !(entry.Version is 6 or 7 ? ValidDigest(entry.TransitionProvenanceSha256) :
                entry.TransitionProvenanceSha256 is null && entry.HostPins is null) ||
            entry.HostPins is { } host && (!ValidDigest(host.RequestSha256) || !ValidDigest(host.ResponseSha256)) ||
            (entry.Version is not (8 or 9) && entry.BackendFailure is not null) ||
            !(entry.Version switch
            {
                Version => IsRefusal(entry),
                4 or 6 => IsScheduledPublication(entry),
                8 or 9 => IsBackendFailure(entry),
                _ => IsScalarPublication(entry)
            }) ||
            !Path.GetFileName(path).Equals(FileName(entry), StringComparison.Ordinal))
            throw new InvalidDataException("Policy attempt history entry differs from its stored identity.");
        return entry;
    }

    private static string FileName(PolicyHistoryEntry entry) =>
        entry.ObservedUtc.UtcTicks.ToString("D19", System.Globalization.CultureInfo.InvariantCulture) +
        "-" + entry.AttemptId.ToString("N") + ".json";

    private static bool IsRefusal(PolicyHistoryEntry entry) =>
        entry.ManifestSha256 is null && entry.Provenance is null &&
        entry.AppliedPolicy == "None" && entry.Compilation == "NotRun" && entry.Qualification == "NotRun" &&
        entry.Mode is "Unknown" or "Prototype" or "Engineering" or "Qualification" &&
        entry.Profile is "Unknown" or "Standard" or "ExtendedLocal" or "StrictIndependent" &&
        entry.Refusal is "InvalidPolicyRequest" or "PolicyProviderUnavailable" or "AppliedRunAuthorityUnavailable" &&
        entry.ImplementationSha256 is null && entry.Evidence is { Length: 0 };

    private static bool IsScalarPublication(PolicyHistoryEntry entry) =>
        (entry.Version is 2 or 5 or 7 && entry.Provenance is null ||
            entry.Version == 3 && entry.Provenance is { } provenance && ValidProvenance(provenance)) &&
        entry.Mode == "LegacyStrict" && entry.Profile == "Unknown" &&
        entry.AppliedPolicy == "Unknown" && entry.Compilation == "CandidateOnly" && entry.Qualification == "Unknown" &&
        entry.Refusal == "" && ValidDigest(entry.ManifestSha256) && ValidDigest(entry.ImplementationSha256) &&
        entry.Evidence is { Length: 2 } evidence &&
        evidence.All(pin => pin is { ArtifactId.Length: > 0 and <= 256 } && ValidDigest(pin.Sha256)) &&
        evidence[0].ArtifactId != evidence[1].ArtifactId && evidence[1].Sha256 == entry.ImplementationSha256;

    private static bool IsScheduledPublication(PolicyHistoryEntry entry) =>
        entry.Provenance is null && entry.Mode == "LegacyStrict" && entry.Profile == "Unknown" &&
        entry.AppliedPolicy == "Unknown" && entry.Compilation == "CandidateOnly" && entry.Qualification == "Unknown" &&
        entry.Refusal == "" && ValidDigest(entry.ManifestSha256) &&
        entry.Evidence is { Length: 1 or 2 } evidence &&
        evidence[0] is { ArtifactId: "transition-design" } &&
        (evidence.Length == 1 || evidence[1] is { ArtifactId: "transition-rtl" }) &&
        evidence.All(pin => ValidDigest(pin.Sha256)) && evidence[^1].Sha256 == entry.ImplementationSha256;

    private static bool ValidDigest(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigit);

    private static bool IsBackendFailure(PolicyHistoryEntry entry) =>
        entry.Mode == "LegacyStrict" && entry.Profile == "Unknown" && entry.AppliedPolicy == "Unknown" &&
        entry.Compilation == "BackendFailed" && entry.Qualification == "NotRun" && entry.Refusal == "" &&
        entry.ManifestSha256 is null && entry.Provenance is null && entry.ImplementationSha256 is null &&
        entry.Evidence is { Length: 0 } && entry.BackendFailure is { } failure &&
        ValidDigest(failure.RequestSha256) && ValidDigest(failure.SnapshotSha256) &&
        (entry.Version == 9 ? ValidDigest(failure.CheckpointSha256) : failure.CheckpointSha256 is null) &&
        (failure.PartialHwirSha256 is null || ValidDigest(failure.PartialHwirSha256));

    private static bool ValidProvenance(PolicyHistoryProvenance provenance) =>
        provenance.RootId is { Length: > 0 and <= 256 } && !provenance.RootId.Any(char.IsControl) &&
        ValidDigest(provenance.RequestSha256) && ValidDigest(provenance.SnapshotSha256) &&
        ValidDigest(provenance.ProducerImageSha256) && ValidDigest(provenance.ProducerSourceSnapshotSha256) &&
        ValidDigest(provenance.ProducerReceiptSha256);

    private static string WorkspaceKey(StudioWorkspaceSession session)
    {
        string path = Path.GetFullPath(session.ProjectPath).ToUpperInvariant();
        byte[] identity = JsonSerializer.SerializeToUtf8Bytes(new[] { session.Project.ProjectId, path });
        return Convert.ToHexStringLower(SHA256.HashData(identity));
    }

    private static string DirectoryFor(string key) =>
        Path.Combine(Path.GetDirectoryName(UiPreferenceStore.LocalPath)!, "policy-attempt-history-v1", key);

    private static void EnsureLocal(string path)
    {
        if (!UiPreferenceStore.NoLinksInExistingComponents(path))
            throw new InvalidDataException("Policy attempt history requires a local path without links.");
    }
}
