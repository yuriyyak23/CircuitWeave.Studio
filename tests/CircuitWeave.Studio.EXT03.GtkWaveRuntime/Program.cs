using CircuitWeave.Studio.ToolProviders.External;
using CircuitWeave.Studio.WaveformViewers;
using Microsoft.Win32.SafeHandles;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;

if (args.Length > 0 && args[0].StartsWith("--cw-job-test-", StringComparison.Ordinal))
{
    if (args[0] == "--cw-job-test-runner") await GtkWaveJobLifecycleProbe.RunAsync();
    else await GtkWaveJobLifecycleProbe.RunHelperAsync(args);
    return;
}
if (args.Length is < 2 or > 3) throw new ArgumentException("Pass gtkwave.exe, suite lib directory and optional VCD/FST.");
var snapshot = await GtkWaveRuntimeSnapshot.CaptureAsync(args[0], args[1]);
await snapshot.RequireCurrentAsync();
Console.WriteLine($"PASS actual GTKWave runtime: {snapshot.FileSha256.Count - 1} runtime DLLs, {snapshot.IdentitySha256}");

if (args.Length == 3 && OperatingSystem.IsWindows())
{
    var profile = new ApprovedViewerProfile("preview-only", ViewerKind.GtkWave, args[0], snapshot.FileSha256["bin/gtkwave.exe"], true);
    var adapter = new WaveformViewerAdapter(new TestProfile(profile), new NoConsent(), new NoRunner());
    var previewResult = await adapter.PreviewAsync(new ViewerOpenRequest(ViewerKind.GtkWave, args[2]));
    var preview = previewResult.Preview ?? throw new Exception("Could not preview real waveform: " + previewResult.Diagnostic);
    var handoff = new GtkWaveApprovedHandoff();
    const string version = "4.0.0-prealpha";
    var gtkProfileEntry = new ExternalToolProfileEntry("gtkwave", version, snapshot.ExecutablePath,
        snapshot.FileSha256["bin/gtkwave.exe"]);
    var gtkRuntimeProfile = new GtkWaveRuntimeProfile(snapshot.LibraryDirectory,
        snapshot.FileSha256, snapshot.IdentitySha256);
    var gtkProfile = new ExternalToolProfile("actual-installation-report",
        [gtkProfileEntry], GtkWaveRuntime: gtkRuntimeProfile,
        ExecutionLimits: ExternalToolExecutionLimitDefaults.Create());
    var gtkHostSession = ExternalToolHostSession.Create(gtkProfile, Path.TrimEndingDirectorySeparator(Path.GetTempPath()));
    if ((await handoff.OpenAsync(gtkHostSession, preview, userApproved: false)).Status != ViewerStatus.Blocked)
        throw new Exception("No-consent handoff was accepted.");
    var wrongVersionProfile = gtkProfile with
        { Tools = [gtkProfileEntry with { Version = "0.0" }] };
    var wrongVersionSession = ExternalToolHostSession.Create(wrongVersionProfile,
        Path.TrimEndingDirectorySeparator(Path.GetTempPath()));
    var wrong = await handoff.OpenAsync(wrongVersionSession, preview, userApproved: true);
    if (wrong.Status != ViewerStatus.Blocked || !wrong.Diagnostic.Contains("version mismatch", StringComparison.OrdinalIgnoreCase))
        throw new Exception("Wrong version was not rejected: " + wrong.Diagnostic);
    var stalePath = Path.Combine(Path.GetTempPath(), "cw-gtkwave-stale-" + Guid.NewGuid().ToString("N") + Path.GetExtension(args[2]));
    try
    {
        File.Copy(args[2], stalePath);
        var stalePreview = (await adapter.PreviewAsync(new ViewerOpenRequest(ViewerKind.GtkWave, stalePath))).Preview
                           ?? throw new Exception("Could not preview stale fixture.");
        await File.AppendAllTextAsync(stalePath, "\n#999\n");
        if ((await handoff.OpenAsync(gtkHostSession, stalePreview, userApproved: true)).Status != ViewerStatus.Blocked)
            throw new Exception("Changed waveform accepted.");
        Console.WriteLine("PASS changed waveform refused after preview");
    }
    finally { File.Delete(stalePath); }
    var beforeCancellation = System.Diagnostics.Process.GetProcessesByName("gtkwave").Select(p => { using (p) return p.Id; }).ToHashSet();
    using (var cancelOpen = new CancellationTokenSource())
    {
        cancelOpen.CancelAfter(TimeSpan.FromMilliseconds(1));
        var cancelledOpen = await handoff.OpenAsync(gtkHostSession, preview, userApproved: true, cancelOpen.Token);
        if (cancelledOpen.Status != ViewerStatus.Cancelled) throw new Exception("Cancelled GTKWave handoff returned " + cancelledOpen.Status);
    }
    var leaked = System.Diagnostics.Process.GetProcessesByName("gtkwave").Where(p => !beforeCancellation.Contains(p.Id)).ToArray();
    foreach (var unexpected in leaked) unexpected.Dispose();
    if (leaked.Length != 0) throw new Exception("Cancelled handoff left a new GTKWave process.");
    Console.WriteLine("PASS cancelled handoff leaves no viewer process");
    var before = System.Diagnostics.Process.GetProcessesByName("gtkwave").Select(p => { using (p) return p.Id; }).ToHashSet();
    var opened = await handoff.OpenAsync(gtkHostSession, preview, userApproved: true);
    if (opened.Status != ViewerStatus.Launched) throw new Exception("GTKWave handoff failed: " + opened.Diagnostic);
    var launched = System.Diagnostics.Process.GetProcessesByName("gtkwave").Where(p => !before.Contains(p.Id)).ToArray();
    if (launched.Length != 1) throw new Exception("Did not observe exactly one newly launched GTKWave.");
    using (var process = launched[0])
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (DateTime.UtcNow < deadline)
        {
            process.Refresh();
            if (process.MainWindowTitle.Contains("waveform" + Path.GetExtension(args[2]), StringComparison.OrdinalIgnoreCase)) break;
            await Task.Delay(100);
        }
        if (!process.MainWindowTitle.Contains("waveform" + Path.GetExtension(args[2]), StringComparison.OrdinalIgnoreCase))
            throw new Exception("GTKWave window did not identify the staged waveform.");
        var title = process.MainWindowTitle;
        var marker = "cw-gtkwave-home-";
        var markerIndex = title.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
        if (markerIndex < 0) throw new Exception("GTKWave did not open the private staged waveform: " + title);
        var stagedPath = Path.Combine(Path.GetTempPath(), title[markerIndex..].Trim());
        if (!File.Exists(stagedPath)) throw new Exception("Staged waveform missing: " + stagedPath);
        await using var sourceStream = File.OpenRead(args[2]);
        var sourceHash = await System.Security.Cryptography.SHA256.HashDataAsync(sourceStream);
        await using var stagedStream = new FileStream(stagedPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var stagedHash = await System.Security.Cryptography.SHA256.HashDataAsync(stagedStream);
        await stagedStream.DisposeAsync();
        if (!sourceHash.SequenceEqual(stagedHash)) throw new Exception("Staged waveform differs from approved input.");

        string installRoot = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(args[0])!, ".."));
        string systemRoot = Path.GetFullPath(Environment.GetEnvironmentVariable("SystemRoot")
            ?? throw new InvalidOperationException("SystemRoot is unavailable."));
        int pinnedModules = 0;
        int systemModules = 0;
        var unexpectedModules = new List<string>();
        foreach (System.Diagnostics.ProcessModule module in process.Modules)
        {
            string loadedPath = Path.GetFullPath(module.FileName
                ?? throw new InvalidDataException("A loaded GTKWave module has no path."));
            string installRelative = Path.GetRelativePath(installRoot, loadedPath);
            bool underInstall = !Path.IsPathRooted(installRelative) && installRelative != ".." &&
                !installRelative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
            if (underInstall)
            {
                string key = installRelative.Replace('\\', '/');
                if (!snapshot.FileSha256.TryGetValue(key, out string? expectedHash))
                {
                    unexpectedModules.Add("installation module is not pinned: " + key);
                    continue;
                }
                await using FileStream loadedFile = new FileStream(loadedPath, FileMode.Open, FileAccess.Read,
                    FileShare.Read, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
                string observedHash = Convert.ToHexString(
                    await System.Security.Cryptography.SHA256.HashDataAsync(loadedFile));
                if (!string.Equals(expectedHash, observedHash, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Loaded GTKWave module no longer matches its captured runtime pin: " + key);
                pinnedModules++;
                continue;
            }

            string systemRelative = Path.GetRelativePath(systemRoot, loadedPath);
            bool underSystemRoot = !Path.IsPathRooted(systemRelative) && systemRelative != ".." &&
                !systemRelative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
            if (underSystemRoot) systemModules++;
            else unexpectedModules.Add("loaded module is outside the pinned suite and Windows: " + loadedPath);
        }
        if (unexpectedModules.Count != 0)
            throw new InvalidDataException("GTKWave loaded unpinned module(s): " + string.Join(" | ", unexpectedModules.Take(16)));
        Console.WriteLine($"PASS loaded GTKWave module closure observed: {pinnedModules} pinned suite modules, {systemModules} Windows modules");
        Console.WriteLine("PASS approved real GTKWave handoff to matching staged waveform, process " + process.Id);
        process.CloseMainWindow();
        await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
        var cleanupDeadline = DateTime.UtcNow.AddSeconds(5);
        while (File.Exists(stagedPath) && DateTime.UtcNow < cleanupDeadline) await Task.Delay(100);
        if (File.Exists(stagedPath)) throw new Exception("Staged waveform was not removed after viewer exit.");
    }
    Console.WriteLine("PASS no consent and incorrect version refused");
    await GtkWaveJobLifecycleProbe.RunAsync();
}

var root = Directory.CreateTempSubdirectory("cw-gtkwave-runtime-test-");
var bin = Directory.CreateDirectory(Path.Combine(root.FullName, "bin"));
var lib = Directory.CreateDirectory(Path.Combine(root.FullName, "lib"));
try
{
    var executable = Path.Combine(bin.FullName, "gtkwave.exe");
    File.Copy(args[0], executable);
    var originalDll = Directory.EnumerateFiles(args[1], "*.dll").First();
    var dll = Path.Combine(lib.FullName, Path.GetFileName(originalDll));
    File.Copy(originalDll, dll);
    string nestedDirectory = Directory.CreateDirectory(Path.Combine(lib.FullName, "nested", "plugins")).FullName;
    string nestedDll = Path.Combine(nestedDirectory, "probe.dll");
    File.Copy(originalDll, nestedDll);
    var captured = await GtkWaveRuntimeSnapshot.CaptureAsync(executable, lib.FullName);
    if (!captured.FileSha256.ContainsKey("lib/nested/plugins/probe.dll"))
        throw new Exception("Nested runtime DLL was omitted from the snapshot.");
    await captured.RequireCurrentAsync();
    string deepRoot = Path.Combine(lib.FullName, "depth-limit");
    string deep = deepRoot;
    for (int i = 0; i < 33; i++) deep = Path.Combine(deep, "d");
    Directory.CreateDirectory(deep);
    try
    {
        try { await GtkWaveRuntimeSnapshot.CaptureAsync(executable, lib.FullName); throw new Exception("Excessive runtime depth accepted."); }
        catch (InvalidDataException ex) when (ex.Message.Contains("depth", StringComparison.Ordinal)) { }
    }
    finally { Directory.Delete(deepRoot, recursive: true); }
    await captured.RequireCurrentAsync();
    string wide = Directory.CreateDirectory(Path.Combine(lib.FullName, "entry-limit")).FullName;
    try
    {
        for (int i = 0; i < 16385; i++)
            File.WriteAllText(Path.Combine(i % 2 == 0 ? wide : bin.FullName, "count-" + i), "");
        try { await GtkWaveRuntimeSnapshot.CaptureAsync(executable, lib.FullName); throw new Exception("Excessive runtime entries accepted."); }
        catch (InvalidDataException ex) when (ex.Message.Contains("entry count", StringComparison.Ordinal)) { }
    }
    finally
    {
        Directory.Delete(wide, recursive: true);
        foreach (string path in Directory.EnumerateFiles(bin.FullName, "count-*")) File.Delete(path);
    }
    await captured.RequireCurrentAsync();
    Console.WriteLine("PASS runtime traversal depth and total entry limits; restored runtime accepted");
    await RequireInvalidRuntimeAsync("non-PE DLL", () => File.WriteAllText(dll, "not a Windows runtime library"));
    await RequireInvalidRuntimeAsync("EXE renamed to DLL", () => File.Copy(args[0], dll, overwrite: true));
    await RequireInvalidRuntimeAsync("wrong architecture DLL", () =>
    {
        var bytes = File.ReadAllBytes(originalDll);
        var peOffset = System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(0x3c, 4));
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(peOffset + 4, 2), 0x14c);
        File.WriteAllBytes(dll, bytes);
    });
    Console.WriteLine("PASS non-PE, EXE-as-DLL and wrong architecture runtime refused; restored runtime accepted");

    async Task RequireInvalidRuntimeAsync(string label, Action mutate)
    {
        try
        {
            mutate();
            try
            {
                await GtkWaveRuntimeSnapshot.CaptureAsync(executable, lib.FullName);
                throw new Exception(label + " accepted as a new runtime pin.");
            }
            catch (InvalidDataException) { }
        }
        finally { File.Copy(originalDll, dll, overwrite: true); }
        await captured.RequireCurrentAsync();
    }

    try { await GtkWaveRuntimeSnapshot.CaptureAsync(executable, Path.Combine(root.FullName, "bad;path")); throw new Exception("PATH separator accepted."); }
    catch (ArgumentException) { }
    await File.AppendAllTextAsync(dll, "changed");
    try { await captured.RequireCurrentAsync(); throw new Exception("Changed DLL accepted."); }
    catch (InvalidDataException ex) when (ex.Message.StartsWith("STALE", StringComparison.Ordinal)) { }
    File.Copy(originalDll, dll, overwrite: true);
    await File.AppendAllTextAsync(nestedDll, "changed");
    try { await captured.RequireCurrentAsync(); throw new Exception("Changed nested DLL accepted."); }
    catch (InvalidDataException ex) when (ex.Message.StartsWith("STALE", StringComparison.Ordinal)) { }
    File.Copy(originalDll, nestedDll, overwrite: true);
    File.Copy(originalDll, Path.Combine(lib.FullName, "added.dll"));
    try { await captured.RequireCurrentAsync(); throw new Exception("Added DLL accepted."); }
    catch (InvalidDataException ex) when (ex.Message.StartsWith("STALE", StringComparison.Ordinal)) { }
    File.Delete(Path.Combine(lib.FullName, "added.dll"));
    File.Delete(dll);
    try { await captured.RequireCurrentAsync(); throw new Exception("Removed DLL accepted."); }
    catch (InvalidDataException) { }
    File.Copy(originalDll, dll);
    using var cancelled = new CancellationTokenSource();
    cancelled.Cancel();
    try { await GtkWaveRuntimeSnapshot.CaptureAsync(executable, lib.FullName, cancelled.Token); throw new Exception("Cancellation ignored."); }
    catch (OperationCanceledException) { }
    if (OperatingSystem.IsWindows())
    {
        var outsideTree = Directory.CreateTempSubdirectory("cw-gtkwave-runtime-outside-");
        string outsideDll = Path.Combine(outsideTree.FullName, "outside.dll");
        string junction = Path.Combine(lib.FullName, "nested-link");
        File.Copy(originalDll, outsideDll);
        bool junctionCreated = false;
        try
        {
            NativeJunction.Create(junction, outsideTree.FullName);
            junctionCreated = NativeJunction.IsTo(junction, outsideTree.FullName);
            if (!junctionCreated) throw new InvalidDataException("Nested test junction did not point to its exact owned target.");
            try
            {
                await GtkWaveRuntimeSnapshot.CaptureAsync(executable, lib.FullName);
                throw new Exception("Recursive GTKWave runtime capture followed a nested directory junction.");
            }
            catch (IOException ex) when (ex.Message.Contains("Reparse point", StringComparison.OrdinalIgnoreCase)) { }
            Console.WriteLine("PASS recursive GTKWave runtime capture rejects a nested junction before following its outside DLL");
        }
        finally
        {
            if (junctionCreated)
            {
                if (!NativeJunction.IsTo(junction, outsideTree.FullName))
                    throw new IOException("Nested test junction target changed; fixtures retained for inspection.");
                Directory.Delete(junction);
            }
            outsideTree.Delete(recursive: true);
        }
        await captured.RequireCurrentAsync();
    }
    Console.WriteLine("PASS changed, added, removed and nested DLL stale refusal, cancellation, and reparse refusal");
}
finally { root.Delete(recursive: true); }

sealed class TestProfile(ApprovedViewerProfile profile) : IApprovedViewerProfileSource
{
    public ValueTask<ApprovedViewerProfile?> FindAsync(ViewerKind viewer, CancellationToken token) => ValueTask.FromResult<ApprovedViewerProfile?>(profile);
}
sealed class NoConsent : IViewerUserConsent
{
    public ValueTask<bool> ConfirmAsync(ViewerLaunchPreview preview, CancellationToken token) => ValueTask.FromResult(false);
}
sealed class NoRunner : IViewerProcessRunner
{
    public Task<ViewerProcessOutcome> RunAsync(ViewerProcessInvocation invocation, CancellationToken token) => throw new Exception("Unexpected process.");
}

static class NativeJunction
{
    public static void Create(string path, string target)
    {
        Directory.CreateDirectory(path);
        try
        {
            using SafeFileHandle handle = Open(path, 0x40000000);
            string substitute = @"\??\" + Path.GetFullPath(target);
            string print = Path.GetFullPath(target);
            byte[] substituteBytes = Encoding.Unicode.GetBytes(substitute);
            byte[] printBytes = Encoding.Unicode.GetBytes(print);
            byte[] pathBuffer = new byte[substituteBytes.Length + sizeof(char) + printBytes.Length + sizeof(char)];
            Buffer.BlockCopy(substituteBytes, 0, pathBuffer, 0, substituteBytes.Length);
            Buffer.BlockCopy(printBytes, 0, pathBuffer, substituteBytes.Length + sizeof(char), printBytes.Length);
            ushort dataLength = checked((ushort)(8 + pathBuffer.Length));
            byte[] buffer = new byte[8 + dataLength];
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(0, 4), 0xA0000003);
            System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(4, 2), dataLength);
            System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(10, 2), (ushort)substituteBytes.Length);
            System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(12, 2), (ushort)(substituteBytes.Length + sizeof(char)));
            System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(14, 2), (ushort)printBytes.Length);
            Buffer.BlockCopy(pathBuffer, 0, buffer, 16, pathBuffer.Length);
            if (!DeviceIoControl(handle, 0x000900A4, buffer, (uint)buffer.Length, IntPtr.Zero, 0, out _, IntPtr.Zero))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not create the nested runtime test junction.");
        }
        catch
        {
            try { Directory.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            throw;
        }
    }

    public static bool IsTo(string path, string target)
    {
        using SafeFileHandle handle = Open(path, 0x80000000);
        byte[] buffer = new byte[16 * 1024];
        if (!DeviceIoControl(handle, 0x000900A8, Array.Empty<byte>(), 0, buffer, (uint)buffer.Length, out uint returned, IntPtr.Zero) || returned < 16)
            return false;
        if (System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(0, 4)) != 0xA0000003) return false;
        ushort offset = System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(buffer.AsSpan(8, 2));
        ushort length = System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(buffer.AsSpan(10, 2));
        string substitute = Encoding.Unicode.GetString(buffer, 16 + offset, length);
        string expected = @"\??\" + Path.GetFullPath(target);
        return string.Equals(substitute.TrimEnd('\\'), expected.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
    }

    private static SafeFileHandle Open(string path, uint access)
    {
        SafeFileHandle handle = CreateFileW(path, access, 7, IntPtr.Zero, 3,
            0x02000000 | 0x00200000, IntPtr.Zero);
        if (handle.IsInvalid)
        {
            int error = Marshal.GetLastWin32Error(); handle.Dispose();
            throw new Win32Exception(error, "Could not open the nested runtime test reparse point.");
        }
        return handle;
    }

    [DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string fileName, uint desiredAccess, uint shareMode,
        IntPtr securityAttributes, uint creationDisposition, uint flagsAndAttributes, IntPtr templateFile);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeviceIoControl(SafeFileHandle device, uint controlCode, byte[] input,
        uint inputLength, IntPtr output, uint outputLength, out uint bytesReturned, IntPtr overlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeviceIoControl(SafeFileHandle device, uint controlCode, byte[] input,
        uint inputLength, [Out] byte[] output, uint outputLength, out uint bytesReturned, IntPtr overlapped);
}
