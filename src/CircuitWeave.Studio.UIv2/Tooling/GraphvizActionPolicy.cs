using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Studio.ToolProviders.External;

namespace CircuitWeave.Studio.UIv2.Tooling;

/// <summary>Controls whether the explicit Graphviz user action can be offered.</summary>
internal static class GraphvizActionPolicy
{
    public static bool CanRun(ToolProfileSnapshot profile, bool loading,
        bool currentWorkspace, bool running)
    {
        if (loading || !currentWorkspace || running ||
            profile.Readiness != ToolReadiness.Configured ||
            profile.CurrentSettings?.Profile is not { GraphvizRuntime: not null } configured)
            return false;

        bool hasExecutablePin = configured.Tools.Count(tool =>
            string.Equals(tool.Id, "graphviz", StringComparison.OrdinalIgnoreCase)) == 1;
        bool inspected = profile.Pins.Count(pin =>
            string.Equals(pin.Id, "graphviz", StringComparison.OrdinalIgnoreCase) &&
            pin.Readiness == ToolReadiness.Inspected) == 1;
        return hasExecutablePin && inspected;
    }

    public static string? ProfileIdentity(ToolProfileSnapshot profile)
    {
        ExternalToolProfile? configured = profile.CurrentSettings?.Profile;
        if (configured?.GraphvizRuntime is not { } runtime ||
            configured.Tools.Count(tool => string.Equals(tool.Id, "graphviz",
                StringComparison.OrdinalIgnoreCase)) != 1)
            return null;
        ExternalToolProfileEntry tool = configured.Tools.Single(item =>
            string.Equals(item.Id, "graphviz", StringComparison.OrdinalIgnoreCase));
        string material = string.Join("\n", tool.ExecutablePath, tool.ExecutableSha256,
            tool.Version, runtime.PluginDirectory, runtime.IdentitySha256);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(material)))
            .ToLowerInvariant();
    }
}
