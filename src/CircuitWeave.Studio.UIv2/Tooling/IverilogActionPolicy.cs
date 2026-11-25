using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.ToolProviders.External;
using CircuitWeave.Studio.UIv2.Rtl;

namespace CircuitWeave.Studio.UIv2.Tooling;

internal sealed record IverilogCompileInput(ExternalToolProfileEntry Pin, byte[] Bytes,
    string ArtifactSha256, string ToolIdentity);

/// <summary>Gates the explicit compile-only Icarus action to an exact admitted RTL artifact.</summary>
internal static class IverilogActionPolicy
{
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private const int MaximumSourceBytes = 1024 * 1024;

    public static string? ProfileIdentity(ToolProfileSnapshot snapshot)
    {
        if (!TryPin(snapshot, out ExternalToolProfileEntry? pin) ||
            snapshot.CurrentSettings?.Profile?.IverilogRuntime is not { } runtime)
            return null;
        return Identity(pin!, runtime);
    }

    public static bool CanRun(ToolProfileSnapshot profile, bool loading, bool currentWorkspace,
        bool stale, bool running, StudioWorkspaceSession? session, long revision,
        RtlArtifactDocument? document)
    {
        if (loading || !currentWorkspace || stale || running || !TryPin(profile, out _) ||
            !TryResolve(session, revision, document, out _)) return false;
        return SourceBlockReason(document) is null;
    }

    public static string? SourceBlockReason(RtlArtifactDocument? document) =>
        document?.Text is { } text && IverilogSourcePolicy.HasActiveIncludeDirective(text)
            ? IverilogSourcePolicy.IncludeBlockedReason : null;

    public static bool TryCapture(ToolProfileSnapshot profile, bool loading, bool currentWorkspace,
        bool stale, StudioWorkspaceSession? session, long revision, RtlArtifactDocument? document,
        out IverilogCompileInput? input, out string reason)
    {
        input = null;
        if (loading || !currentWorkspace || stale || session is null || document is null)
        { reason = "Blocked: current accepted RTL publication is required."; return false; }
        if (!TryPin(profile, out ExternalToolProfileEntry? tool))
        { reason = "Blocked: inspect one exact Icarus executable and runtime pin in Tool Center first."; return false; }
        if (document.Text is not { } text || !TryResolve(session, revision, document, out StudioArtifactInspection? artifact))
        { reason = "Blocked: selected RTL is not a unique current admitted .sv artifact."; return false; }
        if (SourceBlockReason(document) is { } sourceBlockReason)
        { reason = sourceBlockReason; return false; }
        try
        {
            byte[] bytes = Utf8.GetBytes(text);
            string sha = Convert.ToHexString(SHA256.HashData(bytes));
            if (bytes.Length is 0 or > MaximumSourceBytes || bytes.LongLength != artifact!.ActualSize ||
                !sha.Equals(document.Identity.Sha256, StringComparison.OrdinalIgnoreCase) ||
                !sha.Equals(artifact.ActualSha256, StringComparison.OrdinalIgnoreCase))
            { reason = "Blocked: displayed RTL bytes differ from the admitted artifact identity or size."; return false; }
            input = new(tool!, bytes, sha, Identity(tool!, profile.CurrentSettings!.Profile!.IverilogRuntime!));
            reason = "Ready for explicit one-use Icarus compile-only check; vvp will not run.";
            return true;
        }
        catch (EncoderFallbackException)
        { reason = "Blocked: selected RTL is not strict UTF-8 text."; return false; }
    }

    private static bool TryPin(ToolProfileSnapshot snapshot, out ExternalToolProfileEntry? pin)
    {
        pin = null;
        if (snapshot.Readiness != ToolReadiness.Configured || snapshot.CurrentSettings?.Profile is not { } profile ||
            profile.IverilogRuntime is not { } runtime ||
            !RuntimeIdentityMatches(runtime) ||
            profile.Tools.Count(x => x.Id.Equals("iverilog", StringComparison.OrdinalIgnoreCase)) != 1 ||
            profile.Tools.Count(x => x.Id.Equals("oss-cad-suite", StringComparison.OrdinalIgnoreCase)) != 1)
            return false;
        ExternalToolProfileEntry candidate = profile.Tools.Single(x => x.Id.Equals("iverilog", StringComparison.OrdinalIgnoreCase));
        ExternalToolProfileEntry suite = profile.Tools.Single(x => x.Id.Equals("oss-cad-suite", StringComparison.OrdinalIgnoreCase));
        if (!Path.IsPathFullyQualified(candidate.ExecutablePath) ||
            !Path.GetFileName(candidate.ExecutablePath).Equals("iverilog.exe", StringComparison.OrdinalIgnoreCase) ||
            string.IsNullOrWhiteSpace(candidate.Version) ||
            !candidate.Version.Equals(suite.Version, StringComparison.Ordinal) ||
            !Path.IsPathFullyQualified(suite.ExecutablePath) ||
            !Path.GetFileName(suite.ExecutablePath).Equals("yosys.exe", StringComparison.OrdinalIgnoreCase) ||
            !IsSha(suite.ExecutableSha256) ||
            !SamePath(Path.Combine(Path.GetDirectoryName(suite.ExecutablePath)!, ".."), runtime.SuiteRoot) ||
            !SamePath(Path.GetFullPath(Path.Combine(Path.GetDirectoryName(candidate.ExecutablePath)!, "..")), runtime.SuiteRoot) ||
            !IsSha(candidate.ExecutableSha256) || !runtime.FileSha256.TryGetValue("bin/iverilog.exe", out string? runtimeSha) ||
            !candidate.ExecutableSha256.Equals(runtimeSha, StringComparison.OrdinalIgnoreCase) ||
            snapshot.Pins.Count(x => x.Id.Equals("iverilog", StringComparison.OrdinalIgnoreCase) &&
                x.Readiness == ToolReadiness.Inspected) != 1)
            return false;
        pin = candidate;
        return true;
    }

    private static bool SamePath(string left, string right) => string.Equals(
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(left)),
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(right)),
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    private static bool TryResolve(StudioWorkspaceSession? session, long revision,
        RtlArtifactDocument? document, out StudioArtifactInspection? artifact)
    {
        artifact = null;
        if (session is null || document is not { CanDisplay: true, Text: not null } || revision < 1 ||
            !document.Identity.ReadOnly || document.Identity.Revision != revision ||
            !document.Identity.ProjectId.Equals(session.Project.ProjectId, StringComparison.Ordinal)) return false;
        StudioArtifactInspection[] matches = session.Artifacts.Where(x =>
            x.Artifact.Id.Equals(document.Identity.ArtifactId, StringComparison.Ordinal)).Take(2).ToArray();
        if (matches.Length != 1) return false;
        StudioArtifactInspection item = matches[0];
        if (item.Artifact.Kind != StudioArtifactKind.SystemVerilog ||
            !Path.GetExtension(item.Artifact.RelativePath).Equals(".sv", StringComparison.OrdinalIgnoreCase) ||
            session.Project.Artifacts.Count(x => x == item.Artifact) != 1 || !item.HasDeclaredDigest ||
            item.ActualSize is <= 0 or > MaximumSourceBytes || item.Artifact.ByteLength != item.ActualSize ||
            document.Size != item.ActualSize || !IsSha(item.ActualSha256) ||
            !string.Equals(item.Artifact.Sha256, item.ActualSha256, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(document.Identity.Sha256, item.ActualSha256, StringComparison.OrdinalIgnoreCase)) return false;
        artifact = item;
        return true;
    }

    private static string Identity(ExternalToolProfileEntry pin, IverilogRuntimeProfile runtime) =>
        Convert.ToHexString(SHA256.HashData(Utf8.GetBytes(string.Join("\n",
            pin.ExecutablePath, pin.Version, pin.ExecutableSha256,
            Path.GetFullPath(runtime.SuiteRoot), runtime.IdentitySha256,
            runtime.ExpectedVersion)))).ToLowerInvariant();

    private static bool RuntimeIdentityMatches(IverilogRuntimeProfile runtime) =>
        runtime.FileSha256 is not null && IsSha(runtime.IdentitySha256) &&
        string.Equals(IverilogRuntimeSnapshot.ComputeIdentity(runtime.FileSha256),
            runtime.IdentitySha256, StringComparison.OrdinalIgnoreCase);

    private static bool IsSha(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);
}
