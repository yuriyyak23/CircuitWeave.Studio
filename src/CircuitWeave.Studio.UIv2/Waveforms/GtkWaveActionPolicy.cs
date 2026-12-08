using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.ToolProviders.External;
using CircuitWeave.Studio.UIv2.Tooling;
using CircuitWeave.Studio.WaveformViewers;

namespace CircuitWeave.Studio.UIv2.Waveforms;

internal sealed record GtkWavePreviewSelection(
    StudioWorkspaceSession Session, long Revision,
    string ArtifactId, string ArtifactSha256,
    string ToolProfileIdentity, ViewerLaunchPreview Preview);

/// <summary>Exact UI selection gates for the existing approved GTKWave host.</summary>
internal static class GtkWaveActionPolicy
{
    public static bool CanPrepare(ToolProfileSnapshot profile, bool loading,

        bool currentWorkspace, bool running) =>
        !loading && currentWorkspace && !running &&
        profile.Readiness == ToolReadiness.Configured &&
        HasInspectedPin(profile);

    public static string? ProfileIdentity(ToolProfileSnapshot snapshot)
    {
        ExternalToolProfile? profile = snapshot.CurrentSettings?.Profile;
        if (profile?.GtkWaveRuntime is not { } runtime ||
            profile.Tools.Count(tool => tool.Id.Equals("gtkwave", StringComparison.OrdinalIgnoreCase)) != 1)
            return null;
        ExternalToolProfileEntry tool = profile.Tools.Single(item =>
            item.Id.Equals("gtkwave", StringComparison.OrdinalIgnoreCase));
        if (!IsSha256(tool.ExecutableSha256) || !IsSha256(runtime.IdentitySha256)) return null;
        string material = string.Join("\n", tool.ExecutablePath, tool.ExecutableSha256,
            tool.Version, runtime.LibraryDirectory, runtime.IdentitySha256);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(material)))
            .ToLowerInvariant();
    }

    public static bool IsCurrent(GtkWavePreviewSelection? selection,
        StudioWorkspaceSession? session, long revision, bool stale,
        StudioArtifactInspection? artifact, ToolProfileSnapshot profile)
    {
        string? identity = ProfileIdentity(profile);
        if (selection is null || stale || identity is null ||
            !ReferenceEquals(selection.Session, session) || selection.Revision != revision ||
            artifact is null || selection.ArtifactId != artifact.Artifact.Id ||
            !Same(selection.ArtifactSha256, artifact.ActualSha256) ||
            !Same(selection.ToolProfileIdentity, identity))
            return false;

        ViewerLaunchPreview preview = selection.Preview;
        ExternalToolProfileEntry? tool = profile.CurrentSettings?.Profile?.Tools.SingleOrDefault(item =>
            item.Id.Equals("gtkwave", StringComparison.OrdinalIgnoreCase));
        return tool is not null && preview.Viewer == ViewerKind.GtkWave &&
            PathEquals(preview.WaveformPath, artifact.AbsolutePath) &&
            preview.WaveformBytes == artifact.ActualSize &&
            Same(preview.WaveformSha256, artifact.ActualSha256) &&
            PathEquals(preview.ExecutablePath, tool.ExecutablePath) &&
            Same(preview.ExecutableSha256, tool.ExecutableSha256) &&
            preview.ProfileId == ViewerProfileId(tool);
    }

    public static string ViewerProfileId(ExternalToolProfileEntry tool) =>
        "gtkwave:" + tool.Version + ":" + tool.ExecutableSha256[..16].ToLowerInvariant();

    private static bool HasInspectedPin(ToolProfileSnapshot profile) =>
        profile.CurrentSettings?.Profile is { GtkWaveRuntime: not null } configured &&
        configured.Tools.Count(tool => tool.Id.Equals("gtkwave", StringComparison.OrdinalIgnoreCase)) == 1 &&
        profile.Pins.Count(pin => pin.Id.Equals("gtkwave", StringComparison.OrdinalIgnoreCase) &&
            pin.Readiness == ToolReadiness.Inspected) == 1;

    private static bool Same(string? left, string? right) =>
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    private static bool PathEquals(string left, string right) =>
        string.Equals(left, right, OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    private static bool IsSha256(string? value) => value is { Length: 64 } &&
        value.All(character => Uri.IsHexDigit(character));
}
