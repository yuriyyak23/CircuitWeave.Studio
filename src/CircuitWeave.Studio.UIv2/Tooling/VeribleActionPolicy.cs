using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.ToolProviders.External;
using CircuitWeave.Studio.UIv2.Rtl;

namespace CircuitWeave.Studio.UIv2.Tooling;

internal sealed record VeribleLintInput(VeriblePin Pin, byte[] Bytes,
    string ArtifactSha256, string ToolIdentity);

/// <summary>Gates one explicit Verible lint action over exact admitted RTL bytes.</summary>
internal static class VeribleActionPolicy
{
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private const int MaximumSourceBytes = 1024 * 1024;

    public static bool CanRun(ToolProfileSnapshot profile, bool loading,
        bool currentWorkspace, bool stale, bool running, StudioWorkspaceSession? session,
        long revision, RtlArtifactDocument? document) =>
        !loading && currentWorkspace && !stale && !running &&
        TryPin(profile, "verible", "verible-verilog-lint.exe", out _) &&
        TryResolveArtifact(session, revision, document, out _);

    public static bool CanFormat(ToolProfileSnapshot profile, bool loading,
        bool currentWorkspace, bool stale, bool running, StudioWorkspaceSession? session,
        long revision, RtlArtifactDocument? document) =>
        !loading && currentWorkspace && !stale && !running &&
        TryFormatterPin(profile, out _, out _) && TryResolveArtifact(session, revision, document, out _);

    public static bool TryCapture(ToolProfileSnapshot profile, bool loading,
        bool currentWorkspace, bool stale, StudioWorkspaceSession? session,
        long revision, RtlArtifactDocument? document, out VeribleLintInput? input,
        out string reason)
    {
        input = null;
        if (loading || !currentWorkspace || stale || session is null || document is null)
        { reason = "Blocked: current accepted RTL publication is required."; return false; }
        if (!TryPin(profile, "verible", "verible-verilog-lint.exe", out ExternalToolProfileEntry? tool))
        { reason = "Blocked: inspect one exact Verible lint pin in Tool Center first."; return false; }
        return TryCaptureBytes(tool!, ProfileIdentity(tool!), session, revision, document,
            MaximumSourceBytes, out input, out reason);
    }

    public static bool TryCaptureFormat(ToolProfileSnapshot profile, bool loading,
        bool currentWorkspace, bool stale, StudioWorkspaceSession? session,
        long revision, RtlArtifactDocument? document, out VeribleLintInput? input,
        out string reason)
    {
        input = null;
        if (loading || !currentWorkspace || stale || session is null || document is null)
        { reason = "Blocked: current accepted RTL publication is required."; return false; }
        if (!TryFormatterPin(profile, out ExternalToolProfileEntry? formatter,
                out ExternalToolProfileEntry? lint))
        { reason = "Blocked: inspect the exact Verible formatter and matching lint pins in Tool Center first."; return false; }
        return TryCaptureBytes(formatter!, ProfileIdentity(formatter!) + "." + ProfileIdentity(lint!),
            session, revision, document, 256 * 1024, out input, out reason);
    }

    private static bool TryCaptureBytes(ExternalToolProfileEntry tool, string identity,
        StudioWorkspaceSession? session, long revision, RtlArtifactDocument? document,
        int maximumBytes, out VeribleLintInput? input, out string reason)
    {
        input = null;
        if (document?.Text is not { } text ||
            !TryResolveArtifact(session, revision, document, out StudioArtifactInspection? artifact))
        { reason = "Blocked: selected RTL is not a unique current admitted .sv artifact."; return false; }

        try
        {
            byte[] bytes = Utf8.GetBytes(text);
            string actual = Convert.ToHexString(SHA256.HashData(bytes));
            if (bytes.Length is 0 || bytes.Length > maximumBytes || bytes.LongLength != artifact!.ActualSize ||
                !string.Equals(actual, document.Identity.Sha256, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(actual, artifact.ActualSha256, StringComparison.OrdinalIgnoreCase))
            { reason = "Blocked: decoded RTL bytes differ from the admitted artifact identity or size."; return false; }

            input = new(new VeriblePin(tool!.ExecutablePath, tool.Version, tool.ExecutableSha256),
                bytes, actual, identity);
            reason = "Ready for an explicit one-use Verible action over admitted RTL bytes.";
            return true;
        }
        catch (EncoderFallbackException)
        { reason = "Blocked: selected RTL is not strict UTF-8 text."; return false; }
    }

    public static string? ProfileIdentity(ToolProfileSnapshot snapshot) =>
        TryPin(snapshot, "verible", "verible-verilog-lint.exe", out ExternalToolProfileEntry? pin)
            ? ProfileIdentity(pin!) : null;

    public static string? FormatProfileIdentity(ToolProfileSnapshot snapshot) =>
        TryFormatterPin(snapshot, out ExternalToolProfileEntry? formatter, out ExternalToolProfileEntry? lint)
            ? ProfileIdentity(formatter!) + "." + ProfileIdentity(lint!) : null;

    private static string ProfileIdentity(ExternalToolProfileEntry pin) =>
        Convert.ToHexString(SHA256.HashData(Utf8.GetBytes(string.Join("\n",
            pin.ExecutablePath, pin.Version, pin.ExecutableSha256)))).ToLowerInvariant();

    private static bool TryFormatterPin(ToolProfileSnapshot snapshot,
        out ExternalToolProfileEntry? formatter, out ExternalToolProfileEntry? lint)
    {
        formatter = null;
        lint = null;
        if (!TryPin(snapshot, "verible-format", "verible-verilog-format.exe", out formatter) ||
            !TryPin(snapshot, "verible", "verible-verilog-lint.exe", out lint) ||
            !string.Equals(formatter!.Version, lint!.Version, StringComparison.Ordinal) ||
            !string.Equals(Path.GetDirectoryName(formatter.ExecutablePath), Path.GetDirectoryName(lint.ExecutablePath),
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
        { formatter = null; lint = null; return false; }
        return true;
    }

    private static bool TryPin(ToolProfileSnapshot snapshot, string toolId, string executableName,
        out ExternalToolProfileEntry? pin)
    {
        pin = null;
        if (snapshot.Readiness != ToolReadiness.Configured ||
            snapshot.CurrentSettings?.Profile is not { } profile ||
            profile.Tools.Count(item => string.Equals(item.Id, toolId, StringComparison.OrdinalIgnoreCase)) != 1)
            return false;
        ExternalToolProfileEntry candidate = profile.Tools.Single(item =>
            string.Equals(item.Id, toolId, StringComparison.OrdinalIgnoreCase));
        if (!string.Equals(Path.GetFileName(candidate.ExecutablePath), executableName,
                StringComparison.OrdinalIgnoreCase) ||
            !Path.IsPathFullyQualified(candidate.ExecutablePath) ||
            string.IsNullOrWhiteSpace(candidate.Version) || !IsSha256(candidate.ExecutableSha256) ||
            snapshot.Pins.Count(row => string.Equals(row.Id, toolId, StringComparison.OrdinalIgnoreCase) &&
                row.Readiness == ToolReadiness.Inspected) != 1)
            return false;
        pin = candidate;
        return true;
    }

    private static bool TryResolveArtifact(StudioWorkspaceSession? session, long revision,
        RtlArtifactDocument? document, out StudioArtifactInspection? artifact)
    {
        artifact = null;
        if (session is null || document is not { CanDisplay: true, Text: not null } || revision < 1 ||
            !document.Identity.ReadOnly || document.Identity.Revision != revision ||
            !string.Equals(document.Identity.ProjectId, session.Project.ProjectId, StringComparison.Ordinal))
            return false;
        StudioArtifactInspection[] matches = session.Artifacts.Where(item =>
            string.Equals(item.Artifact.Id, document.Identity.ArtifactId, StringComparison.Ordinal)).Take(2).ToArray();
        if (matches.Length != 1) return false;
        StudioArtifactInspection candidate = matches[0];
        if (candidate.Artifact.Kind != StudioArtifactKind.SystemVerilog ||
            !Path.GetExtension(candidate.Artifact.RelativePath).Equals(".sv", StringComparison.OrdinalIgnoreCase) ||
            session.Project.Artifacts.Count(item => item == candidate.Artifact) != 1 ||
            !candidate.HasDeclaredDigest || candidate.ActualSize is <= 0 or > MaximumSourceBytes ||
            candidate.Artifact.ByteLength != candidate.ActualSize || document.Size != candidate.ActualSize ||
            !IsSha256(candidate.ActualSha256) ||
            !string.Equals(candidate.Artifact.Sha256, candidate.ActualSha256, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(document.Identity.Sha256, candidate.ActualSha256, StringComparison.OrdinalIgnoreCase))
            return false;
        artifact = candidate;
        return true;
    }

    private static bool IsSha256(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);
}
