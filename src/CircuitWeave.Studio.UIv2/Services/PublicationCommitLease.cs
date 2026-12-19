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
    private CancellationTokenRegistration _pending;
    private int _released;

    // While delivery is queued the operation owns cleanup, including shutdown
    // with an abandoned continuation. Once claimed, only the UI scope releases
    // handles. Cancellation must never unlock a file during the state swap.
    public void Claim(CancellationToken token)
    {
        _pending.Dispose();
        token.ThrowIfCancellationRequested();
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _released) != 0, this);
    }

    public static Task<PublicationCommitLease> AcquireAsync(StudioWorkspaceSession session,
        CancellationToken token) => Task.Run(async () =>
    {
        var lease = new PublicationCommitLease();
        try
        {
            token.ThrowIfCancellationRequested();
            var directories = new Dictionary<string, StudioSecureFileTree>(StringComparer.Ordinal);
            StudioSecureFileTree HoldDirectory(string path)
            {
                if (directories.TryGetValue(path, out var existing)) return existing;
                token.ThrowIfCancellationRequested();
                // OpenRegularRead releases intermediate directory handles. Retain
                // each ancestor first so a rename cannot redirect a descendant.
                var missing = new Stack<string>();
                for (string? current = path; current is not null && !Path.EndsInDirectorySeparator(current)
                    && !directories.ContainsKey(current); current = Path.GetDirectoryName(current))
                    missing.Push(current);
                while (missing.TryPop(out string? component))
                {
                    token.ThrowIfCancellationRequested();
                    var opened = StudioSecureFileTree.Open(component);
                    lease._handles.Add(opened);
                    directories.Add(component, opened);
                }
                return directories[path];
            }
            var tree = HoldDirectory(Path.GetDirectoryName(session.ProjectPath)!);
            lease._handles.Add(await StudioWorkspaceLoader.HoldManifestAsync(tree, session, token).ConfigureAwait(false));
            if (session.DesignCatalog is { DefaultDesign: { } key } catalog &&
                catalog.Find(key) is { RamRecordSha256: { } recordSha, RamArchitecture: { } ram } design)
            {
                var package = HoldDirectory(Path.GetDirectoryName(
                    Path.GetDirectoryName(session.ProjectPath)!)!);
                await PinAsync(package, "variant.cw-ram", recordSha, 4 * 1024 * 1024, null)
                    .ConfigureAwait(false);
                await PinAsync(package, "request.json", ram.RequestSha256,
                    ToolProviders.External.CSharpHlsProducerHost.MaximumRequestBytes, null).ConfigureAwait(false);
                if (design.RankedReportSha256 is { } report)
                    await PinAsync(package, "ranked-report.json", report, 8 * 1024 * 1024, null)
                        .ConfigureAwait(false);
            }
            // The accepted session also exposes bindings, evidence and previews,
            // including publications without a selected C# root.
            foreach (var item in session.Artifacts)
            {
                HoldDirectory(Path.GetDirectoryName(item.AbsolutePath)!);
                await PinAsync(tree, item.Artifact.RelativePath, item.ActualSha256, item.ActualSize,
                    item.ActualSize).ConfigureAwait(false);
            }
            token.ThrowIfCancellationRequested();
            lease._pending = token.UnsafeRegister(static state =>
                ((PublicationCommitLease)state!).Release(), lease);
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
        _pending.Dispose();
        Release();
    }

    private void Release()
    {
        if (Interlocked.Exchange(ref _released, 1) != 0) return;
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
