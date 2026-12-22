using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Import;
using CircuitWeave.Studio.UIv2.Settings;

namespace CircuitWeave.Studio.UIv2.Evidence;

internal sealed record PolicyHistoryEvidence(string ArtifactId, string Sha256);

internal sealed record PolicyHistoryEntry(int Version, string WorkspaceKey, Guid AttemptId,
    long ProjectRevision, DateTimeOffset ObservedUtc, string Mode, string Profile, string AppliedPolicy,
    string Compilation, string Qualification, string Refusal, string? ImplementationSha256,
    PolicyHistoryEvidence[] Evidence);

internal static class PolicyAttemptHistory
{
    private const int Version = 1;
    private const int MaximumEntryBytes = 16 * 1024;
    private const int MaximumVisibleEntries = 32;

    internal static void RecordRefusal(StudioWorkspaceSession session, CSharpHlsBuildCoordinator.PolicyAttempt attempt)
    {
        if (attempt.Refusal is null) throw new ArgumentException("Expected a refused policy attempt.", nameof(attempt));
        string key = WorkspaceKey(session);
        string directory = DirectoryFor(key);
        EnsureLocal(directory);
        Directory.CreateDirectory(directory);
        EnsureLocal(directory);

        var entry = new PolicyHistoryEntry(Version, key, attempt.AttemptId, attempt.ProjectRevision,
            attempt.ObservedUtc,
            attempt.Mode is { } mode && Enum.IsDefined(mode) ? mode.ToString() : "Unknown",
            attempt.Profile is { } profile && Enum.IsDefined(profile) ? profile.ToString() : "Unknown",
            "None", "NotRun", "NotRun", attempt.Refusal, null, []);
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(entry);
        if (bytes.Length > MaximumEntryBytes) throw new InvalidDataException("Policy attempt history entry exceeds its limit.");
        string name = entry.ObservedUtc.UtcTicks.ToString("D19", System.Globalization.CultureInfo.InvariantCulture) +
            "-" + entry.AttemptId.ToString("N") + ".json";
        string destination = Path.Combine(directory, name);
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
            try { File.Move(staging, destination, overwrite: false); }
            catch (IOException) when (File.Exists(destination) && SameEntry(destination, bytes)) { }
        }
        finally
        {
            if (ownsStaging && File.Exists(staging)) File.Delete(staging);
        }
    }

    private static bool SameEntry(string path, ReadOnlySpan<byte> expected)
    {
        EnsureLocal(path);
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length != expected.Length) return false;
        byte[] bytes = new byte[expected.Length];
        stream.ReadExactly(bytes);
        return stream.ReadByte() == -1 && bytes.AsSpan().SequenceEqual(expected);
    }

    internal static IReadOnlyList<PolicyHistoryEntry> Read(StudioWorkspaceSession session)
    {
        string key = WorkspaceKey(session);
        string directory = DirectoryFor(key);
        EnsureLocal(directory);
        if (!Directory.Exists(directory)) return [];

        var latest = new SortedSet<string>(StringComparer.Ordinal);
        foreach (string file in Directory.EnumerateFiles(directory, "*.json"))
        {
            if (Path.GetFileName(file).Length != 57) continue;
            latest.Add(file);
            if (latest.Count > MaximumVisibleEntries) latest.Remove(latest.Min!);
        }
        var entries = new List<PolicyHistoryEntry>(latest.Count);
        foreach (string path in latest.Reverse())
        {
            EnsureLocal(path);
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (stream.Length is < 1 or > MaximumEntryBytes)
                throw new InvalidDataException("Invalid policy attempt history entry size.");
            byte[] bytes = new byte[(int)stream.Length];
            stream.ReadExactly(bytes);
            if (stream.ReadByte() != -1) throw new InvalidDataException("Policy attempt history changed during read.");

            PolicyHistoryEntry? entry;
            try { entry = JsonSerializer.Deserialize<PolicyHistoryEntry>(bytes); }
            catch (JsonException ex) { throw new InvalidDataException("Invalid policy attempt history entry.", ex); }
            if (entry is null || entry.Version != Version || entry.WorkspaceKey != key ||
                entry.AttemptId == Guid.Empty || entry.ProjectRevision < 0 ||
                entry.AppliedPolicy != "None" || entry.Compilation != "NotRun" || entry.Qualification != "NotRun" ||
                entry.Mode is not ("Unknown" or "Prototype" or "Engineering" or "Qualification") ||
                entry.Profile is not ("Unknown" or "Standard" or "ExtendedLocal" or "StrictIndependent") ||
                entry.Refusal is not ("InvalidPolicyRequest" or "PolicyProviderUnavailable" or "AppliedRunAuthorityUnavailable") ||
                entry.ImplementationSha256 is not null || entry.Evidence is not { Length: 0 } ||
                !Path.GetFileName(path).Equals(
                    entry.ObservedUtc.UtcTicks.ToString("D19", System.Globalization.CultureInfo.InvariantCulture) +
                    "-" + entry.AttemptId.ToString("N") + ".json", StringComparison.Ordinal))
                throw new InvalidDataException("Policy attempt history entry differs from its stored identity.");
            entries.Add(entry);
        }
        return entries.AsReadOnly();
    }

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
