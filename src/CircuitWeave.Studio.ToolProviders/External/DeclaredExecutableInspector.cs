using System.Reflection.PortableExecutable;
using System.Security.Cryptography;

namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>Read-only local binary observation, not tool approval or publisher authentication.</summary>
public sealed record DeclaredExecutableObservation(string Path, long Bytes, string Sha256, bool WindowsX64Pe);

public static class DeclaredExecutableInspector
{
    public const long MaximumBytes = 512L * 1024 * 1024;
    /// <summary>Compare an explicit local profile pin with captured bytes; no launch is authorized.</summary>
    public static async Task<DeclaredExecutableObservation> InspectPinnedAsync(string selectedPath,
        string expectedSha256, CancellationToken token = default)
    {
        if (expectedSha256 is not { Length: 64 } || !expectedSha256.All(Uri.IsHexDigit))
            throw new ArgumentException("A full executable SHA-256 pin is required.", nameof(expectedSha256));
        DeclaredExecutableObservation result = await InspectAsync(selectedPath, token);
        if (!CryptographicOperations.FixedTimeEquals(Convert.FromHexString(result.Sha256), Convert.FromHexString(expectedSha256)))
            throw new InvalidDataException("Executable SHA-256 differs from the local profile pin.");
        return result;
    }
    public static async Task<DeclaredExecutableObservation> InspectAsync(string selectedPath, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        string path = SafeToolPaths.RequireCanonicalAbsolute(selectedPath);
        if (OperatingSystem.IsWindows() && new DriveInfo(Path.GetPathRoot(path)!).DriveType == DriveType.Network)
            throw new IOException("Network drives are not supported.");
        SafeToolPaths.CheckComponentsNoLinks(path, directory: false);
        await using FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
        long length = stream.Length;
        if (length < 1 || length > MaximumBytes) throw new InvalidDataException("Executable size outside allowed bounds.");
        bool x64 = false;
        try
        {
            using PEReader reader = new PEReader(stream, PEStreamOptions.LeaveOpen);
            x64 = reader.PEHeaders.CoffHeader.Machine == Machine.Amd64 &&
                reader.PEHeaders.PEHeader?.Magic == PEMagic.PE32Plus;
        }
        catch (BadImageFormatException) { }
        stream.Position = 0;
        byte[] digest = await SHA256.HashDataAsync(stream, token);
        if (stream.Length != length) throw new InvalidDataException("STALE: executable changed while reading.");
        SafeToolPaths.CheckComponentsNoLinks(path, directory: false);
        return new(path, length, Convert.ToHexString(digest), x64);
    }
}
