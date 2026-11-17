using Microsoft.Win32.SafeHandles;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>Starts a normal-user viewer atomically in a private kill-on-close job.</summary>
internal sealed class WindowsGtkWaveJobProcess : IDisposable
{
    private readonly SafeFileHandle _job;
    private readonly SafeFileHandle _processHandle;
    private readonly SafeFileHandle _threadHandle;
    private bool _disposed;

    private WindowsGtkWaveJobProcess(SafeFileHandle job, SafeFileHandle process, SafeFileHandle thread,
        uint processId, SafeFileHandle stdout, SafeFileHandle stderr)
    {
        _job = job;
        _processHandle = process;
        _threadHandle = thread;
        ProcessId = checked((int)processId);
        FileStream? output = null;
        try
        {
            output = new FileStream(stdout, FileAccess.Read, 4096, isAsync: false);
            StandardError = new FileStream(stderr, FileAccess.Read, 4096, isAsync: false);
            StandardOutput = output;
        }
        catch { output?.Dispose(); throw; }
    }

    public int ProcessId { get; }
    public Stream StandardOutput { get; }
    public Stream StandardError { get; }

    public static WindowsGtkWaveJobProcess Start(string executable, IReadOnlyList<string> arguments,
        string workingDirectory, IReadOnlyDictionary<string, string> environment)
    {
        if (!OperatingSystem.IsWindows() || IntPtr.Size != 8)
            throw new PlatformNotSupportedException("GTKWave lifecycle jobs require Windows x64.");
        SafeFileHandle job = Native.CreateJobObject(IntPtr.Zero, null);
        if (job.IsInvalid) { job.Dispose(); throw Error("CreateJobObject failed"); }
        SafeFileHandle? outRead = null, outWrite = null, errRead = null, errWrite = null, stdin = null;
        SafeFileHandle? process = null, thread = null;
        IntPtr attributes = IntPtr.Zero;
        List<IntPtr> allocations = [];
        bool attributesInitialized = false;
        try
        {
            Native.JobObjectExtendedLimitInformation limits = new()
            {
                BasicLimitInformation = new Native.JobObjectBasicLimitInformation
                {
                    LimitFlags = 0x2008, // KILL_ON_JOB_CLOSE | ACTIVE_PROCESS
                    ActiveProcessLimit = MaximumActiveProcesses
                }
            };
            if (!Native.SetInformationJobObject(job, 9, ref limits,
                    checked((uint)Marshal.SizeOf<Native.JobObjectExtendedLimitInformation>())))
                throw Error("Could not enable kill-on-close for GTKWave job");
            if (!Native.SetHandleInformation(job, 1, 0)) throw Error("Could not protect GTKWave job handle");

            Native.SecurityAttributes pipeSecurity = new() { Length = Marshal.SizeOf<Native.SecurityAttributes>(), InheritHandle = true };
            if (!Native.CreatePipe(out outRead, out outWrite, ref pipeSecurity, 0) ||
                !Native.CreatePipe(out errRead, out errWrite, ref pipeSecurity, 0))
                throw Error("Could not create GTKWave output pipes");
            if (!Native.SetHandleInformation(outRead, 1, 0) || !Native.SetHandleInformation(errRead, 1, 0))
                throw Error("Could not make GTKWave read pipes non-inheritable");
            stdin = Native.CreateFile("NUL", 0x80000000, 3, ref pipeSecurity, 3, 0x80, IntPtr.Zero);
            if (stdin.IsInvalid) throw Error("Could not open NUL for GTKWave stdin");

            nuint attributeBytes = 0;
            Native.InitializeProcThreadAttributeList(IntPtr.Zero, 2, 0, ref attributeBytes);
            attributes = Marshal.AllocHGlobal(checked((int)attributeBytes));
            if (!Native.InitializeProcThreadAttributeList(attributes, 2, 0, ref attributeBytes))
                throw Error("Could not initialize GTKWave process attributes");
            attributesInitialized = true;
            IntPtr jobs = Allocate(IntPtr.Size);
            Marshal.WriteIntPtr(jobs, job.DangerousGetHandle());
            Update(0x2000d, jobs, IntPtr.Size); // PROC_THREAD_ATTRIBUTE_JOB_LIST
            IntPtr handles = Allocate(IntPtr.Size * 3);
            Marshal.WriteIntPtr(handles, 0, stdin.DangerousGetHandle());
            Marshal.WriteIntPtr(handles, IntPtr.Size, outWrite.DangerousGetHandle());
            Marshal.WriteIntPtr(handles, IntPtr.Size * 2, errWrite.DangerousGetHandle());
            Update(0x20002, handles, IntPtr.Size * 3); // PROC_THREAD_ATTRIBUTE_HANDLE_LIST

            Native.StartupInfoEx startup = new()
            {
                StartupInfo = new Native.StartupInfo
                {
                    Size = Marshal.SizeOf<Native.StartupInfoEx>(),
                    Flags = 0x00000100 | 0x00000001, // USESTDHANDLES | USESHOWWINDOW
                    ShowWindow = 1,
                    StdInput = stdin.DangerousGetHandle(),
                    StdOutput = outWrite.DangerousGetHandle(),
                    StdError = errWrite.DangerousGetHandle()
                },
                Attributes = attributes
            };
            string commandLine = Quote(executable) + string.Concat(arguments.Select(a => " " + Quote(a)));
            string block = string.Join('\0', environment.OrderBy(x => x.Key, StringComparer.OrdinalIgnoreCase)
                .Select(x => x.Key + "=" + x.Value)) + "\0\0";
            IntPtr env = Marshal.StringToHGlobalUni(block);
            try
            {
                Native.ProcessInformation info = new Native.ProcessInformation();
                if (!Native.CreateProcess(executable, new StringBuilder(commandLine), IntPtr.Zero, IntPtr.Zero,
                        true, 0x00080000 | 0x00000004 | 0x00000400, env, workingDirectory,
                        ref startup, out info))
                    throw Error("GTKWave process creation failed");
                process = new SafeFileHandle(info.Process, ownsHandle: true);
                thread = new SafeFileHandle(info.Thread, ownsHandle: true);
                // The job was attached by the creation attribute before any user code could run.
            }
            finally { Marshal.FreeHGlobal(env); }

            outWrite.Dispose(); outWrite = null;
            errWrite.Dispose(); errWrite = null;
            stdin.Dispose(); stdin = null;
            if (Native.ResumeThread(thread) == uint.MaxValue) throw Error("Could not resume GTKWave");
            WindowsGtkWaveJobProcess result = new(job, process, thread,
                Native.GetProcessId(process), outRead, errRead);
            job = null!; process = null; thread = null; outRead = null; errRead = null;
            return result;

            IntPtr Allocate(int size)
            {
                IntPtr value = Marshal.AllocHGlobal(size);
                allocations.Add(value);
                return value;
            }
            void Update(int attribute, IntPtr value, int size)
            {
                if (!Native.UpdateProcThreadAttribute(attributes, 0, (nuint)attribute, value,
                        (nuint)size, IntPtr.Zero, IntPtr.Zero)) throw Error("Could not set GTKWave process attributes");
            }
        }
        catch (Exception startFailure)
        {
            bool quiescent = job is null || job.IsInvalid;
            if (!quiescent)
            {
                Native.TerminateJobObject(job!, 1);
                bool rootExited = process is null || Native.WaitForSingleObject(process, 5000) == 0;
                bool jobEmpty = WaitForJobQuiescence(job!, TimeSpan.FromSeconds(5));
                quiescent = rootExited && jobEmpty;
            }
            if (!quiescent)
                throw new WindowsGtkWaveStartException("GTKWave startup failed and the attached job did not become quiescent; invocation files must be retained.", startFailure, mayHaveLiveProcesses: true);
            throw;
        }
        finally
        {
            if (attributes != IntPtr.Zero)
            {
                if (attributesInitialized) Native.DeleteProcThreadAttributeList(attributes);
                Marshal.FreeHGlobal(attributes);
            }
            foreach (IntPtr allocation in allocations) Marshal.FreeHGlobal(allocation);
            outRead?.Dispose(); outWrite?.Dispose(); errRead?.Dispose(); errWrite?.Dispose(); stdin?.Dispose();
            process?.Dispose(); thread?.Dispose(); job?.Dispose();
        }
    }

    public bool RootHasExited => Native.WaitForSingleObject(_processHandle, 0) == 0;
    public int RootExitCode => Native.GetExitCodeProcess(_processHandle, out uint code) && code != uint.MaxValue
        ? unchecked((int)code) : -1;
    public async Task<bool> HasActiveProcessesAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return await Task.FromResult(GetActiveProcessCount() != 0);
    }
    public Task<bool> IsQuiescentAsync() => Task.FromResult(GetActiveProcessCount() == 0);
    public uint ActiveProcessCount => GetActiveProcessCount();
    private uint GetActiveProcessCount()
    {
        byte[] info = new byte[48];
        if (!Native.QueryInformationJobObject(_job, 1, info, (uint)info.Length, out uint returned) || returned < 48)
            throw Error("Could not query GTKWave job activity");
        return BitConverter.ToUInt32(info, 40);
    }
    public async Task WaitForQuiescenceAsync(CancellationToken token)
    {
        while (true)
        {
            token.ThrowIfCancellationRequested();
            if (GetActiveProcessCount() == 0) return;
            await Task.Delay(40, token);
        }
    }
    private static bool WaitForJobQuiescence(SafeFileHandle job, TimeSpan timeout)
    {
        System.Diagnostics.Stopwatch timer = System.Diagnostics.Stopwatch.StartNew();
        do
        {
            byte[] info = new byte[48];
            if (!Native.QueryInformationJobObject(job, 1, info, (uint)info.Length, out uint returned) || returned < 48)
                return false;
            if (BitConverter.ToUInt32(info, 40) == 0) return true;
            Thread.Sleep(25);
        } while (timer.Elapsed < timeout);
        return false;
    }
    public void Terminate() { if (!Native.TerminateJobObject(_job, 1)) throw Error("Could not terminate GTKWave job"); }
    public void CloseOutputPipes() { StandardOutput.Dispose(); StandardError.Dispose(); }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        StandardOutput.Dispose(); StandardError.Dispose();
        _threadHandle.Dispose(); _processHandle.Dispose(); _job.Dispose();
    }

    private static string Quote(string value)
    {
        StringBuilder result = new StringBuilder(value.Length + 2).Append('"');
        int slashes = 0;
        foreach (char c in value)
        {
            if (c == '\\') { slashes++; continue; }
            if (c == '"') result.Append('\\', slashes * 2 + 1).Append('"');
            else { result.Append('\\', slashes).Append(c); }
            slashes = 0;
        }
        result.Append('\\', slashes * 2).Append('"');
        return result.ToString();
    }
    public const uint MaximumActiveProcesses = 16;
    private static Win32Exception Error(string message) => new(Marshal.GetLastWin32Error(), message);

    private static class Native
    {
        [StructLayout(LayoutKind.Sequential)] internal struct SecurityAttributes
        { public int Length; public IntPtr Descriptor; [MarshalAs(UnmanagedType.Bool)] public bool InheritHandle; }
        [StructLayout(LayoutKind.Sequential)] internal struct StartupInfo
        {
            public int Size; public string? Reserved; public string? Desktop; public string? Title;
            public uint X, Y, XSize, YSize, XCountChars, YCountChars, FillAttribute, Flags;
            public ushort ShowWindow, Reserved2; public IntPtr Reserved2Pointer, StdInput, StdOutput, StdError;
        }
        [StructLayout(LayoutKind.Sequential)] internal struct StartupInfoEx { public StartupInfo StartupInfo; public IntPtr Attributes; }
        [StructLayout(LayoutKind.Sequential)] internal struct ProcessInformation { public IntPtr Process, Thread; public uint ProcessId, ThreadId; }
        [StructLayout(LayoutKind.Sequential)] internal struct JobObjectBasicLimitInformation
        { public long PerProcessUserTimeLimit, PerJobUserTimeLimit; public uint LimitFlags; public UIntPtr MinimumWorkingSetSize, MaximumWorkingSetSize; public uint ActiveProcessLimit; public UIntPtr Affinity; public uint PriorityClass, SchedulingClass; }
        [StructLayout(LayoutKind.Sequential)] internal struct JobObjectIoCounters
        { public ulong ReadOperationCount, WriteOperationCount, OtherOperationCount, ReadTransferCount, WriteTransferCount, OtherTransferCount; }
        [StructLayout(LayoutKind.Sequential)] internal struct JobObjectExtendedLimitInformation
        { public JobObjectBasicLimitInformation BasicLimitInformation; public JobObjectIoCounters IoInfo; public UIntPtr ProcessMemoryLimit, JobMemoryLimit, PeakProcessMemoryUsed, PeakJobMemoryUsed; }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "CreateJobObjectW")] internal static extern SafeFileHandle CreateJobObject(IntPtr attrs, string? name);
        [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] internal static extern bool SetInformationJobObject(SafeFileHandle job, int cls, ref JobObjectExtendedLimitInformation info, uint size);
        [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] internal static extern bool QueryInformationJobObject(SafeFileHandle job, int cls, [Out] byte[] info, uint size, out uint returned);
        [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] internal static extern bool TerminateJobObject(SafeFileHandle job, uint code);
        [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] internal static extern bool CreatePipe(out SafeFileHandle read, out SafeFileHandle write, ref SecurityAttributes attrs, uint size);
        [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] internal static extern bool SetHandleInformation(SafeFileHandle handle, uint mask, uint flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "CreateFileW")] internal static extern SafeFileHandle CreateFile(string name, uint access, uint share, ref SecurityAttributes attrs, uint creation, uint flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] internal static extern bool InitializeProcThreadAttributeList(IntPtr list, int count, int flags, ref nuint size);
        [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] internal static extern bool UpdateProcThreadAttribute(IntPtr list, uint flags, nuint attribute, IntPtr value, nuint size, IntPtr previous, IntPtr returned);
        [DllImport("kernel32.dll")] internal static extern void DeleteProcThreadAttributeList(IntPtr list);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "CreateProcessW")] [return: MarshalAs(UnmanagedType.Bool)] internal static extern bool CreateProcess(string application, StringBuilder commandLine, IntPtr processAttrs, IntPtr threadAttrs, [MarshalAs(UnmanagedType.Bool)] bool inheritHandles, uint flags, IntPtr environment, string workingDirectory, ref StartupInfoEx startup, out ProcessInformation info);
        [DllImport("kernel32.dll", SetLastError = true)] internal static extern uint ResumeThread(SafeFileHandle thread);
        [DllImport("kernel32.dll", SetLastError = true)] internal static extern uint WaitForSingleObject(SafeFileHandle handle, uint milliseconds);
        [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] internal static extern bool GetExitCodeProcess(SafeFileHandle process, out uint exitCode);
        [DllImport("kernel32.dll", SetLastError = true)] internal static extern uint GetProcessId(SafeFileHandle process);
    }
}

internal sealed class WindowsGtkWaveStartException(string message, Exception inner, bool mayHaveLiveProcesses)
    : IOException(message, inner)
{
    public bool MayHaveLiveProcesses { get; } = mayHaveLiveProcesses;
}
