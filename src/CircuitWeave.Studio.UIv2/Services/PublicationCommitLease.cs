using System.Security.Cryptography;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.Model;
using CircuitWeave.Studio.Model.SecureArtifacts;

namespace CircuitWeave.Studio.UIv2.Services;

// The loader's Windows no-write/no-delete handles expire before UI delivery.
// Retain the verified pointer across dispatch and the synchronous state swap.
internal sealed class PublicationCommitLease : IDisposable
{
    private readonly List<IDisposable> _handles = [];

    public static Task<PublicationCommitLease> AcquireAsync(StudioWorkspaceSession session,
        bool preparedScalar, CancellationToken token) => Task.Run(async () =>
    {
        var lease = new PublicationCommitLease();
        try
        {
            var tree = StudioSecureFileTree.Open(Path.GetDirectoryName(session.ProjectPath)!);
            lease._handles.Add(tree);
            await PinAsync(tree, Path.GetFileName(session.ProjectPath), session.ProjectManifestSha256,
                StudioJson.MaxProjectBytes, null).ConfigureAwait(false);
            if (session.DesignCatalog is { DefaultDesign: { } key } catalog &&
                catalog.Find(key)?.RamRecordSha256 is { } recordSha)
            {
                var package = StudioSecureFileTree.Open(Path.GetDirectoryName(
                    Path.GetDirectoryName(session.ProjectPath)!)!);
                lease._handles.Add(package);
                await PinAsync(package, "variant.cw-ram", recordSha, 4 * 1024 * 1024, null)
                    .ConfigureAwait(false);
            }
            // Scalar admission may precede receipt persistence and approval. Check
            // the original bytes without re-parsing the publication or its graph.
            var selected = session.SelectedCSharpHlsRootId is { } id
                ? session.CSharpHlsDesignIndex?.Roots.Single(root => root.RootId == id)
                : null;
            foreach (var item in session.Artifacts)
            {
                if (!preparedScalar && item.Artifact.Id != selected?.HwirArtifactId &&
                    item.Artifact.Id != selected?.RtlArtifactId) continue;
                await PinAsync(tree, item.Artifact.RelativePath, item.ActualSha256, item.ActualSize,
                    item.ActualSize).ConfigureAwait(false);
            }
            token.ThrowIfCancellationRequested();
            return lease;

            async Task PinAsync(StudioSecureFileTree directory, string relativePath, string? expected, long maximum, long? size)
            {
                token.ThrowIfCancellationRequested();
                var file = directory.OpenRegularRead(relativePath);
                lease._handles.Add(file);
                if (expected is not { Length: 64 } || file.Length > maximum ||
                    (size.HasValue && file.Length != size.Value) ||
                    !Convert.ToHexString(await SHA256.HashDataAsync(file, token).ConfigureAwait(false))
                        .Equals(expected, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Publication changed before acceptance. Reload the current snapshot.");
            }
        }
        catch
        {
            lease.Dispose();
            throw;
        }
    }, token);

    public void Dispose()
    {
        List<Exception>? failures = null;
        for (int i = _handles.Count - 1; i >= 0; i--)
        {
            try { _handles[i].Dispose(); }
            catch (Exception error) { (failures ??= []).Add(error); }
        }
        _handles.Clear();
        if (failures is not null)
            throw new AggregateException("Publication handle cleanup failed.", failures);
    }
}
