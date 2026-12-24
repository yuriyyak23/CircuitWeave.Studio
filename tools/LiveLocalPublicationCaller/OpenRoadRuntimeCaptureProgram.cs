using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Studio.ToolProviders.External;

string profilePath = Environment.GetEnvironmentVariable("CW_OPENROAD_PROFILE_PATH")
    ?? throw new InvalidOperationException("CW_OPENROAD_PROFILE_PATH is required.");
string outputPath = Environment.GetEnvironmentVariable("CW_OPENROAD_CAPTURE_OUTPUT")
    ?? throw new InvalidOperationException("CW_OPENROAD_CAPTURE_OUTPUT is required.");
string fullProfilePath = Path.GetFullPath(profilePath);
string fullOutputPath = Path.GetFullPath(outputPath);
string outputDirectory = Path.GetDirectoryName(fullOutputPath)!;
if (!Path.GetFileName(outputDirectory).StartsWith("pq15-openroad-runtime-capture-", StringComparison.Ordinal) ||
    Directory.Exists(outputDirectory) || File.Exists(outputDirectory) || File.Exists(fullOutputPath) || Directory.Exists(fullOutputPath))
    throw new InvalidDataException("Capture output must be a new file under a fresh dedicated PQ-15 evidence directory.");

await using FileStream profilePin = new(fullProfilePath, FileMode.Open, FileAccess.Read, FileShare.Read,
    64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
if ((File.GetAttributes(fullProfilePath) & FileAttributes.ReparsePoint) != 0 || profilePin.Length is < 1 or > ExternalToolProfileReader.MaximumBytes)
    throw new InvalidDataException("Selected OpenROAD profile is linked or exceeds its production size bound.");
byte[] profileBytes = new byte[(int)profilePin.Length];
await profilePin.ReadExactlyAsync(profileBytes);
if (profilePin.ReadByte() != -1) throw new InvalidDataException("Selected OpenROAD profile changed while pinned.");
string profileSha256 = Convert.ToHexString(SHA256.HashData(profileBytes));

ExternalToolProfile selected = await ExternalToolProfileReader.ReadAsync(fullProfilePath);
profilePin.Position = 0;
byte[] profileAfterRead = new byte[profileBytes.Length];
await profilePin.ReadExactlyAsync(profileAfterRead);
if (profilePin.ReadByte() != -1 || !CryptographicOperations.FixedTimeEquals(
        SHA256.HashData(profileBytes), SHA256.HashData(profileAfterRead)))
    throw new InvalidDataException("Selected OpenROAD profile changed while production reader parsed it.");
OpenRoadWslRuntimeProfile runtime = selected.OpenRoadWslRuntime
    ?? throw new InvalidDataException("The selected profile has no OpenROAD WSL runtime.");
OpenRoadWslRuntimeSnapshot snapshot = await OpenRoadWslRuntimeSnapshot.CaptureAsync(runtime);
profilePin.Position = 0;
byte[] profileAfterCapture = new byte[profileBytes.Length];
await profilePin.ReadExactlyAsync(profileAfterCapture);
if (profilePin.ReadByte() != -1 || !CryptographicOperations.FixedTimeEquals(
        SHA256.HashData(profileBytes), SHA256.HashData(profileAfterCapture)))
    throw new InvalidDataException("Selected OpenROAD profile changed during runtime capture.");

var evidence = new
{
    schema = "circuitweave.openroad-wsl-runtime-capture/v1",
    status = "CaptureAccepted",
    capturedHostTime = DateTimeOffset.Now,
    profilePath = fullProfilePath,
    profileSha256,
    profile = runtime,
    runtimeFileCount = snapshot.Files.Count,
    totalBytes = snapshot.TotalBytes,
    bounds = new
    {
        profileBytes = ExternalToolProfileReader.MaximumBytes,
        manifestBytes = OpenRoadWslRuntimeSnapshot.MaximumManifestBytes,
        fileCount = OpenRoadWslRuntimeSnapshot.MaximumFileCount,
        fileBytes = OpenRoadWslRuntimeSnapshot.MaximumFileBytes,
        totalBytes = OpenRoadWslRuntimeSnapshot.MaximumTotalBytes,
        outputBytes = 1024 * 1024
    },
    files = snapshot.Files.OrderBy(pair => pair.Key, StringComparer.Ordinal)
        .Select(pair => new { path = pair.Key, length = pair.Value.Length, sha256 = pair.Value.Sha256 }).ToArray()
};
byte[] resultBytes = JsonSerializer.SerializeToUtf8Bytes(evidence, new JsonSerializerOptions { WriteIndented = true });
if (resultBytes.Length > 1024 * 1024)
    throw new InvalidDataException("Capture evidence exceeds its 1 MiB output bound.");
Directory.CreateDirectory(outputDirectory);
for (DirectoryInfo? ancestor = new(outputDirectory); ancestor is not null; ancestor = ancestor.Parent)
    if (ancestor.Exists && (ancestor.Attributes & FileAttributes.ReparsePoint) != 0)
        throw new InvalidDataException("Capture evidence path cannot traverse a reparse point.");
await using (FileStream output = new(fullOutputPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
    await output.WriteAsync(resultBytes);
Console.WriteLine(JsonSerializer.Serialize(new
{
    status = evidence.status,
    outputPath = fullOutputPath,
    resultSha256 = Convert.ToHexString(SHA256.HashData(resultBytes)),
    evidence.runtimeFileCount,
    evidence.totalBytes
}));
