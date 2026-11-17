namespace CircuitWeave.Studio.Presentation.External.ToolPanels;

/// <summary>
/// Pure projection of a host-approved capability inspection over an accepted workspace.
/// Does not discover providers, create a viewer, read files, interpret PASS, or launch tools.
/// </summary>
public static class ExternalToolPanelSelector
{
    public static ExternalPanelScreen Select(
        IEnumerable<ExternalToolPanelDescriptor> hostDescriptors,
        IEnumerable<ExternalPanelCapabilityRow> inspectedTools,
        string? acceptedWorkspaceId,
        IReadOnlySet<string> acceptedCapabilities,
        IReadOnlyDictionary<string, string> acceptedArtifactVersions)
    {
        ArgumentNullException.ThrowIfNull(hostDescriptors);
        ArgumentNullException.ThrowIfNull(inspectedTools);
        ArgumentNullException.ThrowIfNull(acceptedCapabilities);
        ArgumentNullException.ThrowIfNull(acceptedArtifactVersions);
        Dictionary<string, ExternalPanelCapabilityRow> tools = inspectedTools.ToDictionary(t => t.CapabilityId, StringComparer.Ordinal);
        List<ExternalPanelRow> rows = new List<ExternalPanelRow>();
        HashSet<string> panels = new HashSet<string>(StringComparer.Ordinal);
        foreach (ExternalToolPanelDescriptor panel in hostDescriptors)
        {
            ArgumentNullException.ThrowIfNull(panel);
            if (string.IsNullOrWhiteSpace(panel.PanelId) ||
                string.IsNullOrWhiteSpace(panel.CapabilityId) ||
                !panels.Add(panel.PanelId))
                throw new ArgumentException("Invalid or duplicate trusted panel identifier", nameof(hostDescriptors));
            tools.TryGetValue(panel.CapabilityId, out ExternalPanelCapabilityRow? inspection);
            bool match = !string.IsNullOrWhiteSpace(acceptedWorkspaceId) &&
                (panel.RequiredWorkspaceCapability is null ||
                 acceptedCapabilities.Contains(panel.RequiredWorkspaceCapability)) &&
                (panel.RequiredArtifactRole is null ||
                 panel.RequiredFormatVersion is not null &&
                 acceptedArtifactVersions.TryGetValue(panel.RequiredArtifactRole, out string? version) &&
                 string.Equals(version, panel.RequiredFormatVersion, StringComparison.Ordinal));

            ExternalPanelAvailability availability = !match ? ExternalPanelAvailability.Unsupported :
                inspection?.Availability ?? ExternalPanelAvailability.NotInstalled;
            string reason = !match
                ? "Unsupported: workspace capability or exact format version not available"
                : inspection?.Diagnostic ?? "NotInstalled: host has no approved matching tool";
            rows.Add(new ExternalPanelRow(panel.PanelId, panel.CapabilityId, panel.DisplayTitle,
                inspection?.ProviderId ?? "not-configured", availability,
                inspection?.Consent ?? ExternalPanelConsent.None, inspection?.VersionPin,
                inspection?.ExecutableSha256, inspection?.Running ?? false,
                inspection?.Revision ?? 0, reason,
                ViewerIntegrated: false)); // Deliberately never advertise a viewer.
        }
        return new ExternalPanelScreen(Array.AsReadOnly(rows.ToArray()));
    }
}
