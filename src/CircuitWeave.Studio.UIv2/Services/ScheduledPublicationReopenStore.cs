using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.Model.SecureArtifacts;
using CircuitWeave.Studio.UIv2.Settings;

namespace CircuitWeave.Studio.UIv2.Services;

/// <summary>Recovery context recorded by Studio after accepting a live producer publication.</summary>
internal static class ScheduledPublicationReopenStore
{
    private const int MaximumLocatorBytes = 128 * 1024;
    private const int MaximumIndexedLocators = 512;

    internal static async Task<CSharpHlsScheduledPublication?> ReadAsync(
        StudioWorkspaceSession session, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        string path = RecordPath(session.ProjectPath);
        FileStream stream;
        try
        {
            RequireRegularLocation(path);
            using StudioSecureFileTree store = StudioSecureFileTree.Open(Path.GetDirectoryName(path)!);
            stream = store.OpenRegularRead(Path.GetFileName(path));
        }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
        await using (stream)
            return await CSharpHlsScheduledReopen.ReadAsync(stream, token).ConfigureAwait(false);
    }

    internal static async Task SaveAsync(string publication,
        Func<Stream, CancellationToken, Task> write, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        string path = RecordPath(publication);
        byte[] locator = Encoding.UTF8.GetBytes(Path.GetFullPath(publication));
        if (locator.Length > MaximumLocatorBytes)
            throw new InvalidDataException("Scheduled publication path exceeds the local index limit.");
        await WriteAtomicallyAsync(path, write, token).ConfigureAwait(false);
        await WriteAtomicallyAsync(Path.ChangeExtension(path, ".path"),
            (stream, ct) => stream.WriteAsync(locator.AsMemory(), ct).AsTask(), token).ConfigureAwait(false);
    }

    internal static async Task<IReadOnlyList<string>> ReadSavedPathsAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        string directory = StoreDirectory();
        RequireUnlinkedParents(directory);
        if (!Directory.Exists(directory)) return [];

        using StudioSecureFileTree store = StudioSecureFileTree.Open(directory);
        List<string> paths = new List<string>();
        foreach (FileInfo locator in new DirectoryInfo(directory).EnumerateFiles("*.path")
            .Take(MaximumIndexedLocators).OrderByDescending(entry => entry.LastWriteTimeUtc))
        {
            token.ThrowIfCancellationRequested();
            try
            {
                await using FileStream stream = store.OpenRegularRead(locator.Name);
                if (stream.Length is < 1 or > MaximumLocatorBytes) continue;
                byte[] bytes = new byte[(int)stream.Length];
                await stream.ReadExactlyAsync(bytes, token).ConfigureAwait(false);
                if (stream.ReadByte() != -1) continue;
                string publication = new UTF8Encoding(false, true).GetString(bytes);
                if (!Path.IsPathFullyQualified(publication) ||
                    !string.Equals(Path.GetFileName(publication), "studio.project.json", StringComparison.OrdinalIgnoreCase))
                    continue;
                string record = RecordPath(publication);
                if (string.Equals(Path.GetFileNameWithoutExtension(locator.Name),
                    Path.GetFileNameWithoutExtension(record), StringComparison.Ordinal) && File.Exists(record))
                    paths.Add(publication);
            }
            catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or
                ArgumentException or NotSupportedException or System.Security.SecurityException)
            {
                // A missing or invalid locator cannot contribute a publication to discovery.
            }
        }
        return paths.AsReadOnly();
    }

    private static async Task WriteAtomicallyAsync(string path,
        Func<Stream, CancellationToken, Task> write, CancellationToken token)
    {
        string directory = Path.GetDirectoryName(path)!;
        RequireUnlinkedParents(directory);
        Directory.CreateDirectory(directory);
        RequireUnlinkedParents(directory);
        using StudioSecureFileTree store = StudioSecureFileTree.Open(directory);
        string pending = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".tmp");
        bool created = false;
        try
        {
            await using (FileStream stream = new(pending, FileMode.CreateNew, FileAccess.Write,
                FileShare.None, 64 * 1024, FileOptions.Asynchronous | FileOptions.WriteThrough))
            {
                created = true;
                await write(stream, token).ConfigureAwait(false);
                await stream.FlushAsync(token).ConfigureAwait(false);
                stream.Flush(flushToDisk: true);
            }
            token.ThrowIfCancellationRequested();
            File.Move(pending, path, overwrite: true);
        }
        finally { if (created) File.Delete(pending); }
    }

    private static string RecordPath(string publication)
    {
        string path = Path.GetFullPath(publication);
        if (OperatingSystem.IsWindows()) path = path.ToUpperInvariant();
        string key = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(path)));
        return Path.Combine(StoreDirectory(), key + ".bin");
    }

    private static string StoreDirectory()
    {
        string localPreferences = UiPreferenceStore.LocalPath;
        if (!Path.IsPathFullyQualified(localPreferences))
            throw new InvalidDataException("Studio local application state is unavailable.");
        string localState = Path.GetDirectoryName(localPreferences)!;
        return Path.Combine(localState, "scheduled-publications");
    }

    private static void RequireRegularLocation(string path)
    {
        RequireUnlinkedParents(Path.GetDirectoryName(path)!);
        if ((File.GetAttributes(path) & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0)
            throw new InvalidDataException("Scheduled publication recovery requires a regular local-state file.");
    }

    private static void RequireUnlinkedParents(string directory)
    {
        for (DirectoryInfo? parent = new(directory); parent is not null; parent = parent.Parent)
        {
            FileAttributes attributes;
            try { attributes = File.GetAttributes(parent.FullName); }
            catch (FileNotFoundException) { continue; }
            catch (DirectoryNotFoundException) { continue; }
            if ((attributes & FileAttributes.ReparsePoint) != 0 ||
                (attributes & FileAttributes.Directory) == 0)
                throw new InvalidDataException("Scheduled publication recovery requires an unlinked local-state directory.");
        }
    }
}
