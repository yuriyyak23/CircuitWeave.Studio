using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.WinUI.Components;

/// <summary>
/// Versioned, bounded LOCAL UI preferences. The only file accessed is a fixed
/// application preference under LocalApplicationData; no JSON path/URI is opened.
/// Nothing from the preference becomes a published artifact or execution request.
/// </summary>
internal sealed record WorkbenchInspectedArtifact(StudioArtifactKind Kind, string Sha256);

internal static class WorkbenchLayoutStore
{
    internal const int Version = 1;
    internal const int MaxBytes = 65_536;
    // Keep old filename for read-only migration of existing v1 preferences.
    private const string FileName = "ux02-layout-v1.json";
    private const string SnapshotsDirectory = "ux02-layout-v1";

    internal static string SnapshotStamp(StudioWorkspaceSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        List<string> values = new List<string> {
            session.ProjectPath, session.Project.ProjectId, session.Graph.SnapshotId,
            session.Graph.TopModuleId,
            session.Graph.Provenance?.HwirDigest ?? "",
            session.Graph.Provenance?.SourceDigest ?? ""
        };
        // The digest of every admitted artifact, not the display name, scopes
        // restoration and selection to exactly the inspected publication bytes.
        foreach (StudioArtifactInspection? a in session.Artifacts.OrderBy(a => a.Artifact.Id, StringComparer.Ordinal))
        {
            values.Add(a.Artifact.Id);
            values.Add(a.ActualSha256);
            values.Add(a.ActualSize.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        byte[] bytes = Encoding.UTF8.GetBytes(string.Join("\u001f", values.Select(s => s.Length + ":" + s)));
        return Convert.ToHexString(SHA256.HashData(bytes));
    }

    internal static string Serialize(WorkbenchDocuments state)
    {
        var dto = new
        {
            version = Version,
            workspace = state.WorkspaceIdentity,
            tabs = state.Tabs.Select(t => new
            {
                view = t.Key.ViewKind, artifact = t.Key.ArtifactId,
                sha256 = t.Key.ArtifactSha256, pinned = t.Pinned
            }).ToArray(),
            active = state.Tabs.ToList().FindIndex(t => t.Key == state.Active),
            secondary = state.IsSplit ? state.Tabs.ToList().FindIndex(t => t.Key == state.Secondary) : -1,
            favorites = state.Favorites.Where(k => k.IsCurrent(
                    state.WorkspaceIdentity, state.SnapshotRevision))
                .Take(WorkbenchDocuments.MaxFavorites)
                .Select(k => new {
                    view = k.ViewKind, artifact = k.ArtifactId,
                    sha256 = k.ArtifactSha256, selection = k.SelectionId
                }).ToArray(),
            recent = state.Recent.Where(k => k.ArtifactId is null && k.SelectionId is null)
                .Select(k => k.ViewKind).Take(WorkbenchDocuments.MaxHistory).ToArray()
        };
        return JsonSerializer.Serialize(dto);
    }

    /// <summary>
    /// Return null unless ALL identities pass validation. No selection, history,
    /// cross-project favorites or arbitrary persisted commands are restored.
    /// </summary>
    internal static WorkbenchDocuments? Parse(
        string? json, string workspace, long revision,
        IReadOnlyDictionary<string, WorkbenchInspectedArtifact> inspectedArtifacts,
        IReadOnlySet<string>? admittedNodeIds = null)
    {
        if (string.IsNullOrEmpty(json) || Encoding.UTF8.GetByteCount(json) > MaxBytes)
            return null;
        try
        {
            using JsonDocument document = JsonDocument.Parse(json,
                new JsonDocumentOptions { MaxDepth = 8 });
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !ExactProperties(root, "version", "workspace", "tabs", "active", "secondary", "favorites", "recent") ||
                root.GetProperty("version").GetInt32() != Version ||
                !string.Equals(root.GetProperty("workspace").GetString(), workspace,
                    StringComparison.Ordinal))
                return null;

            JsonElement raw = root.GetProperty("tabs");
            if (raw.ValueKind != JsonValueKind.Array ||
                raw.GetArrayLength() is < 1 or > WorkbenchDocuments.MaxTabs)
                return null;
            List<WorkbenchDocument> tabs = new List<WorkbenchDocument>();
            foreach (JsonElement item in raw.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object ||
                    !ExactProperties(item, "view", "artifact", "sha256", "pinned"))
                    return null;
                string? view = item.GetProperty("view").GetString();
                string? artifact = item.GetProperty("artifact").ValueKind == JsonValueKind.Null
                    ? null : item.GetProperty("artifact").GetString();
                string? sha = item.GetProperty("sha256").ValueKind == JsonValueKind.Null
                    ? null : item.GetProperty("sha256").GetString();
                if (view is null || (artifact is not null &&
                    (!inspectedArtifacts.TryGetValue(artifact, out WorkbenchInspectedArtifact? admitted) ||
                     !WorkbenchArtifactViews.IsCompatible(view, admitted.Kind) ||
                     !string.Equals(sha, admitted.Sha256, StringComparison.OrdinalIgnoreCase))))
                    return null;
                WorkbenchDocumentKey key = new WorkbenchDocumentKey(view, workspace, revision,
                    artifact, sha?.ToLowerInvariant());
                if (!key.IsCurrent(workspace, revision) || tabs.Any(t => t.Key == key))
                    return null;
                tabs.Add(new(key, item.GetProperty("pinned").GetBoolean()));
            }
            int active = root.GetProperty("active").GetInt32();
            int secondary = root.GetProperty("secondary").GetInt32();
            if (active < 0 || active >= tabs.Count ||
                secondary < -1 || secondary >= tabs.Count || active == secondary)
                return null;
            WorkbenchDocumentKey[] ReadFavorites(JsonElement values)
            {
                if (values.ValueKind != JsonValueKind.Array ||
                    values.GetArrayLength() > WorkbenchDocuments.MaxFavorites)
                    throw new JsonException("Invalid favorites list size");
                List<WorkbenchDocumentKey> found = new List<WorkbenchDocumentKey>();
                foreach (JsonElement item in values.EnumerateArray())
                {
                    string? view;
                    string? artifact = null;
                    string? sha = null;
                    string? selection = null;
                    if (item.ValueKind == JsonValueKind.String)
                    {
                        // Read-only backward compatibility with existing v1
                        // preferences; never reinterpret a string as an object ID.
                        view = item.GetString();
                    }
                    else if (item.ValueKind == JsonValueKind.Object &&
                        ExactProperties(item, "view", "artifact", "sha256", "selection"))
                    {
                        view = item.GetProperty("view").GetString();
                        artifact = item.GetProperty("artifact").ValueKind == JsonValueKind.Null
                            ? null : item.GetProperty("artifact").GetString();
                        sha = item.GetProperty("sha256").ValueKind == JsonValueKind.Null
                            ? null : item.GetProperty("sha256").GetString();
                        selection = item.GetProperty("selection").ValueKind == JsonValueKind.Null
                            ? null : item.GetProperty("selection").GetString();
                    }
                    else throw new JsonException("Invalid favorite entry");
                    WorkbenchDocumentKey key = new WorkbenchDocumentKey(view ?? "", workspace, revision,
                        artifact, sha?.ToLowerInvariant(), selection);
                    if (!key.IsCurrent(workspace, revision))
                        throw new JsonException("Invalid favorite key");
                    // An exact object favorite is never degraded into a
                    // same-name view favorite. Without admitted identity it is
                    // discarded, not navigated.
                    if (selection is not null &&
                        (admittedNodeIds is null || !admittedNodeIds.Contains(selection)))
                        continue;
                    if (artifact is not null &&
                        (!inspectedArtifacts.TryGetValue(artifact, out WorkbenchInspectedArtifact? inspected) ||
                         !WorkbenchArtifactViews.IsCompatible(key.ViewKind, inspected.Kind) ||
                         !string.Equals(key.ArtifactSha256, inspected.Sha256,
                             StringComparison.OrdinalIgnoreCase)))
                        continue;
                    if (!found.Contains(key)) found.Add(key);
                }
                return found.ToArray();
            }

            static WorkbenchDocumentKey[] ReadRecent(
                JsonElement values, string identity, long expectedRevision)
            {
                if (values.ValueKind != JsonValueKind.Array ||
                    values.GetArrayLength() > WorkbenchDocuments.MaxHistory)
                    throw new JsonException("Invalid recent list size");
                List<WorkbenchDocumentKey> found = new List<WorkbenchDocumentKey>();
                foreach (JsonElement item in values.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.String ||
                        item.GetString() is not { } view ||
                        !WorkbenchNavigation.AvailablePanels.Contains(view, StringComparer.Ordinal))
                        throw new JsonException("Invalid recent view ID");
                    WorkbenchDocumentKey key = new WorkbenchDocumentKey(view, identity, expectedRevision);
                    if (!found.Contains(key)) found.Add(key);
                }
                return found.ToArray();
            }

            WorkbenchDocumentKey[] favorites = ReadFavorites(root.GetProperty("favorites"));
            WorkbenchDocumentKey[] recent = ReadRecent(root.GetProperty("recent"), workspace, revision);
            return new(workspace, revision, tabs.ToArray(), tabs[active].Key,
                secondary >= 0 ? tabs[secondary].Key : null, secondary >= 0,
                [], [], [tabs[active].Key], recent, favorites);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException
            or KeyNotFoundException or ArgumentException or FormatException or OverflowException)
        {
            return null;
        }
    }

    private static bool ExactProperties(JsonElement element, params string[] expected) =>
        element.EnumerateObject().Select(p => p.Name).OrderBy(s => s, StringComparer.Ordinal)
            .SequenceEqual(expected.OrderBy(s => s, StringComparer.Ordinal), StringComparer.Ordinal);


    /// <summary>Only a 64-digit SHA256 admitted by the current session becomes a filename.</summary>
    internal static string? ScopedPreferencePath(string? stamp)
    {
        if (stamp is not { Length: 64 } || !stamp.All(char.IsAsciiHexDigit)) return null;
        return Path.Combine(PreferenceDirectory(), SnapshotsDirectory,
            stamp.ToLowerInvariant() + ".json");
    }

    private static bool IsSafeFolder(string path) =>
        !Directory.Exists(path) ||
        !File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint);

    private static string? ReadBounded(string file)
    {
        FileInfo info = new FileInfo(file);
        if (!info.Exists || info.Length is <= 0 or > MaxBytes ||
            info.Attributes.HasFlag(FileAttributes.ReparsePoint)) return null;

        // FileInfo.Length is not a security limit: a concurrent edit can grow
        // a preference after stat. Read at most MaxBytes + 1, then fail closed.
        using FileStream stream = new FileStream(file, FileMode.Open, FileAccess.Read,
            FileShare.Read, 4096, FileOptions.SequentialScan);
        byte[] data = new byte[MaxBytes + 1];
        int count = 0;
        while (count < data.Length)
        {
            int read = stream.Read(data, count, data.Length - count);
            if (read == 0) break;
            count += read;
        }
        if (count == 0 || count > MaxBytes) return null;
        // Legacy File.WriteAllText(..., Encoding.UTF8) may have emitted a BOM.
        // Strip only the canonical UTF-8 BOM and reject invalid sequences.
        int offset = count >= 3 && data[0] == 0xEF && data[1] == 0xBB &&
            data[2] == 0xBF ? 3 : 0;
        return new UTF8Encoding(false, true).GetString(data, offset, count - offset);
    }

    internal static WorkbenchDocuments? TryLoad(
        string stamp, long revision, StudioWorkspaceSession session)
    {
        string? scoped = ScopedPreferencePath(stamp);
        if (scoped is null) return null;
        try
        {
            string baseDir = PreferenceDirectory();
            string snapDir = Path.Combine(baseDir, SnapshotsDirectory);
            if (!IsSafeFolder(baseDir) || !IsSafeFolder(snapDir)) return null;
            // Backward-compatibility: a legacy single-file preference is read
            // only if its embedded workspace exactly matches this accepted stamp.
            // A later save always writes the snapshot-specific location.
            string? text = ReadBounded(scoped) ?? ReadBounded(Path.Combine(baseDir, FileName));
            if (text is null) return null;
            Dictionary<string, WorkbenchInspectedArtifact> admitted = session.Artifacts.ToDictionary(a => a.Artifact.Id,
                a => new WorkbenchInspectedArtifact(a.Artifact.Kind, a.ActualSha256),
                StringComparer.Ordinal);
            return Parse(text, stamp, revision, admitted,
                session.Graph.Nodes.Select(n => n.Id).ToHashSet(StringComparer.Ordinal));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
            or ArgumentException or NotSupportedException or DecoderFallbackException
            or System.Security.SecurityException)
        { return null; }
    }

    internal static bool TrySave(WorkbenchDocuments state)
    {
        string? file = ScopedPreferencePath(state.WorkspaceIdentity);
        if (file is null) return false;
        try
        {
            string baseDir = PreferenceDirectory();
            string snapDir = Path.Combine(baseDir, SnapshotsDirectory);
            if (!IsSafeFolder(baseDir) || !IsSafeFolder(snapDir)) return false;
            Directory.CreateDirectory(snapDir);
            if (!IsSafeFolder(baseDir) || !IsSafeFolder(snapDir) ||
                File.Exists(file) && File.GetAttributes(file).HasFlag(FileAttributes.ReparsePoint))
                return false;
            string json = Serialize(state);
            if (Encoding.UTF8.GetByteCount(json) > MaxBytes) return false;
            // Preference-only I/O from an effect, never from Render or a restore
            // callback. No publication, HDL, HWIR, evidence or tool state is written.
            File.WriteAllText(file, json, new UTF8Encoding(false, true));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
            or ArgumentException or NotSupportedException or System.Security.SecurityException)
        { return false; }
    }

    private static string PreferenceDirectory() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "CircuitWeaveStudio");
}
