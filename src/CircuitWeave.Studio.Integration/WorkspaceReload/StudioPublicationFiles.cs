using System.Security.Cryptography;
using CircuitWeave.Studio.Model.SecureArtifacts;

namespace CircuitWeave.Studio.Integration;

/// <summary>Holds the exact loader snapshot through delivery. Never reused across operations.</summary>
public sealed class StudioPublicationFiles : IDisposable
{
    private readonly List<IDisposable> _handles = [];
    private StudioPublicationFiles() { }

    public static async Task<StudioPublicationFiles> HoldAsync(StudioWorkspaceSession session, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!StudioWorkspaceLoader.MatchesAdmission(session))
            throw new InvalidDataException("Publication or selected root differs from loader admission.");
        StudioPublicationFiles lease = new StudioPublicationFiles();
        try
        {
            byte[] buffer = new byte[64 * 1024];
            Dictionary<string, StudioSecureFileTree> directories = new Dictionary<string, StudioSecureFileTree>(StringComparer.Ordinal);
            StudioSecureFileTree HoldDirectory(string path)
            {
                if (directories.TryGetValue(path, out StudioSecureFileTree? existing)) return existing;
                token.ThrowIfCancellationRequested();
                // OpenRegularRead releases intermediate directory handles. Retain
                // each ancestor first so a rename cannot redirect a descendant.
                Stack<string> missing = new Stack<string>();
                for (string? current = path; current is not null && !Path.EndsInDirectorySeparator(current)
                    && !directories.ContainsKey(current); current = Path.GetDirectoryName(current))
                    missing.Push(current);
                while (missing.TryPop(out string? component))
                {
                    token.ThrowIfCancellationRequested();
                    StudioSecureFileTree opened = StudioSecureFileTree.Open(component);
                    lease._handles.Add(opened);
                    directories.Add(component, opened);
                }
                if (!directories.TryGetValue(path, out StudioSecureFileTree? held))
                {
                    held = StudioSecureFileTree.Open(path);
                    lease._handles.Add(held);
                    directories.Add(path, held);
                }
                return held;
            }
            StudioSecureFileTree tree = HoldDirectory(Path.GetDirectoryName(session.ProjectPath)!);
            lease._handles.Add(await StudioWorkspaceLoader.HoldManifestAsync(tree, session, token).ConfigureAwait(false));
            if (session.DesignCatalog is { DefaultDesign: { } key } catalog &&
                catalog.Find(key) is { RamRecordSha256: { } recordSha, RamArchitecture: { } ram } design)
            {
                StudioSecureFileTree package = HoldDirectory(Path.GetDirectoryName(
                    Path.GetDirectoryName(session.ProjectPath)!)!);
                await PinAsync(package, "variant.cw-ram", recordSha, 4 * 1024 * 1024, null)
                    .ConfigureAwait(false);
                await PinAsync(package, "request.json", ram.RequestSha256,
                    StudioCSharpHlsRequestCaptureScope.MaximumRequestBytes, null).ConfigureAwait(false);
                // Only checkpoints actually read and validated from the local
                // package by the provider belong here. HB-owned checkpoints
                // have a separate authority and must not be inferred from paths.
                foreach (string checkpoint in design.RamValidatedLocalCheckpointSha256s)
                {
                    if (checkpoint is not { Length: 64 } || !checkpoint.All(char.IsAsciiHexDigitLower))
                        throw new InvalidDataException("Invalid admitted RAM checkpoint pin.");
                    await PinAsync(package, checkpoint + ".cw-stage", checkpoint, 64 * 1024 * 1024, null)
                        .ConfigureAwait(false);
                }
                if (design.RankedReportSha256 is { } report)
                    await PinAsync(package, "ranked-report.json", report, 8 * 1024 * 1024, null)
                        .ConfigureAwait(false);
                if (design.RamFoldedParentReportSha256 is { } foldedParentReport)
                    await PinAsync(package, "structural-report.json", foldedParentReport, 8 * 1024 * 1024, null)
                        .ConfigureAwait(false);
            }
            // The accepted session also exposes bindings, evidence and previews,
            // including publications without a selected C# root.
            foreach (StudioArtifactInspection item in session.Artifacts)
            {
                HoldDirectory(Path.GetDirectoryName(item.AbsolutePath)!);
                await PinAsync(tree, item.Artifact.RelativePath, item.ActualSha256, item.ActualSize,
                    item.ActualSize).ConfigureAwait(false);
            }
            token.ThrowIfCancellationRequested();
            return lease;

            async Task PinAsync(StudioSecureFileTree directory, string relativePath, string? expected, long maximum, long? size)
            {
                token.ThrowIfCancellationRequested();
                FileStream file = directory.OpenRegularRead(relativePath);
                lease._handles.Add(file);
                long observedLength = file.Length;
                if (expected is not { Length: 64 } || observedLength < 1 || observedLength > maximum ||
                    (size.HasValue && observedLength != size.Value) ||
                    !await MatchesPinnedBytesAsync(file, expected, observedLength, buffer, token).ConfigureAwait(false))
                    throw new InvalidDataException("Publication changed before acceptance. Reload the current snapshot.");
            }

            static async Task<bool> MatchesPinnedBytesAsync(Stream file, string expected, long observedLength, byte[] buffer,
                CancellationToken cancellationToken)
            {
                using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                long remaining = observedLength;
                while (remaining > 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    int count = await file.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, remaining)),
                        cancellationToken).ConfigureAwait(false);
                    if (count == 0) return false;
                    hash.AppendData(buffer, 0, count);
                    remaining -= count;
                }
                return await file.ReadAsync(buffer.AsMemory(0, 1), cancellationToken).ConfigureAwait(false) == 0 &&
                    file.Length == observedLength &&
                    Convert.ToHexString(hash.GetHashAndReset()).Equals(expected, StringComparison.OrdinalIgnoreCase);
            }
        }
        catch
        {
            lease.Dispose();
            throw;
        }
    }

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
