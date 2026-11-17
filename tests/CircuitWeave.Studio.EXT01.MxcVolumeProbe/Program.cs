using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;
using Microsoft.Mxc.Sdk.V1;

// Explicit, standalone research probe: this is not a production isolation broker.
if (!OperatingSystem.IsWindows() || args.Length != 4)
    throw new ArgumentException("Supply fixture EXE, its SHA-256, and readable files on two different local drive letters.");
var fixture = Path.GetFullPath(args[0]);
if (!string.Equals(Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(fixture))), args[1], StringComparison.OrdinalIgnoreCase))
    throw new InvalidDataException("Fixture SHA-256 mismatch.");
var first = Path.GetFullPath(args[2]);
var second = Path.GetFullPath(args[3]);
var firstRoot = Path.GetPathRoot(first)!;
var secondRoot = Path.GetPathRoot(second)!;
if (!Regex.IsMatch(firstRoot, @"^[A-Za-z]:\\$") || !Regex.IsMatch(secondRoot, @"^[A-Za-z]:\\$") ||
    string.Equals(firstRoot, secondRoot, StringComparison.OrdinalIgnoreCase))
    throw new InvalidDataException("Use files on two distinct drive-letter roots.");
foreach (var path in new[] { first, second })
    using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) { }

var stage = Directory.CreateTempSubdirectory("cw-mxc-volume-probe-");
var stageSafeToDelete = true;
try
{
    var root = Path.GetPathRoot(stage.FullName)!;
    if (!string.Equals(root, firstRoot, StringComparison.OrdinalIgnoreCase))
        throw new InvalidDataException("The temporary stage must be on the first drive.");
    var copy = Path.Combine(stage.FullName, "open-probe.exe");
    File.Copy(fixture, copy);
    if (!string.Equals(Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(copy))), args[1], StringComparison.OrdinalIgnoreCase))
        throw new InvalidDataException("Staged fixture differs from pin.");
    var control = Path.Combine(stage.FullName, "selected.txt");
    await File.WriteAllTextAsync(control, "selected stage control\n");

    async Task<uint> Observe(string target, params string[] deny)
    {
        // Quotes are forbidden by Windows filenames. Targets are fully qualified local paths.
        var request = new ContainerRequest($"\"{copy}\" \"{control}\" \"{target}\"")
        {
            WorkingDirectory = stage.FullName,
            Filesystem = new FilesystemPolicy { ReadonlyPaths = { stage.FullName } },
            Network = new NetworkPolicy { Egress = new NetworkEgressPolicy { Default = NetworkAction.Deny },
                Ingress = new NetworkIngressPolicy { Default = NetworkAction.Deny, HostLoopback = NetworkAction.Deny } },
            Ui = new UiPolicy { Disable = false },
            Containment = new Containment.ProcessContainer { Ui = new ProcessContainerUiPolicy { Isolation = ProcessContainerUiIsolation.Desktop } },
            TimeoutMs = 10000, InheritDefaultEnvironment = false,
            Environment = new Dictionary<string, string> { ["SYSTEMROOT"] = Environment.GetEnvironmentVariable("SystemRoot")!,
                ["LOCALAPPDATA"] = stage.FullName }
        };
        foreach (var path in deny) request.Filesystem.DeniedPaths.Add(path);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        using var process = await MxcContainer.SpawnAsync(request, cancellationToken: timeout.Token);
        static async Task<string> ReadBounded(Stream stream, CancellationToken token)
        {
            using var reader = new StreamReader(stream);
            var buffer = new char[257];
            var used = 0;
            while (used < buffer.Length)
            {
                var count = await reader.ReadAsync(buffer.AsMemory(used), token);
                if (count == 0) return new string(buffer, 0, used);
                used += count;
            }
            throw new InvalidDataException("Fixture output exceeded 256 characters.");
        }
        try
        {
            if (process.Warnings.Count != 0 || process.StandardOutput is null || process.StandardError is null)
                throw new InvalidDataException("MXC warnings or missing output streams.");
            var stdout = ReadBounded(process.StandardOutput, timeout.Token);
            var stderr = ReadBounded(process.StandardError, timeout.Token);
            var result = await process.WaitAsync(timeout.Token);
            var output = await stdout;
            var errors = await stderr;
            if (result.ExitCode != 0 || errors.Length != 0)
                throw new InvalidDataException("Unexpected fixture output or stderr.");
            var match = Regex.Match(output, @"\Astage_error=(\d+) outside_error=(\d+)\r?\n\z");
            if (!match.Success || match.Groups[1].Value != "0")
                throw new InvalidDataException("Stage positive control failed or output malformed: " + output);
            return uint.Parse(match.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture);
        }
        finally { try { process.Kill(); } catch (InvalidOperationException) { } }
    }

    // An outside file that the host can open must be denied specifically with ERROR_ACCESS_DENIED.
    if (await Observe(first, firstRoot) != 5) throw new InvalidDataException("First volume was not denied.");
    if (await Observe(second, firstRoot) != 0) throw new InvalidDataException("Second-volume escape control did not reproduce.");
    if (await Observe(second, firstRoot, secondRoot) != 5) throw new InvalidDataException("Second volume was not denied.");
    var extended = @"\\?\" + second;
    if (await Observe(extended, firstRoot) != 0) throw new InvalidDataException("Extended-path escape control did not reproduce.");
    if (await Observe(extended, firstRoot, secondRoot) != 5) throw new InvalidDataException("Extended path was not denied.");
    Console.WriteLine("PASS stage control; first root denial; second root escape control and denial; extended-path escape control and denial.");

    var failures = new List<string>();
    async Task CheckAlias(string label, string alias, bool required = false)
    {
        // Never interpret a missing target or malformed alias as a security denial.
        try { using var _ = File.Open(alias, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            if (required) throw new InvalidDataException($"{label}: host positive control failed.", e);
            Console.WriteLine($"SKIP {label}: host positive control could not open alias ({e.GetType().Name}).");
            return;
        }
        var single = await Observe(alias, firstRoot);
        var both = await Observe(alias, firstRoot, secondRoot);
        Console.WriteLine($"OBSERVE {label}: first-root-only error={single}; both-roots error={both}; expected 0 then 5.");
        if (single != 0 || both != 5) failures.Add(label);
    }

    var volume = new StringBuilder(128);
    if (Native.GetVolumeNameForVolumeMountPoint(secondRoot, volume, volume.Capacity))
        await CheckAlias("volume GUID", volume + second[secondRoot.Length..]);
    else
        Console.WriteLine($"SKIP volume GUID: GetVolumeNameForVolumeMountPoint failed ({Marshal.GetLastWin32Error()}).");
    await CheckAlias("Win32 device drive path", @"\\.\" + second);

    var link = Path.Combine(stage.FullName, "outside-link.txt");
    try
    {
        try { File.CreateSymbolicLink(link, second); stageSafeToDelete = false; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        { Console.WriteLine($"SKIP file symlink: cannot create positive-control link ({e.GetType().Name})."); }
        if (File.Exists(link)) await CheckAlias("stage file symlink", link);
    }
    finally
    {
        // Delete the link itself before deleting the temporary stage; never remove its target.
        if (!stageSafeToDelete) { File.Delete(link); stageSafeToDelete = true; }
    }

    // Junctions are a distinct Windows reparse type and do not require the
    // symbolic-link privilege. Only create a fixed child of our own temp stage.
    var junction = Path.Combine(stage.FullName, "outside-junction");
    Directory.CreateDirectory(junction);
    stageSafeToDelete = false;
    try
    {
        var targetDirectory = Path.GetDirectoryName(second)!;
        Native.CreateJunction(junction, targetDirectory);
        if ((File.GetAttributes(junction) & FileAttributes.ReparsePoint) == 0)
            throw new InvalidDataException("Junction positive control was not a reparse point.");
        await CheckAlias("stage directory junction", Path.Combine(junction, Path.GetFileName(second)), required: true);
    }
    finally
    {
        // Delete only the junction itself; never traverse or recursively delete it.
        Directory.Delete(junction);
        stageSafeToDelete = true;
    }
    if (failures.Count != 0)
        throw new InvalidDataException("Alias results did not meet both positive and negative controls: " + string.Join(", ", failures));
    Console.WriteLine("RESEARCH ONLY: no claim about untested aliases, dynamic mounts, UNC, processes or network.");
}
finally
{
    // If unlinking failed, leave the stage intact rather than risk traversing it.
    if (stageSafeToDelete) stage.Delete(recursive: true);
}

internal static class Native
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "GetVolumeNameForVolumeMountPointW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetVolumeNameForVolumeMountPoint(string mountPoint, StringBuilder volumeName, int bufferLength);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "CreateFileW")]
    private static extern SafeFileHandle CreateFile(string path, uint access, uint share, IntPtr security,
        uint disposition, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeviceIoControl(SafeFileHandle handle, uint controlCode, byte[] input,
        int inputLength, IntPtr output, int outputLength, out int returned, IntPtr overlapped);

    internal static void CreateJunction(string path, string target)
    {
        var substitute = Encoding.Unicode.GetBytes(@"\??\" + target);
        var printable = Encoding.Unicode.GetBytes(target);
        var buffer = new byte[16 + substitute.Length + 2 + printable.Length + 2];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(buffer, 0xA0000003);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(4), checked((ushort)(buffer.Length - 8)));
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(10), checked((ushort)substitute.Length));
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(12), checked((ushort)(substitute.Length + 2)));
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(14), checked((ushort)printable.Length));
        substitute.CopyTo(buffer, 16);
        printable.CopyTo(buffer, 18 + substitute.Length);
        using var handle = CreateFile(path, 0x100, 7, IntPtr.Zero, 3, 0x02200000, IntPtr.Zero);
        if (handle.IsInvalid) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(), "Open junction directory failed.");
        if (!DeviceIoControl(handle, 0x000900A4, buffer, buffer.Length, IntPtr.Zero, 0, out _, IntPtr.Zero))
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(), "Creating junction failed.");
    }
}
