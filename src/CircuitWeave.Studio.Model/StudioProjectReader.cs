using System.Text.Json;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Model;

/// <summary>Reads only bounded, declarative project JSON; never executes project metadata.</summary>
public sealed class JsonStudioProjectReader : IStudioProjectReader
{
    public async Task<StudioLoadResult<StudioProjectManifest>> ReadAsync(
        string projectPath, CancellationToken cancellationToken = default)
    {
        try
        {
            return ReadCaptured(await ReadBoundedAsync(projectPath, StudioJson.MaxProjectBytes, cancellationToken)
                .ConfigureAwait(false), cancellationToken);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
            or InvalidDataException or ArgumentException or NotSupportedException)
        {
            return new(null, ex.Message);
        }
    }

    public StudioLoadResult<StudioProjectManifest> ReadCaptured(
        ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken = default)
    {
        try
        {
            StudioProjectManifest project = StudioJson.DeserializeStrict<StudioProjectManifest>(bytes, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);
            int count = 0;
            foreach (StudioArtifactReference? artifact in project.Artifacts)
            {
                if ((++count & 1023) == 0) cancellationToken.ThrowIfCancellationRequested();
                if (artifact is null || !ids.Add(artifact.Id))
                    return new(null, "Duplicate or missing artifact ID.");
            }
            if (project.DefaultGraphArtifactId is not null &&
                !project.Artifacts.Any(a => a.Id == project.DefaultGraphArtifactId &&
                                            a.Kind == StudioArtifactKind.HardwareIr))
                return new(null, "Default graph artifact is not an HWIR artifact.");
            return new(project, null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException
            or InvalidDataException or ArgumentException or NotSupportedException)
        {
            return new(null, ex.Message);
        }
    }

    internal static async Task<byte[]> ReadBoundedAsync(
        string path, int limit, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        FileInfo file = new FileInfo(path);
        if (!file.Exists || file.Length <= 0 || file.Length > limit)
            throw new InvalidDataException($"Studio metadata absent or exceeds {limit} bytes.");
        await using FileStream stream = file.OpenRead();
        // Recheck after reading: a file may change between FileInfo and OpenRead.
        using MemoryStream buffer = new MemoryStream();
        byte[] chunk = new byte[64 * 1024];
        int read;
        while ((read = await stream.ReadAsync(chunk.AsMemory(), cancellationToken)) != 0)
        {
            if (buffer.Length + read > limit)
                throw new InvalidDataException("Studio metadata grew beyond its byte limit.");
            await buffer.WriteAsync(chunk.AsMemory(0, read), cancellationToken);
        }
        return buffer.ToArray();
    }
}

public sealed class JsonStudioGraphReader : IStudioGraphReader
{
    public async Task<StudioLoadResult<StudioGraphSnapshot>> ReadAsync(
        string graphPath, CancellationToken cancellationToken = default)
    {
        try
        {
            StudioGraphSnapshot graph = StudioJson.DeserializeStrict<StudioGraphSnapshot>(
                await JsonStudioProjectReader.ReadBoundedAsync(
                    graphPath, StudioJson.MaxGraphBytes, cancellationToken), cancellationToken);
            IReadOnlyList<string> errors = StudioSnapshotValidator.Validate(graph, cancellationToken);
            return errors.Count == 0 ? new(graph, null) : new(null, string.Join("; ", errors));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException
            or InvalidDataException or ArgumentException or NotSupportedException)
        {
            return new(null, ex.Message);
        }
    }
}
