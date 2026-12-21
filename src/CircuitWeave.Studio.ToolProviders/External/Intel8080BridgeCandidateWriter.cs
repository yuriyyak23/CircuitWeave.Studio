using System.Security.Cryptography;

namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>Writes a validated candidate to a fresh folder; never overwrites an existing publication.</summary>
public static class Intel8080BridgeCandidateWriter
{
    private static readonly string[] Names = ["add-sum9.hwir.json", "add-sum9.mlir", "draft-add-receipt.json",
        "studio/hwir-preview.json", "studio/graph.json", "studio/graph.dot", "studio/source-map.json", "studio/studio.project.json"];

    public static async Task<string> WriteAsync(string parentDirectory, IReadOnlyDictionary<string, byte[]> inputTree,
        IReadOnlyDictionary<string, byte[]> output, string producerAssemblySha256, CancellationToken token = default)
    {
        string parent = SafeToolPaths.RequireCanonicalAbsolute(parentDirectory);
        SafeToolPaths.CheckComponentsNoLinks(parent, directory: true);
        if (new DriveInfo(Path.GetPathRoot(parent)!).DriveType != DriveType.Fixed)
            throw new InvalidDataException("Candidate output requires a local fixed drive.");
        Dictionary<string, byte[]> frozen = output.ToDictionary(x => x.Key, x => x.Value.ToArray(), StringComparer.Ordinal);
        if (frozen.Count != Names.Length || !frozen.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(Names))
            throw new InvalidDataException("Invalid Bridge output file set.");
        Dictionary<string, byte[]> inputs = inputTree.Where(x => x.Key.StartsWith("draft/source-", StringComparison.Ordinal))
            .ToDictionary(x => x.Key[6..], x => x.Value.ToArray(), StringComparer.Ordinal);
        Intel8080DraftReceiptValidator.Validate(frozen["draft-add-receipt.json"], inputTree["draft/export-manifest.json"], inputs,
            producerAssemblySha256, frozen["studio/studio.project.json"], frozen["studio/hwir-preview.json"], frozen["add-sum9.hwir.json"]);
        string target = Path.Combine(parent, "Intel8080-ADD-candidate-" + Guid.NewGuid().ToString("N"));
        if (Directory.Exists(target) || File.Exists(target)) throw new IOException("Candidate output already exists.");
        Directory.CreateDirectory(target);
        try
        {
            foreach (string name in Names)
            {
                token.ThrowIfCancellationRequested();
                SafeToolPaths.CheckComponentsNoLinks(parent, directory: true);
                SafeToolPaths.CheckComponentsNoLinks(target, directory: true);
                string file = Path.Combine(target, name.Replace('/', Path.DirectorySeparatorChar));
                string directory = Path.GetDirectoryName(file)!;
                Directory.CreateDirectory(directory);
                SafeToolPaths.CheckComponentsNoLinks(directory, directory: true);
                await using (FileStream stream = new(file, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, FileOptions.Asynchronous))
                { await stream.WriteAsync(frozen[name], token).ConfigureAwait(false); await stream.FlushAsync(token).ConfigureAwait(false); }
                SafeToolPaths.CheckComponentsNoLinks(file, directory: false);
                await using FileStream verify = new(file, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.Asynchronous);
                if (!CryptographicOperations.FixedTimeEquals(await SHA256.HashDataAsync(verify, token).ConfigureAwait(false), SHA256.HashData(frozen[name])))
                    throw new IOException("Candidate output changed during writing.");
            }
            return Path.Combine(target, "studio", "studio.project.json");
        }
        catch (OperationCanceledException ex) when (token.IsCancellationRequested)
        { throw new OperationCanceledException("Candidate writing cancelled; inspect retained output folder: " + target, ex, token); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        { throw new IOException("Candidate was not committed; inspect retained output folder: " + target, ex); }
    }
}
