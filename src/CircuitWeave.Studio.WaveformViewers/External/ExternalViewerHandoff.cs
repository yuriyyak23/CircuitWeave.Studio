// SPDX-License-Identifier: GPL-3.0-only
// EXT03: narrow, host-approved file handoff. This is not a waveform renderer or executor.
using System.Security.Cryptography;
using System.Text.RegularExpressions;

using CircuitWeave.Studio.WaveformViewers;

namespace CircuitWeave.Studio.WaveformViewers.External;

public enum ExternalViewerProduct { Surfer, GtkWave, WaveCrux, RohdWave, VaporView }

/// <summary>Documentation of published capabilities, not evidence of a tested local installation.</summary>
public sealed record ExternalViewerCapability(
    ExternalViewerProduct Product, IReadOnlyList<string> AdvertisedFormats,
    string PublishedPlatform, string SourceNavigation, string LocalHandoffPolicy);

public static class ExternalViewerDiscovery
{
    public static IReadOnlyList<ExternalViewerCapability> Catalog { get; } =
        Array.AsReadOnly(new[]
        {
            new ExternalViewerCapability(ExternalViewerProduct.Surfer, Array.AsReadOnly(new[] { "VCD", "FST", "GHW" }),
                "Windows/Linux/macOS (upstream)", "Depends on external source mapping",
                "Existing WaveformViewerAdapter: VCD/FST only"),
            new ExternalViewerCapability(ExternalViewerProduct.GtkWave, Array.AsReadOnly(new[] { "VCD", "FST", "GHW" }),
                "Windows/Linux/macOS (distribution-specific)", "External editor/Tcl integration; not Studio cross-probe",
                "Existing WaveformViewerAdapter: VCD/FST/GHW header preflight"),
            new ExternalViewerCapability(ExternalViewerProduct.WaveCrux, Array.AsReadOnly(new[] { "VCD", "FST", "GHW" }),
                "Windows/Linux/macOS (upstream)", "WCP/CXP documented; disabled in Studio",
                "Host-provisioned approved native CLI and one-shot broker required"),
            new ExternalViewerCapability(ExternalViewerProduct.RohdWave, Array.AsReadOnly(new[] { "VCD", "FST", "GHW" }),
                "Flutter/web/VS Code; documented Linux CLI", "Conditional ROHD source maps",
                "BLOCKED on Windows: no reviewed WinUI/native CLI wrapper"),
            new ExternalViewerCapability(ExternalViewerProduct.VaporView, Array.AsReadOnly(new[] { "VCD", "FST", "GHW" }),
                "VS Code extension", "VS Code integration only", "BLOCKED: manual VS Code alternative")
        });
}

/// <summary>
/// All fields are supplied by the trusted UI snapshot, never from project manifests.
/// The byte hash and version are mandatory; the version identifies the immutable producer snapshot.
/// </summary>
public sealed record ExternalViewerOpenRequest(
    ExternalViewerProduct Product, string WaveformPath, string WaveformSha256,
    string WaveformVersion, IReadOnlyList<string>? ExtraArguments = null);

/// <summary>
/// Trusted host projection over its EXISTING approval registry. Never populate from project JSON.
/// NativeFileArgumentReviewed must only be true for a separately audited upstream CLI contract.
/// </summary>
public sealed record ExternalViewerApprovedProfile(
    string ProfileId, ExternalViewerProduct Product, string ToolVersion,
    string ExecutablePath, string ExecutableSha256, bool Approved,
    bool NativeFileArgumentReviewed);

public interface IExternalViewerApprovedProfileSource
{
    ValueTask<ExternalViewerApprovedProfile?> FindAsync(
        ExternalViewerProduct product, CancellationToken cancellationToken);
}

/// <summary>Host-owned one-use capability issued only by a real UI gesture.</summary>
public interface IExternalViewerGestureGrant
{
    bool TryConsume();
}

public sealed record ExternalViewerLaunchPreview(
    ExternalViewerProduct Product, string ProfileId, string ToolVersion, string ExecutablePath,
    string ExecutableSha256, string WaveformPath, string WaveformSha256, long WaveformBytes,
    string WaveformVersion, string Format)
{
    public string Notice => "Candidate viewer handoff; NO RTL verification or source proof.";
}

/// <summary>Consent dialog must show the EXACT path/hash/version/format from this preview.</summary>
public interface IExternalViewerLaunchConsent
{
    ValueTask<bool> ConfirmAsync(ExternalViewerLaunchPreview preview, CancellationToken cancellationToken);
}

/// <summary>
/// Host-only adapter to the EXISTING ApprovedToolBridge/ApprovedStudioToolExecutor.
/// Implementations MUST pin exact argv [WaveformPath], native binary SHA and version,
/// consume a one-use approved action and return Blocked if no such action exists.
/// This interface does not confer permission and does not launch a process by itself.
/// </summary>
public interface IExternalApprovedToolHandoff
{
    Task<ExternalHandoffReceipt> ExecuteApprovedAsync(
        ExternalViewerLaunchPreview approvedPreview, CancellationToken cancellationToken);
}

public enum ExternalHandoffOutcome { Blocked, AcceptedUnqualified, Failed, Cancelled }
public sealed record ExternalHandoffReceipt(ExternalHandoffOutcome Outcome, string Diagnostic);
public sealed record ExternalViewerOpenResult(
    ViewerStatus Status, string Diagnostic,
    ExternalViewerLaunchPreview? Candidate = null,
    ViewerLaunchPreview? Existing = null)
{
    // Not serialized, and not settable by callers outside this assembly.
    // A public status string or user-constructed record is NOT a launch attestation.
    internal ExternalViewerHandoffProof? TrustedCompletion { get; init; }
}

/// <summary>
/// Internal, single-use launch attestation issued only after the trusted host bridge
/// reports successful (still UNQUALIFIED) one-shot execution. No public factory exists.
/// </summary>
internal sealed class ExternalViewerHandoffProof(ExternalViewerLaunchPreview originalPreview)
{
    private int _claimed;

    internal bool TryClaim(ExternalViewerLaunchPreview candidate) =>
        ReferenceEquals(candidate, originalPreview) &&
        Interlocked.CompareExchange(ref _claimed, 1, 0) == 0;
}

/// <summary>
/// Reuses WaveformViewerAdapter for the two existing viewers. WaveCrux is opt-in only;
/// ROHD and VaporView are deliberately blocked (no fake WinUI or web integration).
/// No CLI, shell, localhost port, web content or provider is taken from waveform metadata.
/// </summary>
public sealed class ExternalViewerHandoff(
    WaveformViewerAdapter baseline,
    IExternalViewerApprovedProfileSource profiles,
    IExternalViewerLaunchConsent consent,
    IExternalApprovedToolHandoff? approvedExecutorBridge = null)
{
    public async Task<ExternalViewerOpenResult> PreviewAsync(
        ExternalViewerOpenRequest request, CancellationToken cancellationToken = default)
    {
        try
        {
            ValidateRequest(request);
            if (request.Product is ExternalViewerProduct.Surfer or ExternalViewerProduct.GtkWave)
            {
                ViewerOpenResult result = await baseline.PreviewAsync(ToBaseline(request), cancellationToken)
                    .ConfigureAwait(false);
                return new(result.Status, result.Diagnostic, Existing: result.Preview);
            }
            if (request.Product != ExternalViewerProduct.WaveCrux)
                return new(ViewerStatus.Blocked, "BLOCKED: no verified WinUI/Windows wrapper or VS Code bridge.");

            ExternalViewerLaunchPreview preview = await PrepareWaveCruxAsync(request, cancellationToken).ConfigureAwait(false);
            return new(ViewerStatus.Blocked, "NOT RUN: explicit gesture and approval required.", preview);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return new(ViewerStatus.Cancelled, "Cancelled.");
        }
        catch (Exception ex) when (ExpectedFailure(ex))
        {
            return new(ViewerStatus.Blocked, "Blocked: preflight " + ex.GetType().Name + ".");
        }
    }

    /// <summary>Only call in a user-click/keyboard handler with a host-issued, single-use grant.</summary>
    public async Task<ExternalViewerOpenResult> OpenAfterUserGestureAsync(
        ExternalViewerOpenRequest request, IExternalViewerGestureGrant gesture,
        CancellationToken cancellationToken = default)
    {
        if (gesture is null || !gesture.TryConsume())
            return new(ViewerStatus.Blocked, "Blocked: no fresh explicit user gesture.");
        try
        {
            ValidateRequest(request);
            cancellationToken.ThrowIfCancellationRequested();
            if (request.Product is ExternalViewerProduct.Surfer or ExternalViewerProduct.GtkWave)
            {
                ViewerOpenResult result = await baseline.OpenAfterUserActionAsync(ToBaseline(request), cancellationToken)
                    .ConfigureAwait(false);
                return new(result.Status, result.Diagnostic, Existing: result.Preview);
            }
            if (request.Product != ExternalViewerProduct.WaveCrux)
                return new(ViewerStatus.Blocked, "BLOCKED: no reviewed native wrapper for this viewer.");
            if (approvedExecutorBridge is null)
                return new(ViewerStatus.Blocked, "BLOCKED: no host-injected ApprovedToolExecutor bridge.");

            ExternalViewerLaunchPreview before = await PrepareWaveCruxAsync(request, cancellationToken).ConfigureAwait(false);
            if (!await consent.ConfirmAsync(before, cancellationToken).ConfigureAwait(false))
                return new(ViewerStatus.Blocked, "Blocked: user declined exact handoff.", before);
            ExternalViewerLaunchPreview after = await PrepareWaveCruxAsync(request, cancellationToken).ConfigureAwait(false);
            if (before != after)
                return new(ViewerStatus.Blocked, "Blocked: pinned tool or waveform changed during consent.", after);

            cancellationToken.ThrowIfCancellationRequested();
            ExternalHandoffReceipt? receipt = await approvedExecutorBridge.ExecuteApprovedAsync(after, cancellationToken)
                .ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            if (receipt is null)
                return new(ViewerStatus.Failed, "No approved tool receipt.", after);
            // Even a successful executor receipt is a candidate handoff, never Verified.
            return receipt.Outcome switch
            {
                ExternalHandoffOutcome.AcceptedUnqualified =>
                    new ExternalViewerOpenResult(ViewerStatus.Launched,
                        "UNQUALIFIED host-approved handoff; verification NOT RUN.", after)
                    {
                        TrustedCompletion = new ExternalViewerHandoffProof(after)
                    },
                ExternalHandoffOutcome.Cancelled => new(ViewerStatus.Cancelled, "Cancelled.", after),
                ExternalHandoffOutcome.Failed => new(ViewerStatus.Failed, "Approved tool handoff failed.", after),
                _ => new(ViewerStatus.Blocked, "Approved tool bridge refused handoff.", after)
            };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return new(ViewerStatus.Cancelled, "Cancelled.");
        }
        catch (Exception ex) when (ExpectedFailure(ex))
        {
            return new(ViewerStatus.Blocked, "Blocked: preflight " + ex.GetType().Name + ".");
        }
    }

    private static ViewerOpenRequest ToBaseline(ExternalViewerOpenRequest request) =>
        new(request.Product == ExternalViewerProduct.Surfer ? ViewerKind.Surfer : ViewerKind.GtkWave,
            request.WaveformPath, request.ExtraArguments, request.WaveformSha256);

    private async Task<ExternalViewerLaunchPreview> PrepareWaveCruxAsync(
        ExternalViewerOpenRequest request, CancellationToken cancellationToken)
    {
        ExternalViewerApprovedProfile? profile = await profiles.FindAsync(ExternalViewerProduct.WaveCrux, cancellationToken)
            .ConfigureAwait(false);
        if (profile is null || !profile.Approved || !profile.NativeFileArgumentReviewed ||
            profile.Product != ExternalViewerProduct.WaveCrux ||
            !ExternalPinnedFile.ValidId(profile.ProfileId) ||
            !ExternalPinnedFile.ValidId(profile.ToolVersion) ||
            !ExternalPinnedFile.IsSha(profile.ExecutableSha256))
            throw new InvalidDataException("Missing audited, pinned host profile.");

        string toolPath = ExternalPinnedFile.CanonicalLocalPath(profile.ExecutablePath);
        if (OperatingSystem.IsWindows() &&
            !Path.GetExtension(toolPath).Equals(".exe", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Windows requires a native .exe.");
        if (ExternalPinnedFile.ForbiddenScript(toolPath))
            throw new InvalidDataException("Scripts and shell wrappers are forbidden.");

        string toolHash = await ExternalPinnedFile.HashAsync(toolPath, 256L * 1024 * 1024, true,
            cancellationToken).ConfigureAwait(false);
        if (!toolHash.Equals(profile.ExecutableSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Tool pin mismatch.");

        string wavePath = ExternalPinnedFile.CanonicalLocalPath(request.WaveformPath);
        string format = Path.GetExtension(wavePath).ToUpperInvariant();
        if (format is not (".VCD" or ".FST" or ".GHW"))
            throw new InvalidDataException("Unsupported waveform extension.");
        long waveBytes = new FileInfo(wavePath).Length;
        string waveHash = await ExternalPinnedFile.HashAsync(wavePath, 8L * 1024 * 1024 * 1024,
            false, cancellationToken).ConfigureAwait(false);
        if (!waveHash.Equals(request.WaveformSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Wrong/stale waveform bytes.");

        return new(ExternalViewerProduct.WaveCrux, profile.ProfileId, profile.ToolVersion, toolPath,
            toolHash, wavePath, waveHash, waveBytes, request.WaveformVersion, format[1..]);
    }

    private static void ValidateRequest(ExternalViewerOpenRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Enum.IsDefined(request.Product) || !ExternalPinnedFile.IsSha(request.WaveformSha256) ||
            !ExternalPinnedFile.ValidId(request.WaveformVersion) ||
            request.ExtraArguments is { Count: > 0 })
            throw new InvalidDataException("Invalid viewer, pin, snapshot version or extra argv.");
    }

    private static bool ExpectedFailure(Exception ex) =>
        ex is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException
            or InvalidOperationException or System.Security.SecurityException
            or PlatformNotSupportedException or System.ComponentModel.Win32Exception;
}

internal static class ExternalPinnedFile
{
    internal static bool IsSha(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);
    internal static bool ValidId(string? value) =>
        value is { Length: > 0 and <= 64 } &&
        Regex.IsMatch(value, @"\A[A-Za-z0-9][A-Za-z0-9._+-]*\z", RegexOptions.CultureInvariant);
    internal static bool ForbiddenScript(string path) =>
        new[] { ".bat", ".cmd", ".ps1", ".sh", ".py", ".js", ".vbs", ".dll", ".com" }
            .Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    internal static string CanonicalLocalPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Length > 4096 || path.Any(char.IsControl) ||
            !Path.IsPathFullyQualified(path) ||
            path.StartsWith(@"\\", StringComparison.Ordinal) ||
            path.StartsWith("//", StringComparison.Ordinal) ||
            !string.Equals(Path.GetFullPath(path), path, StringComparison.Ordinal))
            throw new InvalidDataException("Noncanonical/remote path.");

        if (OperatingSystem.IsWindows() && path.AsSpan(Path.GetPathRoot(path)!.Length).Contains(':'))
            throw new InvalidDataException("Alternate data streams are not supported.");
        if (OperatingSystem.IsWindows() &&
            new DriveInfo(Path.GetPathRoot(path)!).DriveType == DriveType.Network)
            throw new InvalidDataException("Network drive.");
        CheckNoLinks(path);
        return path;
    }

    internal static void CheckNoLinks(string path)
    {
        string root = Path.GetPathRoot(path)!;
        string current = root;
        if ((File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Linked root.");
        foreach (string component in path[root.Length..].Split(
            [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.None))
        {
            if (component.Length == 0 || component is "." or "..")
                throw new InvalidDataException("Noncanonical component.");
            current = Path.Combine(current, component);
            if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Linked file or directory.");
        }
    }

    internal static async Task<string> HashAsync(
        string path, long maximumBytes, bool nativeExecutable, CancellationToken ct)
    {
        CheckNoLinks(path);
        await using FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
        if (stream.Length is < 4 || stream.Length > maximumBytes)
            throw new InvalidDataException("File is empty or too large.");
        if (nativeExecutable)
        {
            byte[] header = new byte[4];
            await stream.ReadExactlyAsync(header, ct).ConfigureAwait(false);
            bool native = OperatingSystem.IsWindows()
                ? header[0] == (byte)'M' && header[1] == (byte)'Z'
                : OperatingSystem.IsLinux()
                    ? header.SequenceEqual(new byte[] { 0x7f, (byte)'E', (byte)'L', (byte)'F' })
                    : OperatingSystem.IsMacOS() &&
                      (header.SequenceEqual(new byte[] { 0xfe, 0xed, 0xfa, 0xcf }) ||
                       header.SequenceEqual(new byte[] { 0xcf, 0xfa, 0xed, 0xfe }));
            if (!native)
                throw new InvalidDataException("Not a native executable.");
            if (!OperatingSystem.IsWindows() &&
                (File.GetUnixFileMode(path) &
                 (UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute)) == 0)
                throw new InvalidDataException("Executable permission missing.");
            stream.Position = 0;
        }
        return Convert.ToHexString(await SHA256.HashDataAsync(stream, ct).ConfigureAwait(false));
    }
}
