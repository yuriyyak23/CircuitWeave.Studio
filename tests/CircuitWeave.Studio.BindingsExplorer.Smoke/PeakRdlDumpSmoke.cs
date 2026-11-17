using CircuitWeave.Studio.BindingsExplorer;

internal static class PeakRdlDumpSmoke
{
    public static async Task RunArraysAsync(string defaultPath, string unrolledPath)
    {
        var reader = new PeakRdlDumpInspection();
        var compact = await reader.LoadAsync(defaultPath);
        var unrolled = await reader.LoadAsync(unrolledPath);
        if (compact.Registers.Count != 1 || compact.Registers[0].Path != "peripheral.block[2].value[3]" ||
            compact.Registers[0].Start != 0x100 || compact.Registers[0].End != 0x10b ||
            unrolled.Registers.Count != 6 || unrolled.Registers[5].Path != "peripheral.block[1].value[2]" ||
            unrolled.Registers[5].Start != 0x128 || unrolled.Registers.Any(row => row.Fields.Count != 1))
            throw new Exception("Real PeakRDL compact/unrolled array observations did not match.");
        Console.WriteLine("PASS real PeakRDL compact and unrolled arrays retained as raw observed rows · UNQUALIFIED");
    }
    public static async Task RunAsync(string? actualDump)
    {
        foreach (string? invalidPath in new string?[] { null, "", " \t" })
        {
            try
            {
                await new PeakRdlDumpInspection().LoadAsync(invalidPath!);
                throw new Exception("PeakRDL reader accepted an empty selected path.");
            }
            catch (ArgumentException) { }
        }
        Console.WriteLine("PASS PeakRDL selected-file API rejects null, empty and whitespace paths before reader I/O");
        var root = Directory.CreateTempSubdirectory("cw-peakrdl-dump-");
        var path = Path.Combine(root.FullName, "dump.txt");
        try
        {
            var fixture = actualDump is null
                ? "0x0-0x3: peripheral.control\n\t[0:0] enable\n\t[1:1] ready\n0x4-0x7: peripheral.data\n\t[31:0] value\n"
                : await File.ReadAllTextAsync(actualDump);
            await File.WriteAllTextAsync(path, fixture);
            var reader = new PeakRdlDumpInspection();
            var result = await reader.LoadAsync(path);
            if (OperatingSystem.IsWindows())
            {
                using var competingWriter = new FileStream(path, FileMode.Open, FileAccess.Write,
                    FileShare.ReadWrite | FileShare.Delete);
                try
                {
                    await reader.LoadAsync(path);
                    throw new Exception("Reader opened a leaf that already has a writer.");
                }
                catch (IOException) { }
                Console.WriteLine("PASS selected-file reader refuses an existing write handle");
            }
            if (OperatingSystem.IsWindows())
            {
                var aliasFile = Path.Combine(root.FullName, "linked-dump.txt");
                var outsideRoot = Directory.CreateTempSubdirectory("cw-reader-outside-");
                var outsideFile = Path.Combine(outsideRoot.FullName, "dump.txt");
                var outsideDirectory = Path.Combine(outsideRoot.FullName, "nested");
                Directory.CreateDirectory(outsideDirectory);
                await File.WriteAllTextAsync(outsideFile, fixture);
                await File.WriteAllTextAsync(Path.Combine(outsideDirectory, "dump.txt"), fixture);
                try
                {
                    File.CreateSymbolicLink(aliasFile, outsideFile);
                    await RefusesSelectedPathAsync(() => reader.LoadAsync(aliasFile));
                    Console.WriteLine("PASS selected-file symlink alias refused by handle-relative reader");
                }
                catch (UnauthorizedAccessException)
                { Console.WriteLine("SKIP selected-file symlink control: link creation is unavailable"); }
                catch (PlatformNotSupportedException)
                { Console.WriteLine("SKIP selected-file symlink control: link creation is unavailable"); }
                catch (IOException)
                { Console.WriteLine("SKIP selected-file symlink control: link creation is unavailable"); }
                finally { if (File.Exists(aliasFile)) File.Delete(aliasFile); }

                var aliasParent = Path.Combine(root.FullName, "linked-parent");
                try
                {
                    WindowsJunctionFixture.Create(aliasParent, outsideDirectory);
                    await RefusesSelectedPathAsync(() => reader.LoadAsync(Path.Combine(aliasParent, "dump.txt")));
                    Console.WriteLine("PASS selected-file parent junction alias refused");
                }
                catch (System.ComponentModel.Win32Exception ex)
                { Console.WriteLine("SKIP parent junction control: " + ex.Message); }
                finally { if (Directory.Exists(aliasParent)) Directory.Delete(aliasParent); }

                var hardLink = Path.Combine(root.FullName, "hard-linked-dump.txt");
                if (NativeLinks.CreateHardLink(hardLink, path, IntPtr.Zero))
                {
                    try
                    {
                        await RefusesSelectedPathAsync(() => reader.LoadAsync(hardLink));
                        Console.WriteLine("PASS selected-file hard-link alias refused");
                    }
                    finally { File.Delete(hardLink); }
                }
                else Console.WriteLine("SKIP hard-link control: " + new System.ComponentModel.Win32Exception(System.Runtime.InteropServices.Marshal.GetLastWin32Error()).Message);
                outsideRoot.Delete(recursive: true);
            }
            if (OperatingSystem.IsWindows())
            {
                foreach (var load in new Func<Task>[]
                {
                    async () => await new PeakRdlDumpInspection().LoadAsync(path + ":hidden"),
                    async () => await new SystemRdlSourceInspection().LoadAsync(path + ":hidden.rdl"),
                    async () => await new FuseSocCoreInspection().LoadAsync(path + ":hidden.core"),
                    async () => await new IpBindingExampleInspection().LoadAsync(path + ":hidden.json")
                })
                {
                    try { await load(); throw new Exception("Windows alternate data stream accepted."); }
                    catch (ArgumentException ex) when (ex.Message.Contains("Alternate data streams", StringComparison.Ordinal)) { }
                }
                Console.WriteLine("PASS IP/CSR local readers reject Windows alternate data streams before opening");
            }
            var bindingPath = Path.Combine(root.FullName, "binding.json");
            try
            {
                const string binding = "{\"semanticId\":\"id\",\"provider\":\"provider\",\"version\":\"1\",\"top\":\"топ\",\"license\":\"MIT\",\"target\":\"x\",\"ports\":[{\"name\":\"ok\",\"direction\":\"input\",\"width\":1}],\"timing\":{}}";
                await File.WriteAllTextAsync(bindingPath, binding);
                if ((await new IpBindingExampleInspection().LoadAsync(bindingPath)).Top != "топ")
                    throw new Exception("Ordinary Unicode binding was rejected.");
                foreach (var bad in new[] { binding.Replace("provider\",\"version", "provider\\u202E\",\"version", StringComparison.Ordinal),
                    binding.Replace("\"ok\"", "\"ok\u202Ehidden\"", StringComparison.Ordinal) })
                {
                    await File.WriteAllTextAsync(bindingPath, bad);
                    try { await new IpBindingExampleInspection().LoadAsync(bindingPath); throw new Exception("Bidi binding accepted."); }
                    catch (InvalidDataException) { }
                }
            }
            finally { File.Delete(bindingPath); }
            if (result.Registers.Count != 2 || result.Registers[0].Path != "peripheral.control" ||
                result.Registers[0].Start != 0 || result.Registers[0].End != 3 ||
                result.Registers[0].Fields.Count != 2 || result.Registers[1].Fields[0].High != 31)
                throw new Exception("PeakRDL dump observation mismatch.");
            await reader.RequireCurrentAsync(result);
            foreach (string malformedDigest in new[] { "short", new string('A', 63), new string('G', 64) })
            {
                try { await reader.RequireCurrentAsync(result with { Sha256 = malformedDigest }); throw new Exception("Malformed PeakRDL digest accepted."); }
                catch (InvalidDataException ex) when (ex.Message == "PeakRDL observation digest is invalid.") { }
            }
            await File.WriteAllTextAsync(path, "0x0-0xF: p.a\n\t[3:1] shared\n\t[2:0] overlap\n\t[4:4] shared\n0x2-0x3: p.b\n0x4-0x5: p.a\n0x10-0x13: p.c\n");
            var ambiguous = await reader.LoadAsync(path);
            if (ambiguous.DuplicatePathCount != 1 || ambiguous.OverlappingRangeCount != 2)
                throw new Exception("Duplicate or nested overlapping register observations were missed.");
            if (ambiguous.DuplicateFieldCount != 1 || ambiguous.OverlappingFieldCount != 1)
                throw new Exception("Repeated or overlapping field observations were missed.");
            if (!PeakRdlAddressLookup.TryParse(" 0x4 ", out var lookup) || lookup != 4 ||
                PeakRdlAddressLookup.Find(ambiguous, lookup).Count != 2 ||
                !PeakRdlAddressLookup.TryParse("18446744073709551615", out var max) || max != ulong.MaxValue ||
                PeakRdlAddressLookup.TryParse("0x10000000000000000", out _) ||
                PeakRdlAddressLookup.TryParse("-1", out _) || PeakRdlAddressLookup.TryParse("0x", out _) ||
                PeakRdlAddressLookup.Find(ambiguous, 0x14).Count != 0)
                throw new Exception("Address lookup failed for boundaries, overlaps, or invalid input.");
            await File.WriteAllTextAsync(path, fixture);
            await File.AppendAllTextAsync(path, "\n");
            try { await reader.RequireCurrentAsync(result); throw new Exception("Changed dump accepted."); }
            catch (InvalidDataException) { }
            foreach (var bad in new[] { "[0:0] orphan\n", "0x4-0x3: bad\n", "0x0-0x3: top.r\n\t[0:3] invalid\n", "0x0-0x3: top.r\nunsupported\n" })
            {
                await File.WriteAllTextAsync(path, bad);
                try { await reader.LoadAsync(path); throw new Exception("Malformed dump accepted."); }
                catch (InvalidDataException) { }
            }
            await File.WriteAllBytesAsync(path, [0xff]);
            try { await reader.LoadAsync(path); throw new Exception("Invalid UTF-8 accepted."); }
            catch (System.Text.DecoderFallbackException) { }
            using var cancel = new CancellationTokenSource(); cancel.Cancel();
            try { await reader.LoadAsync(path, cancel.Token); throw new Exception("Cancellation ignored."); }
            catch (OperationCanceledException) { }
            Console.WriteLine("PASS PeakRDL dump observations, malformed input, stale bytes and cancellation · UNQUALIFIED");
        }
        finally { File.Delete(path); root.Delete(); }
    }

    private static async Task RefusesSelectedPathAsync(Func<Task> load)
    {
        try { await load(); throw new Exception("Selected-file alias was accepted."); }
        catch (IOException) { }
    }
}

internal static class NativeLinks
{
    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode,
        SetLastError = true, EntryPoint = "CreateHardLinkW")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    internal static extern bool CreateHardLink(string newFileName, string existingFileName, IntPtr securityAttributes);
}

internal static class WindowsJunctionFixture
{
    internal static void Create(string linkPath, string targetPath)
    {
        Directory.CreateDirectory(linkPath);
        using var handle = CreateFileW(linkPath, 0x40000000, 7, IntPtr.Zero, 3,
            0x02000000 | 0x00200000, IntPtr.Zero);
        if (handle.IsInvalid) throw new System.ComponentModel.Win32Exception(System.Runtime.InteropServices.Marshal.GetLastWin32Error());
        var substitute = @"\??\" + Path.GetFullPath(targetPath);
        var print = Path.GetFullPath(targetPath);
        var substituteBytes = System.Text.Encoding.Unicode.GetBytes(substitute);
        var printBytes = System.Text.Encoding.Unicode.GetBytes(print);
        var pathBuffer = new byte[substituteBytes.Length + sizeof(char) + printBytes.Length + sizeof(char)];
        Buffer.BlockCopy(substituteBytes, 0, pathBuffer, 0, substituteBytes.Length);
        Buffer.BlockCopy(printBytes, 0, pathBuffer, substituteBytes.Length + sizeof(char), printBytes.Length);
        var dataLength = checked((ushort)(8 + pathBuffer.Length));
        var buffer = new byte[8 + dataLength];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(0, 4), 0xA0000003);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(4, 2), dataLength);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(10, 2), (ushort)substituteBytes.Length);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(12, 2), (ushort)(substituteBytes.Length + sizeof(char)));
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(14, 2), (ushort)printBytes.Length);
        Buffer.BlockCopy(pathBuffer, 0, buffer, 16, pathBuffer.Length);
        if (!DeviceIoControl(handle, 0x000900A4, buffer, (uint)buffer.Length, IntPtr.Zero, 0,
                out _, IntPtr.Zero))
            throw new System.ComponentModel.Win32Exception(System.Runtime.InteropServices.Marshal.GetLastWin32Error());
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
    private static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFileW(string path, uint access, uint share,
        IntPtr security, uint creation, uint flags, IntPtr template);
    [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool DeviceIoControl(Microsoft.Win32.SafeHandles.SafeFileHandle handle, uint code,
        byte[] input, uint inputLength, IntPtr output, uint outputLength, out uint returned, IntPtr overlapped);
}
