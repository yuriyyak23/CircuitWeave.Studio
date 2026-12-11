using CircuitWeave.Studio.Contracts;
using System.Text;
using System.Text.Json;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Navigation;

namespace CircuitWeave.Studio.UIv2.State;

public sealed record UiArtifactTabPreference(
    string ArtifactId, string Sha256, string ViewKind, bool Pinned);

/// <summary>Untrusted UI-only hints, never an admitted document identity or permission.</summary>
public sealed record UiLayoutProfile(
    int Version, string ProjectId, UiLayoutState Layout,
    IReadOnlyList<UiArtifactTabPreference> Artifacts,
    string? ActiveId, string? SecondaryId);

public static class UiLayoutStore
{
    private const int MaxBytes = 8_192;
    private static string PathName => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "CircuitWeaveStudio", "uiv2-documents-v1.json");

    public static string Serialize(UiLayoutProfile profile) =>
        JsonSerializer.Serialize(profile);

    public static UiLayoutProfile? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json) ||
            Encoding.UTF8.GetByteCount(json) > MaxBytes) return null;
        try
        {
            using JsonDocument doc = JsonDocument.Parse(json,
                new JsonDocumentOptions { MaxDepth = 7 });
            JsonElement root = doc.RootElement;
            if (!Exact(root, "Version", "ProjectId", "Layout",
                    "Artifacts", "ActiveId", "SecondaryId") ||
                !Exact(root.GetProperty("Layout"),
                    "ExplorerVisible", "InspectorVisible", "OutputVisible",
                    "ExplorerWidth", "InspectorWidth", "OutputHeight"))
                return null;
            JsonElement items = root.GetProperty("Artifacts");
            if (items.ValueKind != JsonValueKind.Array ||
                items.GetArrayLength() > ArtifactTabState.MaxTabs) return null;
            foreach (JsonElement item in items.EnumerateArray())
                if (!Exact(item, "ArtifactId", "Sha256", "ViewKind", "Pinned"))
                    return null;
            UiLayoutProfile? profile = JsonSerializer.Deserialize<UiLayoutProfile>(json);
            if (!IsValid(profile)) return null;
            return profile! with { Layout = profile.Layout.Normalize() };
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or
            ArgumentException or OverflowException)
        { return null; }
    }

    // The same validation applies to deserialized and directly supplied profiles.
    private static bool IsValid(UiLayoutProfile? profile)
    {
        if (profile is null || profile.Version != 1 ||
            profile.ProjectId is not { Length: > 0 and <= 128 } ||
            string.IsNullOrWhiteSpace(profile.ProjectId) ||
            profile.Artifacts is null || profile.Layout is null ||
            profile.Artifacts.Count > ArtifactTabState.MaxTabs)
            return false;
        HashSet<string> ids = new(StringComparer.Ordinal);
        foreach (UiArtifactTabPreference item in profile.Artifacts)
        {
            if (item is null || item.ArtifactId is not { Length: > 0 and <= 256 } ||
                string.IsNullOrWhiteSpace(item.ArtifactId) ||
                item.Sha256 is not { Length: 64 } || !item.Sha256.All(char.IsAsciiHexDigit) ||
                !Enum.TryParse(item.ViewKind, false, out StudioArtifactKind kind) ||
                !Enum.IsDefined(kind) || item.ViewKind != kind.ToString() ||
                !ids.Add(item.ArtifactId))
                return false;
        }
        return (profile.ActiveId is null || ids.Contains(profile.ActiveId)) &&
            (profile.SecondaryId is null || ids.Contains(profile.SecondaryId)) &&
            (profile.ActiveId is null || profile.ActiveId != profile.SecondaryId);
    }

    private static bool Exact(JsonElement value, params string[] names) =>
        value.ValueKind == JsonValueKind.Object &&
        value.EnumerateObject().Count() == names.Length &&
        names.All(n => value.EnumerateObject().Count(p => p.Name == n) == 1);

    public static UiLayoutProfile Capture(DocumentWorkspace docs, UiLayoutState layout) =>
        new(1, docs.ProjectId ?? "", layout.Normalize(),
            docs.Artifacts.Tabs.Select(t => new UiArtifactTabPreference(
                t.Key.ArtifactId, t.Key.Sha256, t.Key.ViewKind, t.Pinned)).ToArray(),
            docs.ActiveArtifact?.ArtifactId, docs.Artifacts.Secondary?.ArtifactId);

    /// <summary>
    /// Fail closed, all-or-nothing: every restored artifact must be re-admitted
    /// in the current accepted session at the NEW epoch. Nothing from disk is trusted.
    /// </summary>
    public static DocumentWorkspace Restore(
        DocumentWorkspace docs, StudioWorkspaceSession? session, UiLayoutProfile? profile)
    {
        StageTabKey stage = new(docs.ProjectId, docs.Revision, docs.Active);
        DocumentTabMruEntry current = DocumentTabMruEntry.ForStage(stage);
        DocumentWorkspace fallback = docs with
        {
            Artifacts = ArtifactTabState.Empty,
            DocumentMru = [current, .. docs.DocumentMru.Where(entry =>
                entry.Artifact is null && entry.Stage is { } key && key != stage &&
                key.IsCurrent(docs.ProjectId, docs.Revision) && docs.Tabs.Contains(key.View))
                .Distinct().Take(DocumentWorkspace.MaxTabs - 1)]
        };
        if (!IsValid(profile) || session is null || docs.Revision < 1 ||
            docs.ProjectId != session.Project.ProjectId ||
            profile!.ProjectId != docs.ProjectId) return fallback;
        DocumentWorkspace next = fallback;
        foreach (UiArtifactTabPreference saved in profile.Artifacts)
        {
            ArtifactDocumentIdentity key = new ArtifactDocumentIdentity(docs.ProjectId!, docs.Revision,
                saved.ArtifactId, saved.Sha256.ToLowerInvariant(), saved.ViewKind);
            if (!key.IsAdmitted(session, docs.Revision)) return fallback;
            int before = next.Artifacts.Tabs.Count;
            next = next.OpenArtifact(session, key);
            if (next.Artifacts.Tabs.Count != before + 1 || next.ActiveArtifact != key)
                return fallback;
            if (saved.Pinned) next = next.PinArtifact(key);
        }
        ArtifactDocumentIdentity? active = next.Artifacts.Tabs.Select(t => t.Key)
            .SingleOrDefault(x => x.ArtifactId == profile.ActiveId);
        if (profile.ActiveId is not null && active is null) return fallback;
        next = active is null
            ? next.Activate(next.Active)
            : next.ActivateArtifact(session, active);
        ArtifactDocumentIdentity? secondary = next.Artifacts.Tabs.Select(t => t.Key)
            .SingleOrDefault(x => x.ArtifactId == profile.SecondaryId);
        if (profile.SecondaryId is not null &&
            (secondary is null || secondary == active)) return fallback;
        return secondary is null ? next : next.ShowSecondaryArtifact(secondary);
    }

    public static UiLayoutProfile? Load()
    {
        try
        {
            string path = PathName;
            if (!SafePath(path) || !File.Exists(path)) return null;
            using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (stream.Length > MaxBytes) return null;
            // Do not allocate an unbounded string if a file grows after Length.
            byte[] buffer = new byte[MaxBytes + 1];
            int read = 0;
            while (read < buffer.Length)
            {
                int count = stream.Read(buffer, read, buffer.Length - read);
                if (count == 0) break;
                read += count;
            }
            if (read > MaxBytes) return null;
            int start = read >= 3 && buffer[0] == 0xef && buffer[1] == 0xbb && buffer[2] == 0xbf ? 3 : 0;
            return Parse(new UTF8Encoding(false, true).GetString(buffer, start, read - start));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
            ArgumentException or NotSupportedException or System.Security.SecurityException)
        { return null; }
    }

    public static bool TrySave(UiLayoutProfile profile)
    {
        string? temporary = null;
        bool ownsTemporary = false;
        try
        {
            if (!IsValid(profile)) return false;
            string json = Serialize(profile);
            if (Encoding.UTF8.GetByteCount(json) > MaxBytes || Parse(json) is null) return false;
            string path = PathName;
            string directory = Path.GetDirectoryName(path)!;
            if (!SafePath(path)) return false;
            Directory.CreateDirectory(directory);
            if (IsLink(directory) || IsLink(path)) return false;
            temporary = Path.Combine(directory,
                ".uiv2-docs-" + Guid.NewGuid().ToString("N") + ".tmp");
            using (FileStream stream = new(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                ownsTemporary = true;
                byte[] bytes = new UTF8Encoding(false, true).GetBytes(json);
                stream.Write(bytes);
            }
            if (!SafePath(path) || IsLink(temporary)) return false;
            File.Move(temporary, path, overwrite: true);
            temporary = null;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
            ArgumentException or NotSupportedException or System.Security.SecurityException or JsonException)
        { return false; }
        finally
        {
            if (ownsTemporary && temporary is not null)
                try { File.Delete(temporary); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
                    System.Security.SecurityException) { }
        }
    }

    private static bool SafePath(string path)
    {
        for (string? current = path; current is not null; current = Path.GetDirectoryName(current))
            if (IsLink(current)) return false;
        return true;
    }

    private static bool IsLink(string path)
    {
        try { return File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint); }
        catch (FileNotFoundException) { return false; }
        catch (DirectoryNotFoundException) { return false; }
    }
}
