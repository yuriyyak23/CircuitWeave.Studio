using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Model;
using CircuitWeave.Studio.Model.SecureArtifacts;

namespace CircuitWeave.Studio.Integration;

/// <summary>Creates a new accepted-session view for one indexed Core root without changing the original session.</summary>
public static class CSharpHlsRootSelection
{
    // Only the selector binds a decoded graph and RTL preview to the inspected
    // bytes. A record copy changing any endpoint must be admitted again.
    internal sealed record View(StudioCSharpHlsRoot Root, StudioGraphSnapshot Graph,
        IReadOnlyList<StudioRtlPreview> Previews, string? Text, string? Path, string? OutputNodeId);

    public static bool IsSelectedView(StudioWorkspaceSession session) =>
        session.SelectedView is { } view &&
        session.SelectedCSharpHlsRootId == view.Root.RootId &&
        session.CSharpHlsDesignIndex?.Roots.Where(r => r.RootId == view.Root.RootId)
            .Take(2).ToArray() is [var root] && ReferenceEquals(root, view.Root) &&
        ReferenceEquals(session.Graph, view.Graph) && ReferenceEquals(session.RtlPreviews, view.Previews) &&
        ReferenceEquals(session.RtlText, view.Text) && session.RtlArtifactPath == view.Path;

    public static async Task<StudioLoadResult<StudioWorkspaceSession>> SelectAsync(
        StudioWorkspaceSession session, string rootId, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        token.ThrowIfCancellationRequested();
        try { return await Task.Run(() => SelectCoreAsync(session, rootId, token), token).ConfigureAwait(false); }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or
            NotSupportedException or ArgumentException or InvalidOperationException or System.Security.SecurityException)
        { return new(null, ex.Message); }
    }

    private static async Task<StudioLoadResult<StudioWorkspaceSession>> SelectCoreAsync(
        StudioWorkspaceSession session, string rootId, CancellationToken token)
    {
        StudioCSharpHlsRoot[] matches = session.CSharpHlsDesignIndex?.Roots
            .Where(item => item.RootId == rootId).Take(2).ToArray() ?? [];
        if (matches.Length != 1)
            return new(null, "The selected C# HLS root is absent or ambiguous in this accepted publication.");
        StudioCSharpHlsRoot root = matches[0];
        if (string.IsNullOrWhiteSpace(rootId) || root.Status != "CandidateHwirPublished" ||
            root.HwirArtifactId is null || root.HwirSha256 is null)
            return new(null, root.Message);
        if (root.RtlStatus == "CandidateOnly" && (root.RtlArtifactId is null || root.RtlSha256 is null))
            return new(null, "The selected root lacks its candidate RTL endpoint.");
        StudioArtifactInspection? hwir = Unique(session, root.HwirArtifactId, StudioArtifactKind.HardwareIr);
        if (hwir is null) return new(null, "The selected HWIR is not a unique manifest-admitted artifact.");
        StudioVerifiedArtifact bytes = await ReadPinnedAsync(session, hwir, root.HwirSha256, token)
            .ConfigureAwait(false);
        // Reuse a composed graph only when admission binds it to this root's raw HWIR bytes.
        StudioLoadResult<StudioGraphSnapshot> graph =
            session.LoadedPublication is { } admission && StudioWorkspaceLoader.MatchesAdmission(session) &&
            (admission.GraphArtifactId == root.HwirArtifactId ||
             root.RootId == session.CSharpHlsDesignIndex?.DefaultRootId &&
             Unique(session, StudioStructuralGraphCapability.ArtifactId, StudioArtifactKind.StructuralGraph) is not null &&
             string.Equals(admission.Graph.Provenance?.HwirDigest, root.HwirSha256, StringComparison.OrdinalIgnoreCase))
                ? new(admission.Graph, null)
                : new HwirGraphImport().ReadVerifiedSnapshot(bytes, token);
        if (!graph.Success || graph.Value is null) return new(null, graph.Error ?? "Selected HWIR was rejected.");
        StudioGraphNode[] top = graph.Value.Nodes.Where(n => n.Id == graph.Value.TopModuleId).Take(2).ToArray();
        if (top is not [{ Kind: StudioGraphNodeKind.Module }] || string.IsNullOrWhiteSpace(root.ModuleName) ||
            top[0].DisplayName != root.ModuleName)
            return new(null, "The selected root does not match the unique HWIR top module.");
        string? outputNodeId = null;
        if (root.ExactRtlLocation is { } exactLocation)
        {
            // Core reports the local driver ID. The graph importer scopes it
            // to the module ID, which can differ from its display name.
            string moduleId = top[0].Id["module:".Length..];
            outputNodeId = HwirGraphImport.OperationId(moduleId, exactLocation.HwirOutputNodeId);
            if (graph.Value.Nodes.Where(node => node.Id == outputNodeId).Take(2).ToArray()
                is not [{ Kind: StudioGraphNodeKind.Operation }])
                return new(null, "The exact mapped HWIR output node is absent or ambiguous in the selected root artifact.");
        }
        StudioRtlPreview? rtlPreview = null;
        string? rtlText = null;
        string? rtlPath = null;
        if (root.RtlStatus == "CandidateOnly" && root.RtlArtifactId is { } rtlId && root.RtlSha256 is { } rtlSha)
        {
            StudioArtifactInspection? rtl = Unique(session, rtlId, StudioArtifactKind.SystemVerilog);
            if (rtl is null || !string.Equals(rtl.ActualSha256, rtlSha, StringComparison.OrdinalIgnoreCase))
                return new(null, "The selected RTL is not uniquely manifest-bound to this root.");
            StudioVerifiedArtifact rtlBytes = await ReadPinnedAsync(session, rtl, rtlSha, token)
                .ConfigureAwait(false);
            rtlPath = rtl.AbsolutePath;
            if (rtlBytes.ByteLength <= 1_000_000)
            {
                try { rtlText = new System.Text.UTF8Encoding(false, true).GetString(rtlBytes.Content.Span); }
                catch (System.Text.DecoderFallbackException)
                {
                    if (root.ExactRtlLocation is not null)
                        return new(null, "The exact mapped RTL artifact is not valid UTF-8.");
                }
            }
            if (root.ExactRtlLocation is { } endpoint && (rtlText is null ||
                !CoordinatesMatch(rtlText, endpoint.RtlLine, endpoint.RtlColumn)))
                return new(null, "The exact mapped RTL signal line is absent from the selected artifact text.");
            rtlPreview = new(rtl.Artifact.Id, rtl.AbsolutePath, rtl.ActualSha256,
                rtl.HasDeclaredDigest, rtl.ActualSize, rtlText,
                rtlText is not null ? null : rtlBytes.ByteLength > 1_000_000
                    ? "RTL preview exceeds 1,000,000 bytes." : "RTL preview is not valid UTF-8.");
        }
        if (root.ExactRtlLocation is not null && rtlPreview is null)
            return new(null, "The exact RTL location has no manifest-bound candidate RTL artifact.");
        token.ThrowIfCancellationRequested();
        IReadOnlyList<StudioRtlPreview> previews = rtlPreview is null ? Array.Empty<StudioRtlPreview>() : Array.AsReadOnly(new[] { rtlPreview });
        StudioWorkspaceSession selected = session with
        {
            Graph = graph.Value,
            RtlText = rtlText,
            RtlArtifactPath = rtlPath,
            RtlPreviews = previews,
            SelectedCSharpHlsRootId = root.RootId,
            SelectedView = new(root, graph.Value, previews, rtlText, rtlPath, outputNodeId),
            Diagnostics = Array.AsReadOnly(session.Diagnostics.Where(line => !line.StartsWith("Selected Core C# HLS root ", StringComparison.Ordinal)).Append(
                "Selected Core C# HLS root " + root.RootId + "; RTL mapping remains " + root.RtlMapping +
                " and independent verification remains NotRun.").ToArray())
        };
        return new(selected, null);
    }

    private static StudioArtifactInspection? Unique(StudioWorkspaceSession session, string id, StudioArtifactKind kind)
    {
        StudioArtifactInspection[] rows = session.Artifacts.Where(item => item.Artifact.Id == id).Take(2).ToArray();
        StudioArtifactReference[] manifest = session.Project.Artifacts.Where(item => item.Id == id).Take(2).ToArray();
        return rows.Length == 1 && manifest.Length == 1 && rows[0].Artifact.Kind == kind &&
            rows[0].Artifact == manifest[0] ? rows[0] : null;
    }

    private static async Task<StudioVerifiedArtifact> ReadPinnedAsync(StudioWorkspaceSession session,
        StudioArtifactInspection item, string rootSha, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        // Raw artifact SHA only: never substitute the canonical/validator digest.
        // Require independent agreement of the accepted manifest, inspection and root.
        if (!item.HasDeclaredDigest || item.Artifact.Sha256 is not { Length: 64 } declared ||
            !declared.All(Uri.IsHexDigit) || item.Artifact.ByteLength != item.ActualSize ||
            item.ActualSize is < 1 or > StudioSecureArtifactReader.HardMaximumBytes ||
            !string.Equals(declared, item.ActualSha256, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(declared, rootSha, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The selected root artifact lacks matching bounded manifest and root pins.");

        if (!Path.IsPathFullyQualified(session.ProjectPath))
            throw new InvalidDataException("The accepted publication path is not absolute.");
        string directory = Path.GetDirectoryName(session.ProjectPath)
            ?? throw new InvalidDataException("The accepted publication has no workspace directory.");
        string displayPath = new WorkspaceArtifactLocator().ResolveExistingPath(directory, item.Artifact);
        if (!string.Equals(displayPath, item.AbsolutePath, OperatingSystem.IsWindows()
                ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            throw new InvalidDataException("The selected root inspection path differs from the admitted manifest path.");

        // ResolveExistingPath is only a display-path check, NOT the authority for
        // opening bytes. Reuse the loader's no-follow, handle-relative secure read.
        // Unsupported hosts fail closed; no weaker File.ReadAllBytes fallback.
        return await new StudioSecureArtifactReader().ReadVerifiedAsync(directory, item.Artifact,
            StudioSecureArtifactReader.HardMaximumBytes, token).ConfigureAwait(false);
    }

    private static bool CoordinatesMatch(string text, int line, int column)
    {
        int currentLine = 1, offset = 0;
        while (offset < text.Length && currentLine < line)
            if (text[offset++] == '\n') currentLine++;
        int end = text.IndexOfAny(['\r', '\n'], offset);
        if (end < 0) end = text.Length;
        return currentLine == line && column > 0 && column <= end - offset + 1;
    }
}
