using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Model;
using CircuitWeave.Studio.Model.SecureArtifacts;

static void Check(bool condition, string description)
{
    if (!condition) throw new InvalidOperationException("S02 FAIL: " + description);
    Console.WriteLine("PASS " + description);
}

static void Reject(Action action, string description)
{
    try { action(); }
    catch (Exception ex) when (ex is InvalidDataException or ArgumentException or IOException)
    {
        Console.WriteLine("PASS refused " + description);
        return;
    }
    throw new InvalidOperationException("S02 FAIL: accepted " + description);
}

static async Task RejectAsync(Func<Task> action, string description)
{
    try { await action(); }
    catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
    {
        Console.WriteLine("PASS refused " + description);
        return;
    }
    throw new InvalidOperationException("S02 FAIL: accepted " + description);
}

static async Task<StudioArtifactReference> Reference(string root, string relative)
{
    var path = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
    var data = await File.ReadAllBytesAsync(path);
    return new(relative, StudioArtifactKind.HardwareIr, relative,
        Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant(), data.LongLength);
}

static bool TryWindowsJunction(string link, string target)
{
    if (!OperatingSystem.IsWindows()) return false;
    // Fixed test fixture creation, never a command sourced from a manifest.
    using var process = Process.Start(new ProcessStartInfo
    {
        FileName = Path.Combine(Environment.SystemDirectory, "cmd.exe"),
        Arguments = $"/d /c mklink /J \"{link}\" \"{target}\"",
        UseShellExecute = false,
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        CreateNoWindow = true
    });
    if (process is null) return false;
    _ = process.StandardOutput.ReadToEnd();
    _ = process.StandardError.ReadToEnd();
    process.WaitForExit();
    return process.ExitCode == 0 && Directory.Exists(link);
}

var sandbox = Path.Combine(Path.GetTempPath(), "cwstudio-s02-" + Guid.NewGuid().ToString("N"));
var root = Path.Combine(sandbox, "workspace");
var outside = Path.Combine(sandbox, "outside");
Directory.CreateDirectory(root);
Directory.CreateDirectory(outside);
var digest = new string('a', 64);
var snapshotDir = Path.Combine(root, "snapshots", digest, "nested");
Directory.CreateDirectory(snapshotDir);
var snapshotPath = Path.Combine(snapshotDir, "image.bin");
var flatPath = Path.Combine(root, "old-flat.bin");
var outsidePath = Path.Combine(outside, "external.bin");
var safeBytes = Encoding.UTF8.GetBytes("candidate artifact bytes only — NOT VERIFIED RTL");
await File.WriteAllBytesAsync(snapshotPath, safeBytes);
await File.WriteAllTextAsync(flatPath, "flat artifact");
await File.WriteAllBytesAsync(outsidePath, safeBytes);
var snapshotRelative = "snapshots/" + digest + "/nested/image.bin";
var snap = await Reference(root, snapshotRelative);
var flat = await Reference(root, "old-flat.bin");
var locator = new WorkspaceArtifactLocator();
var secure = new StudioSecureArtifactReader();
var canSecure = OperatingSystem.IsLinux() &&
                RuntimeInformation.ProcessArchitecture == Architecture.X64;

try
{
    Check(locator.ResolveExistingPath(root, snap) == snapshotPath,
        "nested content-addressed snapshot resolves");
    Check(locator.ResolveExistingPath(root, flat) == flatPath,
        "legacy flat project resolves unchanged");
    Check(locator.ResolveExistingPath(root, snap with
        { RelativePath = snapshotRelative.Replace('/', '\\') }) == snapshotPath,
        "alternate separators normalize without changing target");
    File.SetAttributes(snapshotPath, File.GetAttributes(snapshotPath) | FileAttributes.ReadOnly);
    Check(locator.ResolveExistingPath(root, snap) == snapshotPath,
        "read-only snapshot resolves");

    if (canSecure)
    {
        var content = await secure.ReadVerifiedAsync(root, snap);
        Check(content.Content.Span.SequenceEqual(safeBytes) &&
              content.ByteLength == safeBytes.LongLength &&
              content.Sha256 == snap.Sha256,
            "openat2 handle read and declared SHA-256 on read-only snapshot");
        // ReadOnlyMemory<byte> over an ordinary byte[] is not immutable:
        // mutate a caller-extracted array and prove it cannot alter the
        // verified artifact's internal bytes or its subsequent Content.
        Check(MemoryMarshal.TryGetArray(content.Content, out var exposed),
            "content is an array-backed defensive copy");
        exposed.Array![exposed.Offset] ^= 0x7F;
        Check(content.Content.Span.SequenceEqual(safeBytes) &&
              content.Sha256 == snap.Sha256,
            "mutating returned ReadOnlyMemory backing does not alter verified bytes");
        var legacy = await secure.ReadVerifiedAsync(root, flat);
        Check(Encoding.UTF8.GetString(legacy.Content.Span) == "flat artifact",
            "secure read of legacy flat artifact with manifest digest");
        var optionalLength = await secure.ReadVerifiedAsync(root, flat with { ByteLength = null });
        Check(optionalLength.ByteLength == flat.ByteLength,
            "legacy flat artifact remains readable without declared byte length");
        await RejectAsync(async () =>
        {
            await secure.ReadVerifiedAsync(root, snap with { ByteLength = null });
        }, "snapshot without declared byte length must fail closed");
    }
    else
    {
        try { await secure.ReadVerifiedAsync(root, snap); }
        catch (PlatformNotSupportedException)
        {
            Console.WriteLine("PASS unsupported OS explicitly refuses secure handle-open");
            goto PlatformRefusalConfirmed;
        }
        throw new InvalidOperationException("S02 FAIL: secure reader did not refuse unsupported OS");
        PlatformRefusalConfirmed: ;
    }

    var invalid = new[]
    {
        "../outside/external.bin", "nested/../../outside/external.bin",
        @"..\outside\external.bin", @"/tmp/absolute", @"C:\temp\outside.bin",
        @"C:relative.bin", @"\\server\share\file.bin", "//server/share/file.bin",
        @"\\?\C:\temp\device.bin", "nested//file.bin", "./old-flat.bin",
        "nested/./image.bin", "old-flat.bin.", "old-flat.bin ", "CON.txt",
        "a/b:", "a/b?", "snapshots/not-a-sha/image.bin",
        "snapshots/" + digest + "/../old-flat.bin",
        "snapshots/" + digest, "snapshots/" + digest + "/nested//image.bin",
        "Snapshots/" + digest + "/nested/image.bin"
    };
    foreach (var path in invalid)
        Reject(() => locator.ResolveExistingPath(root, flat with { RelativePath = path }),
            "lexical escape/alias: " + path);

    Reject(() => WorkspaceArtifactLocator.EnsureNoPathCollisions(
        [snap, snap with { RelativePath = snapshotRelative.Replace('/', '\\').ToUpperInvariant() }]),
        "slash and case-normalized path collision");
    Reject(() => locator.ResolveExistingPath(root, flat with
    {
        RelativePath = "malformed\uD800.bin"
    }), "malformed Unicode surrogate path cannot be marshaled lossily");
    Reject(() => WorkspaceArtifactLocator.EnsureNoPathCollisions(
        [
            new("nfc", StudioArtifactKind.HardwareIr, "caf\u00e9.bin"),
            new("nfd", StudioArtifactKind.HardwareIr, "cafe\u0301.bin")
        ]), "Unicode NFC/NFD aliases collide");
    WorkspaceArtifactLocator.EnsureNoPathCollisions(
        [new("utf", StudioArtifactKind.HardwareIr, "caf\u00e9.bin"), flat]);
    WorkspaceArtifactLocator.EnsureNoPathCollisions([snap, flat]);
    Check(true, "distinct artifact paths do not collide");

    if (OperatingSystem.IsWindows())
        Reject(() => locator.ResolveExistingPath(root,
            flat with { RelativePath = "OLD-FLAT.BIN" }),
            "Windows case alias does not produce a second artifact identity");

    var noDigest = snap with { Sha256 = null };
    var badDeclaredLength = snap with { ByteLength = -1 };
    if (canSecure)
    {
        await RejectAsync(async () => { await secure.ReadVerifiedAsync(root, noDigest); },
            "missing SHA-256 trust anchor");
        await RejectAsync(async () => { await secure.ReadVerifiedAsync(root, badDeclaredLength); },
            "negative declared size");
        await RejectAsync(async () => { await secure.ReadVerifiedAsync(root, snap with
            { Sha256 = new string('0', 64) }); }, "forged manifest digest");
        await RejectAsync(async () => { await secure.ReadVerifiedAsync(root, snap, 8); },
            "bounded read size");
    }

    // Changing bytes without changing length must fail on the pinned handle.
    await File.WriteAllTextAsync(flatPath, "flat artifacT");
    if (canSecure)
        await RejectAsync(async () => { await secure.ReadVerifiedAsync(root, flat); },
            "same-length content mutation and SHA-256 mismatch");
    await File.WriteAllTextAsync(flatPath, "flat artifact");

    var hugePath = Path.Combine(root, "huge.bin");
    await using (var huge = new FileStream(hugePath, FileMode.CreateNew, FileAccess.Write))
        huge.SetLength(StudioSecureArtifactReader.HardMaximumBytes + 1);
    if (canSecure)
    {
        var hugeRef = new StudioArtifactReference("huge", StudioArtifactKind.HardwareIr,
            "huge.bin", new string('0', 64),
            StudioSecureArtifactReader.HardMaximumBytes + 1);
        await RejectAsync(async () => { await secure.ReadVerifiedAsync(root, hugeRef); },
            "oversized sparse file rejected before allocation");
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        try { await secure.ReadVerifiedAsync(root, snap, cancellationToken: canceled.Token); }
        catch (OperationCanceledException)
        {
            Console.WriteLine("PASS cancellation before any file open");
            goto CancellationConfirmed;
        }
        throw new InvalidOperationException("S02 FAIL: cancellation ignored");
        CancellationConfirmed: ;
    }

    if (canSecure)
    {
        // Both fixtures are owned by our temporary sandbox and Linux-only.
        // Hard links bypass openat2 RESOLVE_NO_SYMLINKS unless fstat.nlink
        // enforces a single directory entry.
        var hardlink = Path.Combine(root, "outside-hardlink.bin");
        if (S02LinuxFixtures.Link(outsidePath, hardlink) != 0)
            throw new InvalidOperationException(
                "S02 hardlink fixture could not be created: errno " +
                Marshal.GetLastPInvokeError());
        try
        {
            var hardlinkReference = await Reference(root, "outside-hardlink.bin");
            await RejectAsync(async () =>
            {
                await secure.ReadVerifiedAsync(root, hardlinkReference);
            }, "hard link to outside workspace rejected despite matching SHA-256");
        }
        finally { File.Delete(hardlink); }

        // O_NONBLOCK and fstat's regular-file check must reject a named pipe
        // without blocking waiting for a writer.
        var fifo = Path.Combine(root, "named-pipe.fifo");
        if (S02LinuxFixtures.MkFifo(fifo, 0x180) != 0)
            throw new InvalidOperationException(
                "S02 FIFO fixture could not be created: errno " +
                Marshal.GetLastPInvokeError());
        try
        {
            var fifoReference = new StudioArtifactReference("fifo",
                StudioArtifactKind.HardwareIr, "named-pipe.fifo", snap.Sha256);
            await RejectAsync(async () =>
            {
                await secure.ReadVerifiedAsync(root, fifoReference, maxBytes: 1024);
            }, "POSIX FIFO rejected without opening a blocking stream");
        }
        finally { File.Delete(fifo); }
    }

    // A symlink file, symlink directory, or symlink root ancestor must be refused.
    var fileLink = Path.Combine(root, "linked.bin");
    var dirLink = Path.Combine(root, "linked-directory");
    var rootLink = Path.Combine(sandbox, "linked-root");
    bool linksAvailable = false;
    try
    {
        File.CreateSymbolicLink(fileLink, outsidePath);
        Directory.CreateSymbolicLink(dirLink, outside);
        Directory.CreateSymbolicLink(rootLink, root);
        linksAvailable = true;
    }
    catch (Exception ex) when (OperatingSystem.IsWindows() &&
                               ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
    {
        Console.WriteLine("SKIP Windows symbolic link privilege unavailable: " + ex.GetType().Name);
    }
    if (linksAvailable)
    {
        var linkedFileRef = snap with { RelativePath = "linked.bin" };
        var linkedDirRef = snap with { RelativePath = "linked-directory/external.bin" };
        Reject(() => locator.ResolveExistingPath(root, linkedFileRef), "file symlink");
        Reject(() => locator.ResolveExistingPath(root, linkedDirRef), "directory symlink");
        Reject(() => locator.ResolveExistingPath(rootLink, flat), "linked workspace ancestor");
        if (canSecure)
        {
            await RejectAsync(async () => { await secure.ReadVerifiedAsync(root, linkedFileRef); },
                "openat2 file symlink escape");
            await RejectAsync(async () => { await secure.ReadVerifiedAsync(root, linkedDirRef); },
                "openat2 directory symlink escape");
            await RejectAsync(async () => { await secure.ReadVerifiedAsync(rootLink, flat); },
                "openat2 linked root");
        }
        File.Delete(fileLink);
        Directory.Delete(dirLink);
        Directory.Delete(rootLink);
    }

    if (OperatingSystem.IsWindows())
    {
        var junction = Path.Combine(root, "junction-to-outside");
        if (TryWindowsJunction(junction, outside))
        {
            Reject(() => locator.ResolveExistingPath(root, snap with
                { RelativePath = "junction-to-outside/external.bin" }), "Windows junction escape");
            Directory.Delete(junction);
        }
        else Console.WriteLine("SKIP Windows junction fixture unavailable");
    }

    if (canSecure)
    {
        // A successful earlier ResolveExistingPath never grants permission to a
        // later read: replace the checked name with a symlink before opening.
        Check(locator.ResolveExistingPath(root, flat) == flatPath,
            "legacy precheck before adversarial replacement");
        var saved = Path.Combine(root, "saved-flat.bin");
        File.Move(flatPath, saved);
        File.CreateSymbolicLink(flatPath, outsidePath);
        await RejectAsync(async () => { await secure.ReadVerifiedAsync(root, flat); },
            "symlink swapped in between path check and handle-open");
        File.Delete(flatPath);
        File.Move(saved, flatPath);

        var folder = Path.Combine(root, "swapped-folder");
        var savedFolder = Path.Combine(root, "saved-folder");
        Directory.CreateDirectory(folder);
        await File.WriteAllBytesAsync(Path.Combine(folder, "external.bin"), safeBytes);
        var inner = snap with { RelativePath = "swapped-folder/external.bin" };
        Check(locator.ResolveExistingPath(root, inner) == Path.Combine(folder, "external.bin"),
            "directory precheck before rename race");
        Directory.Move(folder, savedFolder);
        Directory.CreateSymbolicLink(folder, outside);
        await RejectAsync(async () => { await secure.ReadVerifiedAsync(root, inner); },
            "directory replaced with symlink between check and handle-open");
        Directory.Delete(folder);
        Directory.Move(savedFolder, folder);
        Check((await secure.ReadVerifiedAsync(root, snap)).Content.Span.SequenceEqual(safeBytes),
            "verified read remains available after rejected attacks");
    }
}
finally
{
    if (File.Exists(snapshotPath))
        File.SetAttributes(snapshotPath, File.GetAttributes(snapshotPath) & ~FileAttributes.ReadOnly);
    // Only the owned temporary sandbox is removed.
    Directory.Delete(sandbox, recursive: true);
}
Console.WriteLine("S02 workspace security smoke PASS (platform-specific skips above). No RTL proof claimed.");

internal static class S02LinuxFixtures
{
    [DllImport("libc", EntryPoint = "link", SetLastError = true)]
    internal static extern int Link(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string existingPath,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string newPath);

    [DllImport("libc", EntryPoint = "mkfifo", SetLastError = true)]
    internal static extern int MkFifo(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string path, uint permissions);
}
