using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Import;
using CircuitWeave.Studio.UIv2.Settings;
using CircuitWeave.Studio.UIv2.Services;

namespace CircuitWeave.Studio.UIv2.Evidence;

internal sealed record PolicyHistoryEvidence(string ArtifactId, string Sha256);
internal sealed record PolicyHistoryProvenance(string RootId, string RequestSha256, string SnapshotSha256,
    string ProducerImageSha256, string ProducerSourceSnapshotSha256, string ProducerReceiptSha256);

internal sealed record PolicyHistoryEntry(int Version, string WorkspaceKey, Guid AttemptId,
    long ProjectRevision, DateTimeOffset ObservedUtc, string Mode, string Profile, string AppliedPolicy,
    string Compilation, string Qualification, string Refusal, string? ImplementationSha256,
    PolicyHistoryEvidence[] Evidence, string? ManifestSha256 = null, PolicyHistoryProvenance? Provenance = null);

internal sealed record PolicyHistoryPage(IReadOnlyList<PolicyHistoryEntry> Entries, string? OlderThan, int UnavailableCount);

internal static class PolicyAttemptHistory
{
    private const int Version = 1;
    private const int MaximumEntryBytes = 16 * 1024;
    private const int MaximumVisibleEntries = 32;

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

    private static bool ContainsPin(StudioWorkspaceSession session, string artifactId, string sha256) =>
        session.Artifacts.Any(item => item.Artifact.Id == artifactId &&
            string.Equals(item.ActualSha256, sha256, StringComparison.OrdinalIgnoreCase));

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

    private static void PublishEntry(string directory, PolicyHistoryEntry entry)
    {
        foreach (string previous in Directory.EnumerateFiles(directory, "*-" + entry.AttemptId.ToString("N") + ".json"))
        {
            PolicyHistoryEntry existing = ReadEntry(previous, entry.WorkspaceKey);
            if (existing.AttemptId == entry.AttemptId && existing.Refusal == entry.Refusal &&
                existing.Mode == entry.Mode && existing.Profile == entry.Profile &&
                string.Equals(existing.ManifestSha256, entry.ManifestSha256, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(existing.ImplementationSha256, entry.ImplementationSha256, StringComparison.OrdinalIgnoreCase) &&
                existing.Evidence.SequenceEqual(entry.Evidence) &&
                (existing.Version < entry.Version || existing.Provenance == entry.Provenance))
                return;
            throw new InvalidDataException("This policy attempt already has a different history entry.");
        }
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
        CancellationToken token)
    {
        string key = WorkspaceKey(session);
        string directory = DirectoryFor(key);
        EnsureLocal(directory);
        if (!Directory.Exists(directory)) return new([], null, 0);

        var latest = new SortedSet<string>(StringComparer.Ordinal);
        foreach (string file in Directory.EnumerateFiles(directory, "*.json"))
        {
            token.ThrowIfCancellationRequested();
            string name = Path.GetFileName(file);
            if (name.Length != 57 || before is not null && string.CompareOrdinal(name, before) >= 0)
                continue;
            latest.Add(file);
            if (latest.Count > MaximumVisibleEntries + 1) latest.Remove(latest.Min!);
        }
        var entries = new List<PolicyHistoryEntry>(Math.Min(latest.Count, MaximumVisibleEntries));
        int unavailable = 0;
        string? last = null;
        foreach (string path in latest.Reverse().Take(MaximumVisibleEntries))
        {
            token.ThrowIfCancellationRequested();
            last = Path.GetFileName(path);
            try { entries.Add(ReadEntry(path, key)); }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or JsonException)
            {
                unavailable++;
            }
        }
        return new(entries.AsReadOnly(), latest.Count > MaximumVisibleEntries ? last : null, unavailable);
    }

    private static PolicyHistoryEntry ReadEntry(string path, string key)
    {
        EnsureLocal(path);
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length is < 1 or > MaximumEntryBytes)
            throw new InvalidDataException("Invalid policy attempt history entry size.");
        byte[] bytes = new byte[(int)stream.Length];
        stream.ReadExactly(bytes);
        if (stream.ReadByte() != -1) throw new InvalidDataException("Policy attempt history changed during read.");

        var entry = JsonSerializer.Deserialize<PolicyHistoryEntry>(bytes);
        if (entry is null || entry.WorkspaceKey != key ||
            entry.AttemptId == Guid.Empty || entry.ProjectRevision < 0 ||
            !(entry.Version == Version ? IsRefusal(entry) : IsScalarPublication(entry)) ||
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
        (entry.Version == 2 && entry.Provenance is null ||
            entry.Version == 3 && entry.Provenance is { } provenance && ValidProvenance(provenance)) &&
        entry.Mode == "LegacyStrict" && entry.Profile == "Unknown" &&
        entry.AppliedPolicy == "Unknown" && entry.Compilation == "CandidateOnly" && entry.Qualification == "Unknown" &&
        entry.Refusal == "" && ValidDigest(entry.ManifestSha256) && ValidDigest(entry.ImplementationSha256) &&
        entry.Evidence is { Length: 2 } evidence &&
        evidence.All(pin => pin is { ArtifactId.Length: > 0 and <= 256 } && ValidDigest(pin.Sha256)) &&
        evidence[0].ArtifactId != evidence[1].ArtifactId && evidence[1].Sha256 == entry.ImplementationSha256;

    private static bool ValidDigest(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigit);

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
