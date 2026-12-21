using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace CircuitWeave.Studio.WaveformViewers;

/// <summary>Viewer selection is UI-owned; never deserialize a viewer command from project metadata.</summary>
public enum ViewerKind { Surfer, GtkWave }
public enum ViewerStatus { Blocked, Cancelled, Launched, Failed, CleanupUnconfirmed }

public sealed record ViewerOpenRequest(
    ViewerKind Viewer,
    string WaveformPath,
    IReadOnlyList<string>? ExtraArguments = null,
    string? ExpectedWaveformSha256 = null);

/// <summary>
/// A profile must originate from a trusted, host-injected approval registry, not from a
/// workspace/project/trace file. Approved is a registry decision, not a cryptographic signature.
/// </summary>
public sealed record ApprovedViewerProfile(
    string ProfileId, ViewerKind Viewer, string ExecutablePath,
    string ExecutableSha256, bool Approved);

public interface IApprovedViewerProfileSource
{
    ValueTask<ApprovedViewerProfile?> FindAsync(ViewerKind viewer, CancellationToken cancellationToken);
}

/// <summary>Only the UI action handler (or an injected test approval) should call this.</summary>
public interface IViewerUserConsent
{
    ValueTask<bool> ConfirmAsync(ViewerLaunchPreview preview, CancellationToken cancellationToken);
}

public sealed record ViewerLaunchPreview(
    string ProfileId, ViewerKind Viewer, string ExecutablePath,
    string ExecutableSha256, string WaveformPath, long WaveformBytes,
    string Format, string Notice)
{
    // The real observed bytes, not a self-reported project digest. Included in
    // the consent snapshot so equal-length replacements cannot bypass approval.
    public string WaveformSha256 { get; init; } = string.Empty;
}

public sealed record ViewerProcessInvocation(
    string ExecutablePath, IReadOnlyList<string> Arguments, TimeSpan StartupObservation);

/// <param name="ExitCode">Null when still running after the bounded startup observation.</param>
public sealed record ViewerProcessOutcome(int? ExitCode, string? Diagnostic = null)
{
    public bool OwnershipTransferred { get; init; }
}

public interface IViewerProcessRunner
{
    Task<ViewerProcessOutcome> RunAsync(ViewerProcessInvocation invocation, CancellationToken cancellationToken);
}

public sealed record ViewerOpenResult(ViewerStatus Status, string Diagnostic, ViewerLaunchPreview? Preview = null)
{
    public bool Launched => Status == ViewerStatus.Launched;
    // True records a completed handoff, not an observed viewer exit.
    public bool StartedAndRunning { get; init; }
}

/// <summary>
/// Safe, read-only file handoff. PreviewAsync never launches; OpenAfterUserActionAsync
/// requires a trusted approved profile, affirmative consent, and a revalidated preflight.
/// This class neither evaluates RTL nor assigns verification/trust evidence.
/// </summary>
public sealed class WaveformViewerAdapter(
    IApprovedViewerProfileSource profiles,
    IViewerUserConsent consent,
    IViewerProcessRunner runner)
{
    private const long MaxExecutableBytes = 256L * 1024 * 1024;
    private const long MaxWaveformBytes = 8L * 1024 * 1024 * 1024;
    private const int MaxDiagnosticChars = 240;
    private static readonly TimeSpan StartupObservation = TimeSpan.FromMilliseconds(750);

    public async Task<ViewerOpenResult> PreviewAsync(
        ViewerOpenRequest request, CancellationToken cancellationToken = default)
    {
        try
        {
            ViewerLaunchPreview preview = await PrepareAsync(request, cancellationToken).ConfigureAwait(false);
            return new(ViewerStatus.Blocked, "NOT RUN — explicit UI approval required.", preview);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return new(ViewerStatus.Cancelled, "Cancelled.");
        }
        catch (Exception ex) when (IsInputOrIoError(ex))
        {
            return new(ViewerStatus.Blocked, "Blocked: " + ex.GetType().Name + ": " + Bound(ex.Message));
        }
    }

    /// <summary>
    /// Call exclusively from an explicit user action. Merely loading a project or
    /// inspecting a manifest must not call this method. Never takes a command line.
    /// </summary>
    public async Task<ViewerOpenResult> OpenAfterUserActionAsync(
        ViewerOpenRequest request, CancellationToken cancellationToken = default)
    {
        try
        {
            ViewerLaunchPreview before = await PrepareAsync(request, cancellationToken).ConfigureAwait(false);
            if (!await consent.ConfirmAsync(before, cancellationToken).ConfigureAwait(false))
                return new(ViewerStatus.Blocked, "Blocked: explicit user approval declined.", before);

            // Compare the actual bytes as well as approved tool, path and size.
            // A same-length replacement must not inherit consent from the old file.
            ViewerLaunchPreview after = await PrepareAsync(request, cancellationToken).ConfigureAwait(false);
            if (after != before ||
                !string.Equals(after.WaveformSha256, before.WaveformSha256,
                    StringComparison.Ordinal))
                return new(ViewerStatus.Blocked, "Blocked: launch target changed during approval.", after);

            cancellationToken.ThrowIfCancellationRequested();
            ViewerProcessInvocation invocation = new ViewerProcessInvocation(
                after.ExecutablePath, Array.AsReadOnly(new[] { after.WaveformPath }), StartupObservation);
            ViewerProcessOutcome? outcome = await runner.RunAsync(invocation, cancellationToken).ConfigureAwait(false);
            // Only a trusted runner's explicit committed handoff, not a generic
            // success-shaped result from a non-cooperative runner, wins late cancellation.
            bool transferred = outcome is { ExitCode: null, OwnershipTransferred: true };
            if (!transferred) cancellationToken.ThrowIfCancellationRequested();
            if (outcome is null)
                return new(ViewerStatus.Failed, "Viewer runner returned no outcome.", after);
            string diagnostic = Bound(outcome.Diagnostic);
            if (outcome.ExitCode is int code && code != 0)
                return new(ViewerStatus.Failed,
                    "Viewer exited nonzero (" + code + "). " + diagnostic, after);
            return new(ViewerStatus.Launched,
                "Viewer handoff started; hardware verification NOT RUN. " + diagnostic, after)
                { StartedAndRunning = transferred };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return new(ViewerStatus.Cancelled, "Cancelled.");
        }
        catch (Exception ex) when (IsInputOrIoError(ex))
        {
            return new(ViewerStatus.Blocked, "Blocked: " + ex.GetType().Name + ".");
        }
    }

    private async Task<ViewerLaunchPreview> PrepareAsync(
        ViewerOpenRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ct.ThrowIfCancellationRequested();
        if (!Enum.IsDefined(request.Viewer) || request.ExtraArguments is { Count: > 0 })
            throw new InvalidDataException("Unsupported viewer or extra arguments.");

        string path = ValidateAbsoluteLocalPath(request.WaveformPath);
        string ext = Path.GetExtension(path);
        if (ext.Equals(".ghw", StringComparison.OrdinalIgnoreCase) && request.Viewer != ViewerKind.GtkWave)
            throw new InvalidDataException("GHW handoff is available only for GTKWave; select VCD or FST for this viewer.");
        if (!ext.Equals(".vcd", StringComparison.OrdinalIgnoreCase) &&
            !ext.Equals(".fst", StringComparison.OrdinalIgnoreCase) &&
            !ext.Equals(".ghw", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Unsupported waveform format; select VCD, FST or GTKWave GHW.");
        ApprovedViewerProfile? profile = await profiles.FindAsync(request.Viewer, ct).ConfigureAwait(false);
        if (profile is null || !profile.Approved || profile.Viewer != request.Viewer ||
            string.IsNullOrWhiteSpace(profile.ProfileId) ||
            !IsHexSha256(profile.ExecutableSha256))
            throw new InvalidDataException("No approved pinned viewer profile.");

        string toolPath = ValidateAbsoluteLocalPath(profile.ExecutablePath);
        string suffix = Path.GetExtension(toolPath);
        if (new[] { ".sh", ".bat", ".cmd", ".ps1", ".py", ".js", ".vbs" }
            .Contains(suffix, StringComparer.OrdinalIgnoreCase) ||
            (OperatingSystem.IsWindows() && !suffix.Equals(".exe", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("Shell wrappers and scripts are forbidden.");

        // Verify executable *bytes* against the host-approved profile (never a manifest hash).
        await using (FileStream executable = OpenLocalReadOnly(toolPath, MaxExecutableBytes))
        {
            byte[] head = new byte[4];
            if (await executable.ReadAsync(head, ct).ConfigureAwait(false) != head.Length ||
                !IsNativeBinaryHeader(head))
                throw new InvalidDataException("The viewer is not a native executable.");
            if (!OperatingSystem.IsWindows())
            {
                UnixFileMode mode = File.GetUnixFileMode(toolPath);
                if ((mode & (UnixFileMode.UserExecute | UnixFileMode.GroupExecute |
                             UnixFileMode.OtherExecute)) == 0)
                    throw new InvalidDataException("Viewer executable bit is missing.");
            }
            executable.Position = 0;
            string digest = Convert.ToHexString(
                await SHA256.HashDataAsync(executable, ct).ConfigureAwait(false));
            if (!digest.Equals(profile.ExecutableSha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Pinned viewer digest mismatch.");
        }

        long waveformBytes;
        string waveformSha256;
        await using (FileStream waveform = OpenLocalReadOnly(path, MaxWaveformBytes))
        {
            waveformBytes = waveform.Length;
            if (ext.Equals(".ghw", StringComparison.OrdinalIgnoreCase))
            {
                // Header sanity check only; do not claim to parse or validate GHW data.
                if (waveformBytes <= 16) throw new InvalidDataException("Incomplete GHW file.");
                byte[] header = new byte[16];
                await waveform.ReadExactlyAsync(header, ct).ConfigureAwait(false);
                if (!header.AsSpan(0, 9).SequenceEqual("GHDLwave\n"u8) || header[9] != 16 ||
                    header[10] != 0 || header[11] > 1 || header[12] is not (1 or 2) || header[15] != 0)
                    throw new InvalidDataException("Unrecognized GHW header.");
            }
            else if (ext.Equals(".fst", StringComparison.OrdinalIgnoreCase))
            {
                // Bounded signature sniffing, not FST decoding. libfst supports
                // both FST_BL_HDR (0) and FST_BL_ZWRAPPER (254).
                if (waveformBytes < 20)
                    throw new InvalidDataException("Empty or placeholder FST.");
                byte[] head = new byte[(int)Math.Min(waveformBytes, 330)];
                await waveform.ReadExactlyAsync(head, ct).ConfigureAwait(false);
                if (head[0] == 0)
                {
                    // 330-byte header alone is incomplete. Most native writers
                    // populate the 128-byte simulation version field at offset 74.
                    if (waveformBytes <= 330 ||
                        BinaryPrimitives.ReadUInt64BigEndian(head.AsSpan(1, 8)) != 329 ||
                        !head.AsSpan(74, 128).ContainsAnyInRange((byte)0x20, (byte)0x7e))
                        throw new InvalidDataException("Unrecognized native FST header.");
                }
                else if (head[0] == 254)
                {
                    // Wrapped file begins [0xFE][8-byte section length][8-byte
                    // uncompressed length][gzip stream]. libfst fills section
                    // length with the complete file length minus the tag byte;
                    // zero denotes an unfinished write.
                    ulong sectionLength = BinaryPrimitives.ReadUInt64BigEndian(head.AsSpan(1, 8));
                    ulong unpacked = BinaryPrimitives.ReadUInt64BigEndian(head.AsSpan(9, 8));
                    if (waveformBytes < 35 || sectionLength != (ulong)waveformBytes - 1 ||
                        unpacked <= 330 || unpacked > (ulong)MaxWaveformBytes ||
                        head[17] != 0x1f || head[18] != 0x8b)
                        throw new InvalidDataException("Unrecognized wrapped FST header.");
                }
                else
                    throw new InvalidDataException("Unrecognized FST block type.");
            }
            else
            {
                // A bounded sanity check, not a claim that the VCD is valid.
                byte[] head = new byte[(int)Math.Min(waveformBytes, 4096)];
                int count = await waveform.ReadAsync(head, ct).ConfigureAwait(false);
                string start = Encoding.ASCII.GetString(head, 0, count);
                if (!start.Contains("$end", StringComparison.Ordinal) ||
                    !(start.Contains("$date", StringComparison.Ordinal) ||
                      start.Contains("$version", StringComparison.Ordinal) ||
                      start.Contains("$timescale", StringComparison.Ordinal) ||
                      start.Contains("$scope", StringComparison.Ordinal) ||
                      start.Contains("$var", StringComparison.Ordinal)))
                    throw new InvalidDataException("Unrecognized VCD header.");
            }

            // Always capture the observed bytes, even when the caller did not
            // supply an expected digest. The second preflight compares this
            // value to detect equal-length changes across UI approval.
            if (request.ExpectedWaveformSha256 is not null &&
                !IsHexSha256(request.ExpectedWaveformSha256))
                throw new InvalidDataException("Invalid waveform byte digest.");
            waveform.Position = 0;
            waveformSha256 = Convert.ToHexString(
                await SHA256.HashDataAsync(waveform, ct).ConfigureAwait(false));
            if (request.ExpectedWaveformSha256 is not null &&
                !waveformSha256.Equals(request.ExpectedWaveformSha256,
                    StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Waveform digest mismatch.");
        }

        return new ViewerLaunchPreview(profile.ProfileId, request.Viewer, toolPath,
            profile.ExecutableSha256.ToLowerInvariant(), path, waveformBytes,
            ext[1..].ToUpperInvariant(),
            "Read-only candidate waveform handoff; NOT RUN / UNQUALIFIED RTL verification.")
        {
            WaveformSha256 = waveformSha256
        };
    }

    private static FileStream OpenLocalReadOnly(string path, long maxBytes)
    {
        RejectReparseComponents(path);
        FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            81920, FileOptions.Asynchronous | FileOptions.SequentialScan);
        if (stream.Length is <= 0 || stream.Length > maxBytes)
        {
            stream.Dispose();
            throw new InvalidDataException("File size outside permitted bounds.");
        }
        return stream;
    }

    private static string ValidateAbsoluteLocalPath(string? candidate)
    {
        if (string.IsNullOrWhiteSpace(candidate) || candidate.Length > 4096 ||
            candidate.Any(char.IsControl) || !Path.IsPathFullyQualified(candidate) ||
            candidate.StartsWith("//", StringComparison.Ordinal) ||
            candidate.StartsWith(@"\\", StringComparison.Ordinal) ||
            !string.Equals(candidate, Path.GetFullPath(candidate), StringComparison.Ordinal))
            throw new InvalidDataException("Expected a canonical absolute local file path.");
        // A mapped network drive is not treated as a local handoff on Windows.
        if (OperatingSystem.IsWindows() && candidate.AsSpan(Path.GetPathRoot(candidate)!.Length).Contains(':'))
            throw new InvalidDataException("Alternate data streams are not supported.");
        if (OperatingSystem.IsWindows() &&
            new DriveInfo(Path.GetPathRoot(candidate)!).DriveType == DriveType.Network)
            throw new InvalidDataException("Network drives are not trusted local paths.");
        RejectReparseComponents(candidate);
        return candidate;
    }

    private static void RejectReparseComponents(string path)
    {
        string root = Path.GetPathRoot(path)!;
        if ((File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Reparse-point root denied.");
        string current = root;
        foreach (string component in path[root.Length..].Split(
                     [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
                     StringSplitOptions.None))
        {
            if (component.Length == 0 || component is "." or "..")
                throw new InvalidDataException("Noncanonical path components.");
            current = Path.Combine(current, component);
            if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Symbolic links and junctions denied.");
        }
    }

    private static bool IsHexSha256(string? value) =>
        value is { Length: 64 } && value.All(Uri.IsHexDigit);

    private static bool IsNativeBinaryHeader(ReadOnlySpan<byte> head)
    {
        if (OperatingSystem.IsWindows())
            return head[0] == (byte)'M' && head[1] == (byte)'Z';
        if (OperatingSystem.IsLinux())
            return head[0] == 0x7f && head[1] == (byte)'E' &&
                   head[2] == (byte)'L' && head[3] == (byte)'F';
        if (OperatingSystem.IsMacOS())
            return (head[0] == 0xfe && head[1] == 0xed && head[2] == 0xfa &&
                    (head[3] == 0xce || head[3] == 0xcf)) ||
                   ((head[0] == 0xce || head[0] == 0xcf) && head[1] == 0xfa &&
                    head[2] == 0xed && head[3] == 0xfe) ||
                   (head[0] == 0xca && head[1] == 0xfe && head[2] == 0xba && head[3] == 0xbe);
        return false;
    }

    private static bool IsInputOrIoError(Exception ex) =>
        ex is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException or
            InvalidOperationException or TimeoutException or PlatformNotSupportedException or
            System.Security.SecurityException or System.ComponentModel.Win32Exception;

    private static string Bound(string? text)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        int length = Math.Min(text.Length, MaxDiagnosticChars);
        return new string(text.AsSpan(0, length).ToArray().Select(c =>
            char.IsControl(c) ? ' ' : c).ToArray());
    }
}
