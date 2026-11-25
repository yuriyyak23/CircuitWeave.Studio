using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace CircuitWeave.Studio.ToolProviders.External;

public static class SlangExecutionPolicy
{
    public static bool IsSourceExecutionEnabled => false;
    public const string SourceExecutionBlockedReason = "slang-server sessions are disabled because the AppContainer can read files outside the selected stage via HDL includes.";
}

/// <summary>
/// Windows x64 slang-server broker. The staged source tree and a pinned executable
/// copy receive read/execute access for a unique, capability-free AppContainer.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsSlangAppContainerRunner : IConfinedDuplexToolRunner
{
    private const ulong HardJobMemoryLimitBytes = 2UL * 1024 * 1024 * 1024;

    public Task RunAsync(ToolLaunchSpec launch,
        Func<Stream, Stream, CancellationToken, Task> session, CancellationToken cancellationToken) =>
#if DEBUG
        RunCoreAsync(launch, session, cancellationToken, testOnlyBoundaryProbe: false);
#else
        RunCoreAsync(launch, session, cancellationToken);
#endif

#if DEBUG
    // Test assembly only: exercises the exact broker/ACL/job path while leaving
    // the product source-execution policy disabled. This method is absent from Release.
    internal Task RunBoundaryProbeAsync(ToolLaunchSpec launch,
        Func<Stream, Stream, CancellationToken, Task> session, CancellationToken cancellationToken) =>
        RunCoreAsync(launch, session, cancellationToken, testOnlyBoundaryProbe: true);

    private async Task RunCoreAsync(ToolLaunchSpec launch,
        Func<Stream, Stream, CancellationToken, Task> session, CancellationToken cancellationToken,
        bool testOnlyBoundaryProbe)
#else
    private async Task RunCoreAsync(ToolLaunchSpec launch,
        Func<Stream, Stream, CancellationToken, Task> session, CancellationToken cancellationToken)
#endif
    {
        if (!OperatingSystem.IsWindows() || RuntimeInformation.OSArchitecture != Architecture.X64)
            throw new PlatformNotSupportedException("The slang AppContainer broker requires Windows x64.");
        if (!string.Equals(Path.GetFileName(launch.ExecutablePath), "slang-server.exe",
                StringComparison.OrdinalIgnoreCase) || launch.Arguments.Count != 0)
            throw new InvalidDataException("Only the fixed slang-server stdio action is supported.");
#if DEBUG
        if (!testOnlyBoundaryProbe && !SlangExecutionPolicy.IsSourceExecutionEnabled)
#else
        if (!SlangExecutionPolicy.IsSourceExecutionEnabled)
#endif
            throw new InvalidDataException("BLOCKED: " + SlangExecutionPolicy.SourceExecutionBlockedReason);

        SafeToolPaths.CheckComponentsNoLinks(launch.WorkingDirectory, directory: true);
        string tempRoot = Path.TrimEndingDirectorySeparator(Path.GetTempPath());
        SafeToolPaths.CheckComponentsNoLinks(tempRoot, directory: true);
        if (!string.Equals(Path.GetDirectoryName(launch.WorkingDirectory), tempRoot,
                StringComparison.OrdinalIgnoreCase) ||
            !Path.GetFileName(launch.WorkingDirectory).StartsWith("cw-slang-", StringComparison.Ordinal))
            throw new InvalidDataException("The broker accepts only a temporary Studio slang stage.");
        AppContainerInputTreeManifest inputTree = launch.AppContainerInputTree ??
            throw new InvalidDataException("The broker requires host-created source-stage pins.");
        DirectoryInfo install = Directory.CreateTempSubdirectory("cw-slang-bin-");
        string copiedExe = Path.Combine(install.FullName, "slang-server.exe");
        string profileName = "CircuitWeave.Slang." + Guid.NewGuid().ToString("N");
        IntPtr sid = IntPtr.Zero;
        bool profileCreated = false;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            await using (FileStream source = new FileStream(launch.ExecutablePath, FileMode.Open,
                FileAccess.Read, FileShare.Read, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan))
            await using (FileStream target = new FileStream(copiedExe, FileMode.CreateNew,
                FileAccess.Write, FileShare.None, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan))
                await source.CopyToAsync(target, cancellationToken);
            string copiedHash = await SafeToolPaths.HashNativeExecutableAsync(copiedExe, cancellationToken);
            if (!copiedHash.Equals(launch.ExecutableSha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The staged slang-server executable does not match its pin.");

            int hr = Native.CreateAppContainerProfile(profileName, profileName,
                "CircuitWeave temporary language server", IntPtr.Zero, 0, out sid);
            if (hr != 0) Marshal.ThrowExceptionForHR(hr);
            profileCreated = true;
            SecurityIdentifier containerSid = new SecurityIdentifier(sid);
            AppContainerInputTreeManifest installTree = new AppContainerInputTreeManifest(
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                { ["slang-server.exe"] = copiedHash }, [""]);
            await using WindowsAppContainerReadOnlyTreeLease installLease =
                await WindowsAppContainerReadOnlyTreeLease.AcquireAsync(install.FullName,
                    installTree.FileSha256, installTree.Directories, containerSid, cancellationToken);
            await using WindowsAppContainerReadOnlyTreeLease stageLease =
                await WindowsAppContainerReadOnlyTreeLease.AcquireAsync(launch.WorkingDirectory,
                    inputTree.FileSha256, inputTree.Directories, containerSid, cancellationToken);
            await RunProcessAsync(copiedExe, launch, sid, session, cancellationToken);
        }
        finally
        {
            if (sid != IntPtr.Zero) Native.FreeSid(sid);
            try
            {
                if (profileCreated)
                {
                    int hr = Native.DeleteAppContainerProfile(profileName);
                    if (hr != 0) Marshal.ThrowExceptionForHR(hr);
                }
            }
            finally
            {
                try
                {
                    SafeToolPaths.CheckComponentsNoLinks(install.FullName, directory: true);
                    File.Delete(copiedExe);
                    install.Delete();
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
        }
    }

    internal static void RestrictTree(string root, SecurityIdentifier containerSid)
    {
        SecurityIdentifier user = WindowsIdentity.GetCurrent().User ??
            throw new InvalidOperationException("The current Windows user SID is unavailable.");
        Stack<string> pending = new Stack<string>();
        pending.Push(root);
        int count = 0;
        while (pending.TryPop(out string? path))
        {
            SafeToolPaths.CheckComponentsNoLinks(path, directory: true);
            DirectorySecurity acl = new DirectorySecurity();
            acl.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
            InheritanceFlags inheritance = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
            acl.AddAccessRule(new FileSystemAccessRule(user, FileSystemRights.FullControl, inheritance,
                PropagationFlags.None, AccessControlType.Allow));
            acl.AddAccessRule(new FileSystemAccessRule(containerSid, FileSystemRights.ReadAndExecute,
                inheritance, PropagationFlags.None, AccessControlType.Allow));
            new DirectoryInfo(path).SetAccessControl(acl);
            foreach (string entry in Directory.EnumerateFileSystemEntries(path))
            {
                if (++count > 1024) throw new InvalidDataException("AppContainer input tree is too large.");
                FileAttributes attributes = File.GetAttributes(entry);
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException("AppContainer input links are not allowed.");
                if ((attributes & FileAttributes.Directory) != 0)
                {
                    pending.Push(entry);
                    continue;
                }
                FileSecurity fileAcl = new FileSecurity();
                fileAcl.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
                fileAcl.AddAccessRule(new FileSystemAccessRule(user, FileSystemRights.FullControl,
                    AccessControlType.Allow));
                fileAcl.AddAccessRule(new FileSystemAccessRule(containerSid, FileSystemRights.ReadAndExecute,
                    AccessControlType.Allow));
                new FileInfo(entry).SetAccessControl(fileAcl);
            }
        }
    }

    private static async Task RunProcessAsync(string executable, ToolLaunchSpec launch, IntPtr sid,
        Func<Stream, Stream, CancellationToken, Task> session, CancellationToken cancellationToken,
        ulong? testOnlyJobMemoryLimitBytes = null)
    {
        ValidateJobMemoryLimit(testOnlyJobMemoryLimitBytes);
        using SafeFileHandle jobHandle = CreateExecutionJob(testOnlyJobMemoryLimitBytes);
        using NativePipe input = NativePipe.Create(parentReads: false);
        using NativePipe output = NativePipe.Create(parentReads: true);
        using NativePipe error = NativePipe.Create(parentReads: true);
        using ProcessAttributes attributes = new ProcessAttributes(sid, input.Child, output.Child, error.Child, jobHandle);
        Native.StartupInfoEx info = new Native.StartupInfoEx
        {
            StartupInfo = new Native.StartupInfo
            {
                Size = Marshal.SizeOf<Native.StartupInfoEx>(),
                Flags = 0x100,
                StdInput = input.Child.DangerousGetHandle(),
                StdOutput = output.Child.DangerousGetHandle(),
                StdError = error.Child.DangerousGetHandle()
            },
            Attributes = attributes.Pointer
        };
        Dictionary<string, string> env = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["SystemRoot"] = Environment.GetEnvironmentVariable("SystemRoot") ??
                throw new InvalidOperationException("SystemRoot is unavailable."),
            ["USERPROFILE"] = launch.WorkingDirectory,
            ["LOCALAPPDATA"] = launch.WorkingDirectory,
            ["APPDATA"] = launch.WorkingDirectory,
            ["TEMP"] = launch.WorkingDirectory,
            ["TMP"] = launch.WorkingDirectory
        };
        string environment = string.Join('\0', env.OrderBy(x => x.Key, StringComparer.OrdinalIgnoreCase)
            .Select(x => x.Key + "=" + x.Value)) + "\0\0";
        nint environmentPtr = Marshal.StringToHGlobalUni(environment);
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            // Suspended permits token checks before untrusted source is read.
            if (!Native.CreateProcess(executable, new StringBuilder("\"" + executable + "\""),
                    IntPtr.Zero, IntPtr.Zero, true, 0x00080000 | 0x00000008 |
                    0x00000400 | 0x00000004, environmentPtr, launch.WorkingDirectory,
                    ref info, out Native.ProcessInformation started))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "AppContainer process creation failed");
            using SafeFileHandle processHandle = new SafeFileHandle(started.Process, ownsHandle: true);
            using SafeFileHandle threadHandle = new SafeFileHandle(started.Thread, ownsHandle: true);
            input.Child.Dispose();
            output.Child.Dispose();
            error.Child.Dispose();
            try
            {
                VerifyProcessInJob(processHandle, jobHandle);
                VerifyAppContainer(processHandle, sid);
                cancellationToken.ThrowIfCancellationRequested();
                if (Native.ResumeThread(threadHandle) == uint.MaxValue)
                    throw new Win32Exception(Marshal.GetLastWin32Error(), "ResumeThread failed");
                using Process process = Process.GetProcessById((int)started.ProcessId);
                using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                using CancellationTokenRegistration registration = linked.Token.Register(() =>
                {
                    if (Native.WaitForSingleObject(processHandle, 0) == 0x102)
                        Native.TerminateJobObject(jobHandle!, 1);
                });
                await using QuotaStream outputStream = new QuotaStream(
                    new FileStream(output.Parent, FileAccess.Read, 4096, isAsync: false),
                    launch.MaximumOutputBytesPerStream, readable: true);
                await using QuotaStream inputStream = new QuotaStream(
                    new FileStream(input.Parent, FileAccess.Write, 4096, isAsync: false),
                    launch.MaximumInputBytes, readable: false);
                await using FileStream errorStream = new FileStream(error.Parent, FileAccess.Read, 4096, isAsync: false);
                Task stderr = DrainAsync(errorStream, Math.Min(launch.MaximumOutputBytesPerStream, 1024 * 1024), linked.Token);
                Task operation = session(outputStream, inputStream, linked.Token);
                Task exit = process.WaitForExitAsync(linked.Token);
                try
                {
                    Task completed = await Task.WhenAny(operation, stderr, exit);
                    if (completed == stderr)
                    {
                        await stderr;
                        throw new IOException("slang-server closed stderr during the session.");
                    }
                    if (completed == exit)
                    {
                        await exit;
                        throw new IOException("slang-server exited during the session.");
                    }
                    await operation;
                    cancellationToken.ThrowIfCancellationRequested();
                }
                finally
                {
                    // Kill before disposing synchronous pipe streams. Otherwise a
                    // pending stderr read can wait forever after the callback faults.
                    linked.Cancel();
                    if (Native.WaitForSingleObject(processHandle, 0) == 0x102)
                        Native.TerminateJobObject(jobHandle!, 1);
                    if (Native.WaitForSingleObject(processHandle, 5000) != 0)
                        throw new IOException("slang-server did not terminate after session.");
                    try { await stderr; }
                    catch (OperationCanceledException) when (linked.IsCancellationRequested) { }
                }
            }
            finally
            {
                EnsureProcessTerminated(processHandle, jobHandle, "slang-server");
            }
        }
        finally { Marshal.FreeHGlobal(environmentPtr); }
    }

    private static SafeFileHandle CreateExecutionJob(ulong? testOnlyMemoryLimitBytes)
    {
        if (UIntPtr.Size != 8)
            throw new PlatformNotSupportedException("AppContainer job limits require x64.");
        ulong memoryLimit = testOnlyMemoryLimitBytes ?? HardJobMemoryLimitBytes;
        if (memoryLimit is < 1024 * 1024 or > HardJobMemoryLimitBytes)
            throw new ArgumentOutOfRangeException(nameof(testOnlyMemoryLimitBytes));

        SafeFileHandle job = Native.CreateJobObject(IntPtr.Zero, null);
        if (job.IsInvalid)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not create tool Job Object.");
        try
        {
            Native.JobObjectExtendedLimitInformation limits = new()
            {
                BasicLimitInformation = new Native.JobObjectBasicLimitInformation
                {
                    // 0x8 ACTIVE_PROCESS, 0x100 PROCESS_MEMORY, 0x200 JOB_MEMORY,
                    // 0x2000 KILL_ON_JOB_CLOSE.
                    LimitFlags = 0x0000_2308,
                    ActiveProcessLimit = 1
                },
                ProcessMemoryLimit = new UIntPtr(memoryLimit),
                JobMemoryLimit = new UIntPtr(memoryLimit)
            };
            uint size = checked((uint)Marshal.SizeOf<Native.JobObjectExtendedLimitInformation>());
            if (size != 144 || !Native.SetInformationJobObject(job, 9, ref limits, size))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not set hard tool Job Object limits.");
            if (!Native.SetHandleInformation(job, 1, 0))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not make tool Job Object non-inheritable.");
            return job;
        }
        catch
        {
            job.Dispose();
            throw;
        }
    }

    private static void ValidateJobMemoryLimit(ulong? testOnlyMemoryLimitBytes)
    {
        if (UIntPtr.Size != 8)
            throw new PlatformNotSupportedException("AppContainer job limits require x64.");
        if (testOnlyMemoryLimitBytes is ulong value &&
            (value < 1024 * 1024 || value > HardJobMemoryLimitBytes))
            throw new ArgumentOutOfRangeException(nameof(testOnlyMemoryLimitBytes));
    }

    private static async Task DrainAsync(Stream stream, int limit, CancellationToken token)
    {
        byte[] buffer = new byte[4096];
        int count = 0;
        while (true)
        {
            int read = await stream.ReadAsync(buffer, token);
            if (read == 0) return;
            count = checked(count + read);
            if (count > limit) throw new InvalidDataException("slang-server stderr exceeded its limit.");
        }
    }

    // Shared Windows confinement machinery for a fixed, one-shot Yosys action.
    // The caller supplies only a broker-validated argument string.
    internal static async Task<ToolProcessResult> RunOneShotAsync(string executable,
        string arguments, ToolLaunchSpec launch, IntPtr sid, CancellationToken cancellationToken,
        string? privateTempDirectory = null,
        byte[]? probeInput = null, bool testOnlyLessPrivileged = false, bool testOnlyObserveToken = false,
        ulong? testOnlyJobMemoryLimitBytes = null, Action<SafeFileHandle>? testOnlyTokenObserver = null,
        Action<uint, string, string, string>? testOnlyAfterProcessCreate = null,
        string? testOnlyAppContainerProfileName = null, Action<uint>? childCreated = null,
        IReadOnlyDictionary<string, string>? additionalEnvironment = null,
        long maximumPrivateTempBytes = WindowsAppContainerRunJournal.MaximumPrivateTempBytes)
    {
        ValidateJobMemoryLimit(testOnlyJobMemoryLimitBytes);
        if (maximumPrivateTempBytes is < 1 or > WindowsAppContainerRunJournal.MaximumPrivateTempBytes)
            throw new ArgumentOutOfRangeException(nameof(maximumPrivateTempBytes));
        privateTempDirectory ??= launch.WorkingDirectory; // direct test probes use a read-only stage and do not require scratch writes.
        privateTempDirectory = SafeToolPaths.RequireCanonicalAbsolute(privateTempDirectory);
        SafeToolPaths.CheckComponentsNoLinks(privateTempDirectory, directory: true);
        if (probeInput is { Length: > 1024 }) throw new ArgumentException("Probe input exceeds 1024 bytes.");
        using SafeFileHandle jobHandle = CreateExecutionJob(testOnlyJobMemoryLimitBytes);
        using NativePipe input = NativePipe.Create(parentReads: false);
        using NativePipe output = NativePipe.Create(parentReads: true);
        using NativePipe error = NativePipe.Create(parentReads: true);
        using ProcessAttributes attributes = new ProcessAttributes(sid, input.Child, output.Child, error.Child,
            jobHandle, testOnlyLessPrivileged);
        Native.StartupInfoEx info = new Native.StartupInfoEx
        {
            StartupInfo = new Native.StartupInfo
            {
                Size = Marshal.SizeOf<Native.StartupInfoEx>(), Flags = 0x100,
                StdInput = input.Child.DangerousGetHandle(), StdOutput = output.Child.DangerousGetHandle(),
                StdError = error.Child.DangerousGetHandle()
            },
            Attributes = attributes.Pointer
        };
        Dictionary<string, string> env = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["SystemRoot"] = Environment.GetEnvironmentVariable("SystemRoot") ?? throw new InvalidOperationException("SystemRoot is unavailable."),
            ["USERPROFILE"] = privateTempDirectory, ["LOCALAPPDATA"] = privateTempDirectory,
            ["APPDATA"] = privateTempDirectory, ["TEMP"] = privateTempDirectory, ["TMP"] = privateTempDirectory
        };
        if (additionalEnvironment is not null)
        {
            HashSet<string> allowed = new(StringComparer.OrdinalIgnoreCase)
                { "PATH", "IVERILOG_ROOT", "YOSYSHQ_ROOT" };
            foreach ((string key, string value) in additionalEnvironment)
            {
                if (!allowed.Contains(key) || env.ContainsKey(key) || string.IsNullOrEmpty(value) ||
                    value.IndexOfAny(['\0', '\r', '\n']) >= 0)
                    throw new InvalidDataException("Invalid fixed-action AppContainer environment override.");
                env.Add(key, value);
            }
        }
        string environment = string.Join('\0', env.OrderBy(x => x.Key, StringComparer.OrdinalIgnoreCase)
            .Select(x => x.Key + "=" + x.Value)) + "\0\0";
        nint environmentPtr = Marshal.StringToHGlobalUni(environment);
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!Native.CreateProcess(executable, new StringBuilder("\"" + executable + "\" " + arguments),
                    IntPtr.Zero, IntPtr.Zero, true, 0x00080000 | 0x00000008 | 0x00000400 | 0x00000004,
                    environmentPtr, launch.WorkingDirectory, ref info, out Native.ProcessInformation started))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "AppContainer process creation failed");
            using SafeFileHandle processHandle = new SafeFileHandle(started.Process, ownsHandle: true);
            using SafeFileHandle threadHandle = new SafeFileHandle(started.Thread, ownsHandle: true);
            input.Child.Dispose(); output.Child.Dispose(); error.Child.Dispose();
            try
            {
                VerifyProcessInJob(processHandle, jobHandle);
                childCreated?.Invoke(started.ProcessId);
                testOnlyAfterProcessCreate?.Invoke(started.ProcessId,
                    Path.GetDirectoryName(executable) ?? throw new InvalidDataException("Child executable has no parent directory."),
                    launch.WorkingDirectory,
                    testOnlyAppContainerProfileName ?? throw new InvalidDataException("Test-only AppContainer profile name is missing."));
                bool observeToken = testOnlyObserveToken || testOnlyTokenObserver is not null;
                VerifyAppContainer(processHandle, sid, testOnlyLessPrivileged || observeToken,
                    observeToken ? testOnlyLessPrivileged ? 0x4u : 0x6u : null);
                if (testOnlyTokenObserver is not null)
                {
                    if (!Native.OpenProcessToken(processHandle, 0x000Au, out SafeFileHandle? observedToken))
                        throw new Win32Exception(Marshal.GetLastWin32Error(), "Test-only OpenProcessToken failed");
                    using (observedToken) testOnlyTokenObserver(observedToken);
                }
                cancellationToken.ThrowIfCancellationRequested();
                if (Native.ResumeThread(threadHandle) == uint.MaxValue)
                    throw new Win32Exception(Marshal.GetLastWin32Error(), "ResumeThread failed");
                if (probeInput is not null)
                {
                    await using FileStream stdin = new FileStream(input.Parent, FileAccess.Write, 4096, isAsync: false);
                    await stdin.WriteAsync(probeInput, cancellationToken);
                }
                else input.Parent.Dispose();
                using Process process = Process.GetProcessById((int)started.ProcessId);
                using CancellationTokenSource quota = new CancellationTokenSource();
                using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, quota.Token);
                using CancellationTokenRegistration registration = linked.Token.Register(() =>
                {
                    if (Native.WaitForSingleObject(processHandle, 0) == 0x102)
                        Native.TerminateJobObject(jobHandle!, 1);
                });
                await using FileStream stdout = new FileStream(output.Parent, FileAccess.Read, 4096, isAsync: false);
                await using FileStream stderr = new FileStream(error.Parent, FileAccess.Read, 4096, isAsync: false);
                Task<byte[]> outTask = CaptureAsync(stdout, launch.MaximumOutputBytesPerStream, quota, linked.Token);
                Task<byte[]> errTask = CaptureAsync(stderr, launch.MaximumOutputBytesPerStream, quota, linked.Token);
                Task scratchTask = EnforcePrivateTempQuotaAsync(privateTempDirectory,
                    maximumPrivateTempBytes, quota, linked.Token);
                try
                {
                    await Task.WhenAll(outTask, errTask, process.WaitForExitAsync(linked.Token));
                    quota.Cancel();
                    try { await scratchTask; } catch (OperationCanceledException) { }
                    return new ToolProcessResult(process.ExitCode, await outTask, await errTask, false);
                }
                catch (OperationCanceledException) when (quota.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
                {
                    return new ToolProcessResult(-1, [], [], true);
                }
            }
            finally
            {
                EnsureProcessTerminated(processHandle, jobHandle, "Confined tool");
            }
        }
        finally { Marshal.FreeHGlobal(environmentPtr); }
    }

    private static async Task EnforcePrivateTempQuotaAsync(string root, long limit,
        CancellationTokenSource quota, CancellationToken token)
    {
        using PeriodicTimer timer = new(TimeSpan.FromMilliseconds(50));
        while (await timer.WaitForNextTickAsync(token))
        {
            long bytes = 0;
            int entries = 0;
            Stack<string> pending = new();
            pending.Push(root);
            while (pending.TryPop(out string? directory))
            {
                foreach (string entry in Directory.EnumerateFileSystemEntries(directory))
                {
                    if (++entries > 4096 || Path.GetRelativePath(root, entry).Count(c => c == Path.DirectorySeparatorChar) > 16)
                    {
                        quota.Cancel();
                        return;
                    }
                    FileAttributes attributes = File.GetAttributes(entry);
                    if ((attributes & FileAttributes.ReparsePoint) != 0)
                    {
                        quota.Cancel();
                        return;
                    }
                    if ((attributes & FileAttributes.Directory) != 0) pending.Push(entry);
                    else
                    {
                        bytes = checked(bytes + new FileInfo(entry).Length);
                        if (bytes > limit)
                        {
                            quota.Cancel();
                            return;
                        }
                    }
                }
            }
        }
    }

    private static async Task<byte[]> CaptureAsync(Stream stream, int limit,
        CancellationTokenSource quota, CancellationToken token)
    {
        using MemoryStream captured = new MemoryStream();
        byte[] buffer = new byte[4096];
        while (true)
        {
            int read = await stream.ReadAsync(buffer, token);
            if (read == 0) return captured.ToArray();
            if (captured.Length + read > limit)
            {
                quota.Cancel();
                throw new OperationCanceledException(quota.Token);
            }
            captured.Write(buffer, 0, read);
        }
    }

    private static void EnsureProcessTerminated(SafeFileHandle processHandle,
        SafeFileHandle? jobHandle, string processName)
    {
        uint state = Native.WaitForSingleObject(processHandle, 0);
        if (state == 0) return;
        if (state != 0x102)
            throw new Win32Exception(Marshal.GetLastWin32Error(), $"Could not inspect {processName} process state.");

        // Process creation is suspended until after token verification and job assignment.
        // If either step fails, there is no job yet to terminate the child; directly kill
        // the still-suspended process so it cannot outlive this runner.
        bool jobTerminated = jobHandle is not null && Native.TerminateJobObject(jobHandle, 1);
        if (!jobTerminated && !Native.TerminateProcess(processHandle, 1))
        {
            // The child may have exited between the initial wait and termination.
            // Preserve that successful race outcome instead of masking the original failure.
            state = Native.WaitForSingleObject(processHandle, 0);
            if (state == 0) return;
            throw new Win32Exception(Marshal.GetLastWin32Error(), $"Could not terminate {processName} process or job.");
        }

        state = Native.WaitForSingleObject(processHandle, 5000);
        if (state == 0) return;
        if (state == 0x102 && Native.TerminateProcess(processHandle, 1) &&
            Native.WaitForSingleObject(processHandle, 5000) == 0)
            return;
        throw new IOException($"{processName} did not terminate after runner cleanup.");
    }

    private static void VerifyProcessInJob(SafeFileHandle processHandle, SafeFileHandle jobHandle)
    {
        if (!Native.IsProcessInJob(processHandle, jobHandle, out bool inJob))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not verify tool Job Object assignment.");
        if (!inJob)
            throw new InvalidDataException("Windows did not assign the new process to its Job Object at creation.");
    }

    private static void VerifyAppContainer(SafeFileHandle process, IntPtr expectedSid,
        bool testOnlyObserveToken = false, uint? testOnlyExpectedPackageAccess = null)
    {
        if (!Native.OpenProcessToken(process, testOnlyObserveToken ? 0x000Au : 0x0008u, out SafeFileHandle? token))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "OpenProcessToken failed");
        using (token)
        {
            nint value = Marshal.AllocHGlobal(IntPtr.Size);
            try
            {
                if (!Native.GetTokenInformation(token, 29, value, sizeof(int), out _))
                    throw new Win32Exception(Marshal.GetLastWin32Error(), "TokenIsAppContainer failed");
                if (Marshal.ReadInt32(value) != 1)
                    throw new InvalidDataException("The launched process is not an AppContainer.");
                if (testOnlyObserveToken)
                {
                    // Test-only observation; these group attributes alone are not a
                    // supported LPAC identity check or a filesystem boundary proof.
                    PrintTestPackageGroups(token, 2, "groups", expectedSid);
                    PrintTestPackageGroups(token, 11, "restricted groups", expectedSid);
                    Console.WriteLine("Test token has restricted SID list: " + Native.IsTokenRestricted(token));
                    uint granted = PrintTestPackageAccess(token);
                    if (testOnlyExpectedPackageAccess is uint expected && granted != expected)
                        throw new InvalidDataException($"Unexpected test token package ACL grants: 0x{granted:X}; expected 0x{expected:X}.");
                }
                Native.GetTokenInformation(token, 31, IntPtr.Zero, 0, out int required);
                if (required < IntPtr.Size || required > 4096)
                    throw new InvalidDataException("Invalid AppContainer SID token size.");
                nint sidInformation = Marshal.AllocHGlobal(required);
                try
                {
                    if (!Native.GetTokenInformation(token, 31, sidInformation, required, out _))
                        throw new Win32Exception(Marshal.GetLastWin32Error(), "TokenAppContainerSid failed");
                    if (!Native.EqualSid(Marshal.ReadIntPtr(sidInformation), expectedSid))
                        throw new InvalidDataException("The launched AppContainer identity differs.");
                }
                finally { Marshal.FreeHGlobal(sidInformation); }
            }
            finally { Marshal.FreeHGlobal(value); }
        }
    }

    private static uint PrintTestPackageAccess(SafeFileHandle token)
    {
        // Synthetic in-memory descriptor: no filesystem ACL is modified.
        RawSecurityDescriptor descriptor = new RawSecurityDescriptor("O:SYG:SYD:(A;;0x7;;;WD)(A;;0x2;;;S-1-15-2-1)(A;;0x4;;;S-1-15-2-2)");
        byte[] bytes = new byte[descriptor.BinaryLength]; descriptor.GetBinaryForm(bytes, 0);
        nint sd = Marshal.AllocHGlobal(bytes.Length);
        nint privileges = Marshal.AllocHGlobal(1024);
        try
        {
            Marshal.Copy(bytes, 0, sd, bytes.Length);
            if (!Native.DuplicateToken(token, 2, out SafeFileHandle? impersonation))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Test token duplication failed");
            using (impersonation)
            {
                Native.GenericMapping mapping = new Native.GenericMapping { GenericRead = 1, GenericWrite = 2, GenericExecute = 4, GenericAll = 7 };
                uint size = 1024;
                if (!Native.AccessCheck(sd, impersonation, 0x02000000, ref mapping, privileges, ref size,
                        out uint granted, out bool allowed))
                    throw new Win32Exception(Marshal.GetLastWin32Error(), "Test AccessCheck failed");
                Console.WriteLine($"Test token synthetic package ACL: allowed={allowed}, granted=0x{granted:X}");
                if (!allowed) throw new InvalidDataException("Test token was denied synthetic package ACL read.");
                return granted;
            }
        }
        finally { Marshal.FreeHGlobal(privileges); Marshal.FreeHGlobal(sd); }
    }

    private static void PrintTestPackageGroups(SafeFileHandle token, int infoClass, string label,
        IntPtr expectedAppContainerSid)
    {
        Native.GetTokenInformation(token, infoClass, IntPtr.Zero, 0, out int required);
        if (required is < 8 or > 65536) throw new InvalidDataException("Invalid token group size.");
        nint buffer = Marshal.AllocHGlobal(required);
        try
        {
            if (!Native.GetTokenInformation(token, infoClass, buffer, required, out _))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Token group query failed");
            int count = Marshal.ReadInt32(buffer);
            int stride = IntPtr.Size == 8 ? 16 : 8;
            int offset = IntPtr.Size == 8 ? 8 : 4;
            if (count < 0 || count > (required - offset) / stride) throw new InvalidDataException("Invalid token groups.");
            List<string> observations = new List<string>();
            for (int i = 0; i < count; i++)
            {
                nint item = IntPtr.Add(buffer, offset + i * stride);
                string sid = new SecurityIdentifier(Marshal.ReadIntPtr(item)).Value;
                if (sid is "S-1-15-2-1" or "S-1-15-2-2" ||
                    new SecurityIdentifier(sid).Equals(new SecurityIdentifier(expectedAppContainerSid)))
                    observations.Add(sid + "=0x" + Marshal.ReadInt32(item, IntPtr.Size).ToString("X"));
            }
            Console.WriteLine("Test token " + label + " (AAP/ARP group entries): " +
                (observations.Count == 0 ? "none" : string.Join(", ", observations)));
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    private sealed class NativePipe : IDisposable
    {
        public SafeFileHandle Parent { get; }
        public SafeFileHandle Child { get; }
        private NativePipe(SafeFileHandle parent, SafeFileHandle child) => (Parent, Child) = (parent, child);
        public static NativePipe Create(bool parentReads)
        {
            Native.SecurityAttributes security = new Native.SecurityAttributes
                { Length = Marshal.SizeOf<Native.SecurityAttributes>(), InheritHandle = true };
            if (!Native.CreatePipe(out SafeFileHandle? read, out SafeFileHandle? write, ref security, 0))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "CreatePipe failed");
            SafeFileHandle parent = parentReads ? read : write;
            SafeFileHandle child = parentReads ? write : read;
            if (!Native.SetHandleInformation(parent, 1, 0))
            {
                read.Dispose();
                write.Dispose();
                throw new Win32Exception(Marshal.GetLastWin32Error(), "SetHandleInformation failed");
            }
            return new NativePipe(parent, child);
        }
        public void Dispose() { Parent.Dispose(); Child.Dispose(); }
    }

    private sealed class ProcessAttributes : IDisposable
    {
        public IntPtr Pointer { get; private set; }
        private bool _initialized;
        private readonly List<IntPtr> _values = [];
        public ProcessAttributes(IntPtr sid, SafeFileHandle input, SafeFileHandle output, SafeFileHandle error,
            SafeFileHandle job, bool testOnlyLessPrivileged = false)
        {
            nuint size = 0;
            int count = testOnlyLessPrivileged ? 5 : 4;
            Native.InitializeProcThreadAttributeList(IntPtr.Zero, count, 0, ref size);
            Pointer = Marshal.AllocHGlobal(checked((int)size));
            try
            {
                if (!Native.InitializeProcThreadAttributeList(Pointer, count, 0, ref size))
                    throw new Win32Exception(Marshal.GetLastWin32Error(), "Attribute list initialization failed");
                _initialized = true;
                nint caps = Allocate(Marshal.SizeOf<Native.SecurityCapabilities>());
                Marshal.StructureToPtr(new Native.SecurityCapabilities { AppContainerSid = sid }, caps, false);
                Update(0x20009, caps, Marshal.SizeOf<Native.SecurityCapabilities>());
                nint handles = Allocate(IntPtr.Size * 3);
                Marshal.WriteIntPtr(handles, 0, input.DangerousGetHandle());
                Marshal.WriteIntPtr(handles, IntPtr.Size, output.DangerousGetHandle());
                Marshal.WriteIntPtr(handles, IntPtr.Size * 2, error.DangerousGetHandle());
                Update(0x20002, handles, IntPtr.Size * 3);
                nint jobs = Allocate(IntPtr.Size);
                Marshal.WriteIntPtr(jobs, job.DangerousGetHandle());
                Update(0x2000d, jobs, IntPtr.Size); // PROC_THREAD_ATTRIBUTE_JOB_LIST
                nint childPolicy = Allocate(sizeof(int));
                Marshal.WriteInt32(childPolicy, 1);
                Update(0x2000e, childPolicy, sizeof(int));
                if (testOnlyLessPrivileged)
                {
                    nint policy = Allocate(sizeof(int));
                    Marshal.WriteInt32(policy, 1); // PROCESS_CREATION_ALL_APPLICATION_PACKAGES_OPT_OUT
                    Update(0x2000f, policy, sizeof(int));
                }
            }
            catch { Dispose(); throw; }
        }
        private IntPtr Allocate(int size) { nint ptr = Marshal.AllocHGlobal(size); _values.Add(ptr); return ptr; }
        private void Update(int attribute, IntPtr value, int size)
        {
            if (!Native.UpdateProcThreadAttribute(Pointer, 0, (nuint)attribute, value,
                    (nuint)size, IntPtr.Zero, IntPtr.Zero))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Process security attribute failed");
        }
        public void Dispose()
        {
            if (Pointer != IntPtr.Zero)
            {
                if (_initialized) Native.DeleteProcThreadAttributeList(Pointer);
                Marshal.FreeHGlobal(Pointer);
                Pointer = IntPtr.Zero;
            }
            foreach (nint value in _values) Marshal.FreeHGlobal(value);
            _values.Clear();
        }
    }

    private sealed class QuotaStream(Stream inner, int limit, bool readable) : Stream
    {
        private long _total;
        public override bool CanRead => readable;
        public override bool CanSeek => false;
        public override bool CanWrite => !readable;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() => inner.Flush();
        public override Task FlushAsync(CancellationToken token) => inner.FlushAsync(token);
        public override int Read(byte[] buffer, int offset, int count) => Count(inner.Read(buffer, offset, count));
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default) =>
            Count(await inner.ReadAsync(buffer, token));
        public override void Write(byte[] buffer, int offset, int count)
        { Count(count); inner.Write(buffer, offset, count); }
        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken token = default)
        { Count(buffer.Length); await inner.WriteAsync(buffer, token); }
        private int Count(int count)
        {
            _total = checked(_total + count);
            if (_total > limit) throw new InvalidDataException("Duplex stream exceeded its byte limit.");
            return count;
        }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        protected override void Dispose(bool disposing) { if (disposing) inner.Dispose(); base.Dispose(disposing); }
        public override async ValueTask DisposeAsync() { await inner.DisposeAsync(); GC.SuppressFinalize(this); }
    }

    internal static class Native
    {
        [StructLayout(LayoutKind.Sequential)] internal struct SecurityAttributes
        { public int Length; public IntPtr Descriptor; [MarshalAs(UnmanagedType.Bool)] public bool InheritHandle; }
        [StructLayout(LayoutKind.Sequential)] internal struct SecurityCapabilities
        { public IntPtr AppContainerSid; public IntPtr Capabilities; public uint CapabilityCount; public uint Reserved; }
        [StructLayout(LayoutKind.Sequential)] internal struct GenericMapping
        { public uint GenericRead, GenericWrite, GenericExecute, GenericAll; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] internal struct StartupInfo
        {
            public int Size; public string? Reserved; public string? Desktop; public string? Title;
            public uint X, Y, XSize, YSize, XCountChars, YCountChars, FillAttribute, Flags;
            public ushort ShowWindow, Reserved2; public IntPtr Reserved2Pointer, StdInput, StdOutput, StdError;
        }
        [StructLayout(LayoutKind.Sequential)] internal struct StartupInfoEx
        { public StartupInfo StartupInfo; public IntPtr Attributes; }
        [StructLayout(LayoutKind.Sequential)] internal struct ProcessInformation
        { public IntPtr Process, Thread; public uint ProcessId, ThreadId; }
        [StructLayout(LayoutKind.Sequential)] internal struct JobObjectBasicLimitInformation
        {
            public long PerProcessUserTimeLimit, PerJobUserTimeLimit;
            public uint LimitFlags;
            public UIntPtr MinimumWorkingSetSize, MaximumWorkingSetSize;
            public uint ActiveProcessLimit;
            public UIntPtr Affinity;
            public uint PriorityClass, SchedulingClass;
        }
        [StructLayout(LayoutKind.Sequential)] internal struct JobObjectIoCounters
        {
            public ulong ReadOperationCount, WriteOperationCount, OtherOperationCount;
            public ulong ReadTransferCount, WriteTransferCount, OtherTransferCount;
        }
        [StructLayout(LayoutKind.Sequential)] internal struct JobObjectExtendedLimitInformation
        {
            public JobObjectBasicLimitInformation BasicLimitInformation;
            public JobObjectIoCounters IoInfo;
            public UIntPtr ProcessMemoryLimit, JobMemoryLimit;
            public UIntPtr PeakProcessMemoryUsed, PeakJobMemoryUsed;
        }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "CreateJobObjectW")]
        internal static extern SafeFileHandle CreateJobObject(IntPtr securityAttributes, string? name);
        [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool SetInformationJobObject(SafeFileHandle job, int informationClass,
            ref JobObjectExtendedLimitInformation information, uint informationLength);
        [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool IsProcessInJob(SafeFileHandle process, SafeFileHandle job,
            [MarshalAs(UnmanagedType.Bool)] out bool result);
        [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool TerminateJobObject(SafeFileHandle job, uint exitCode);
        [DllImport("userenv.dll", CharSet = CharSet.Unicode)] internal static extern int CreateAppContainerProfile(
            string name, string display, string description, IntPtr capabilities, uint count, out IntPtr sid);
        [DllImport("userenv.dll", CharSet = CharSet.Unicode)] internal static extern int DeleteAppContainerProfile(string name);
        [DllImport("advapi32.dll")] internal static extern IntPtr FreeSid(IntPtr sid);
        [DllImport("advapi32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool OpenProcessToken(SafeFileHandle process, uint access, out SafeFileHandle token);
        [DllImport("advapi32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetTokenInformation(SafeFileHandle token, int kind, IntPtr info, int length, out int returned);
        [DllImport("advapi32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool DuplicateToken(SafeFileHandle token, int level, out SafeFileHandle duplicate);
        [DllImport("advapi32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool IsTokenRestricted(SafeFileHandle token);
        [DllImport("advapi32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool AccessCheck(IntPtr descriptor, SafeFileHandle token, uint desiredAccess,
            ref GenericMapping mapping, IntPtr privileges, ref uint privilegeLength, out uint grantedAccess,
            [MarshalAs(UnmanagedType.Bool)] out bool accessStatus);
        [DllImport("advapi32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool EqualSid(IntPtr left, IntPtr right);
        [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool CreatePipe(out SafeFileHandle read, out SafeFileHandle write, ref SecurityAttributes security, uint size);
        [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool SetHandleInformation(SafeFileHandle handle, uint mask, uint flags);
        [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool InitializeProcThreadAttributeList(IntPtr list, int count, int flags, ref nuint size);
        [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool UpdateProcThreadAttribute(IntPtr list, uint flags, nuint attribute,
            IntPtr value, nuint size, IntPtr previous, IntPtr returned);
        [DllImport("kernel32.dll")] internal static extern void DeleteProcThreadAttributeList(IntPtr list);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "CreateProcessW")]
        [return: MarshalAs(UnmanagedType.Bool)] internal static extern bool CreateProcess(string application,
            StringBuilder commandLine, IntPtr processAttributes, IntPtr threadAttributes,
            [MarshalAs(UnmanagedType.Bool)] bool inheritHandles, uint flags, IntPtr environment,
            string workingDirectory, ref StartupInfoEx startup, out ProcessInformation process);
        [DllImport("kernel32.dll", SetLastError = true)] internal static extern uint ResumeThread(SafeFileHandle thread);
        [DllImport("kernel32.dll", SetLastError = true)] internal static extern uint WaitForSingleObject(SafeFileHandle handle, uint timeout);
        [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool TerminateProcess(SafeFileHandle process, uint code);
    }
}
