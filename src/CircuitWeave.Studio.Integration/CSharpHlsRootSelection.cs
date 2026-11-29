using System.Security.Cryptography;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Integration;

/// <summary>Creates a new accepted-session view for one indexed Core root without changing the original session.</summary>
public static class CSharpHlsRootSelection
{
    public static async Task<StudioLoadResult<StudioWorkspaceSession>> SelectAsync(
        StudioWorkspaceSession session, string rootId, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        StudioCSharpHlsDesignIndex? index = session.CSharpHlsDesignIndex;
        StudioCSharpHlsRoot? root = index?.Roots.SingleOrDefault(item => item.RootId == rootId);
        if (root is null) return new(null, "The selected C# HLS root is not in this accepted publication.");
        if (root.Status != "CandidateHwirPublished" || root.HwirArtifactId is null || root.HwirSha256 is null)
            return new(null, root.Message);
        StudioArtifactInspection? hwir = Unique(session, root.HwirArtifactId, StudioArtifactKind.HardwareIr);
        if (hwir is null) return new(null, "The selected HWIR is not a unique manifest-admitted artifact.");
        byte[] bytes = await ReadPinnedAsync(hwir, token).ConfigureAwait(false);
        StudioLoadResult<StudioGraphSnapshot> graph = await new HwirGraphImport()
            .ReadAsync(hwir.AbsolutePath, token).ConfigureAwait(false);
        if (!graph.Success || graph.Value is null) return new(null, graph.Error ?? "Selected HWIR was rejected.");
        if (root.ExactRtlLocation is { } exactLocation && graph.Value.Nodes.Count(node =>
                node.Id == "hwir:" + exactLocation.HwirOutputNodeId) != 1)
            return new(null, "The exact mapped HWIR output node is absent or ambiguous in the selected root artifact.");
        StudioRtlPreview? rtlPreview = null;
        string? rtlText = null;
        string? rtlPath = null;
        if (root.RtlStatus == "CandidateOnly" && root.RtlArtifactId is { } rtlId && root.RtlSha256 is { } rtlSha)
        {
            StudioArtifactInspection? rtl = Unique(session, rtlId, StudioArtifactKind.SystemVerilog);
            if (rtl is null || !string.Equals(rtl.ActualSha256, rtlSha, StringComparison.OrdinalIgnoreCase))
                return new(null, "The selected RTL is not uniquely manifest-bound to this root.");
            byte[] rtlBytes = await ReadPinnedAsync(rtl, token).ConfigureAwait(false);
            rtlPath = rtl.AbsolutePath;
            if (rtlBytes.Length <= 1_000_000)
            {
                try { rtlText = new System.Text.UTF8Encoding(false, true).GetString(rtlBytes); }
                catch (System.Text.DecoderFallbackException)
                {
                    if (root.ExactRtlLocation is not null)
                        return new(null, "The exact mapped RTL artifact is not valid UTF-8.");
                }
            }
            if (root.ExactRtlLocation is { } endpoint && rtlText is not null &&
                !CoordinatesMatch(rtlText, endpoint.RtlLine, endpoint.RtlColumn))
                return new(null, "The exact mapped RTL signal line is absent from the selected artifact text.");
            rtlPreview = new(rtl.Artifact.Id, rtl.AbsolutePath, rtl.ActualSha256,
                rtl.HasDeclaredDigest, rtl.ActualSize, rtlText,
                rtlText is null ? "RTL preview exceeds 1 MiB." : null);
        }
        IReadOnlyList<StudioRtlPreview> previews = rtlPreview is null ? Array.Empty<StudioRtlPreview>() : [rtlPreview];
        StudioWorkspaceSession selected = session with
        {
            Graph = graph.Value,
            RtlText = rtlText,
            RtlArtifactPath = rtlPath,
            RtlPreviews = previews,
            SelectedCSharpHlsRootId = root.RootId,
            Diagnostics = Array.AsReadOnly(session.Diagnostics.Append(
                "Selected Core C# HLS root " + root.RootId + "; RTL mapping remains " + root.RtlMapping +
                " and independent verification remains NotRun.").ToArray())
        };
        return new(selected, null);
    }

    private static StudioArtifactInspection? Unique(StudioWorkspaceSession session, string id, StudioArtifactKind kind)
    {
        StudioArtifactInspection[] rows = session.Artifacts.Where(item => item.Artifact.Id == id && item.Artifact.Kind == kind).ToArray();
        return rows.Length == 1 ? rows[0] : null;
    }

    private static async Task<byte[]> ReadPinnedAsync(StudioArtifactInspection item, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        byte[] bytes = await File.ReadAllBytesAsync(item.AbsolutePath, token).ConfigureAwait(false);
        string sha = Convert.ToHexString(SHA256.HashData(bytes));
        if (bytes.LongLength != item.ActualSize || !string.Equals(sha, item.ActualSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("An admitted Core C# HLS artifact changed after the publication was opened.");
        return bytes;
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
