using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.Model;
using CircuitWeave.Studio.UIv2.State;
using CircuitWeave.Studio.UIv2.Services;

internal static class ArtifactTextPreviewSmoke
{
    public static async Task<int> RunAsync()
    {
        int checks = 0;
        void Check(bool condition, string scenario)
        {
            checks++;
            if (!condition) throw new InvalidOperationException("Artifact text preview smoke: " + scenario);
        }

        byte[] text = Encoding.UTF8.GetBytes("digraph G { a -> b; }\n");
        string sha = Sha(text);
        foreach (StudioArtifactKind kind in new[] { StudioArtifactKind.HardwareIr,
            StudioArtifactKind.DotGraph,
            StudioArtifactKind.Mlir, StudioArtifactKind.SourceMap,
            StudioArtifactKind.BridgeProvenance })
        {
            var artifact = Pinned(kind, text, sha);
            ArtifactTextPreview preview = ArtifactTextPreviewProjection.Project(
                artifact, sha, text.Length, sha, text);
            Check(preview.CanDisplay && preview.Text == Encoding.UTF8.GetString(text) &&
                preview.Reason.Contains("read-only", StringComparison.Ordinal),
                "supported pinned UTF-8 text displays as read-only: " + kind);
        }

        byte[] controls = Encoding.UTF8.GetBytes("safe\u0000\u001Ftext\u202Ehidden\u001B[31m\n");
        string controlsSha = Sha(controls);
        ArtifactTextPreview sanitized = ArtifactTextPreviewProjection.Project(
            Pinned(StudioArtifactKind.Mlir, controls, controlsSha), controlsSha,
            controls.Length, controlsSha, controls);
        Check(sanitized.CanDisplay && sanitized.Text == "safe\uFFFD\uFFFDtext\uFFFDhidden\uFFFD[31m\n",
            "unsafe C0 and bidi controls are visibly replaced while line breaks remain");

        var supported = Pinned(StudioArtifactKind.DotGraph, text, sha);
        Check(!ArtifactTextPreviewProjection.Project(
                supported with { Kind = StudioArtifactKind.VcdWaveform }, sha,
                text.Length, sha, text).CanDisplay,
            "binary and non-text artifact kind refused");
        Check(!ArtifactTextPreviewProjection.Project(
                supported with { Sha256 = null }, sha, text.Length, sha, text).CanDisplay &&
            !ArtifactTextPreviewProjection.Project(
                supported with { ByteLength = null }, sha, text.Length, sha, text).CanDisplay,
            "missing declared SHA or length refused");
        Check(!ArtifactTextPreviewProjection.Project(
                supported with { Sha256 = "bad" }, sha, text.Length, sha, text).CanDisplay,
            "malformed declared digest refused");
        Check(!ArtifactTextPreviewProjection.Project(
                supported, new string('b', 64), text.Length, sha, text).CanDisplay &&
            !ArtifactTextPreviewProjection.Project(
                supported, sha, text.Length + 1, sha, text).CanDisplay &&
            !ArtifactTextPreviewProjection.Project(
                supported, sha, text.Length, new string('b', 64), text).CanDisplay,
            "wrong admitted SHA, length or secure-read digest refused");
        byte[] tamperedSameLength = (byte[])text.Clone();
        tamperedSameLength[0] ^= 1;
        Check(!ArtifactTextPreviewProjection.Project(
                supported, sha, text.Length, sha, tamperedSameLength).CanDisplay,
            "same-length bytes inconsistent with secure-read digest refused");

        byte[] tooLarge = new byte[ArtifactTextPreviewProjection.MaxBytes + 1];
        string largeSha = Sha(tooLarge);
        Check(!ArtifactTextPreviewProjection.Project(
                Pinned(StudioArtifactKind.Mlir, tooLarge, largeSha), largeSha,
                tooLarge.Length, largeSha, tooLarge).CanDisplay,
            "over-limit pinned text refused before decode");

        byte[] invalidUtf8 = [0xC3, 0x28];
        string invalidSha = Sha(invalidUtf8);
        Check(!ArtifactTextPreviewProjection.Project(
                Pinned(StudioArtifactKind.SourceMap, invalidUtf8, invalidSha), invalidSha,
                invalidUtf8.Length, invalidSha, invalidUtf8).CanDisplay,
            "malformed UTF-8 refused instead of lossy decoding");

        using var temp = new TempRoot();
        DirectoryInfo root = temp.Directory;
        var reader = new VerifiedArtifactTextPreviewReader();
        string projectPath = Path.Combine(root.FullName, "studio.project.json");
        await File.WriteAllTextAsync(projectPath, "{}", Encoding.UTF8);
        string relative = "artifacts/preview.dot";
        string contentPath = Path.Combine(root.FullName, "artifacts", "preview.dot");
        Directory.CreateDirectory(Path.GetDirectoryName(contentPath)!);
        byte[] fileBytes = Encoding.UTF8.GetBytes("digraph P { source -> rtl; }\n");
        await File.WriteAllBytesAsync(contentPath, fileBytes);
        string fileSha = Sha(fileBytes);
        var fileArtifact = new StudioArtifactReference("preview", StudioArtifactKind.DotGraph,
            relative, fileSha, fileBytes.LongLength);
        var fileInspection = new StudioArtifactInspection(fileArtifact, contentPath,
            fileSha, true, fileBytes.LongLength);
        StudioWorkspaceSession MakeSession(StudioArtifactReference declared,
            StudioArtifactInspection inspected) => new(projectPath,
                new StudioProjectManifest(StudioContractVersions.Project, "preview-project",
                    "TEST ONLY", [declared]),
                new StudioGraphSnapshot(StudioContractVersions.Graph, "preview-snapshot",
                    "top", "TEST ONLY", [], []), [inspected], null, null, null,
                null, []);

        const long revision = 5;
        StudioWorkspaceSession fileSession = MakeSession(fileArtifact, fileInspection);
        ArtifactDocumentIdentity fileIdentity = ArtifactDocumentIdentity.Capture(
            fileSession, revision, fileInspection)!;
        ArtifactTextPreview loaded = await reader.ReadAsync(fileSession, fileInspection,
            fileIdentity, root.FullName, revision);
        Check(loaded.CanDisplay && loaded.Text == Encoding.UTF8.GetString(fileBytes),
            "service securely reads and previews one exact pinned temp file");

        byte[] tampered = (byte[])fileBytes.Clone();
        tampered[0] ^= 1;
        await File.WriteAllBytesAsync(contentPath, tampered);
        ArtifactTextPreview wrongFileSha = await reader.ReadAsync(fileSession, fileInspection,
            fileIdentity, root.FullName, revision);
        Check(!wrongFileSha.CanDisplay && wrongFileSha.Reason.Contains("InvalidDataException",
                StringComparison.Ordinal) && !wrongFileSha.Reason.Contains(root.FullName,
                StringComparison.Ordinal),
            "secure reader rejects same-length mutated payload without exposing local path");

        File.Delete(contentPath);
        ArtifactTextPreview missing = await reader.ReadAsync(fileSession, fileInspection,
            fileIdentity, root.FullName, revision);
        Check(!missing.CanDisplay && missing.Reason.Contains("IOException",
                StringComparison.Ordinal), "missing pinned file fails closed: " + missing.Reason);

        byte[] oversized = new byte[ArtifactTextPreviewProjection.MaxBytes + 1];
        string oversizedSha = Sha(oversized);
        string oversizedRelative = "artifacts/large.mlir";
        string oversizedPath = Path.Combine(root.FullName, "artifacts", "large.mlir");
        var oversizedRef = new StudioArtifactReference("large", StudioArtifactKind.Mlir,
            oversizedRelative, oversizedSha, oversized.LongLength);
        var oversizedInspection = new StudioArtifactInspection(oversizedRef, oversizedPath,
            oversizedSha, true, oversized.LongLength);
        StudioWorkspaceSession oversizedSession = MakeSession(oversizedRef, oversizedInspection);
        ArtifactDocumentIdentity oversizedIdentity = ArtifactDocumentIdentity.Capture(
            oversizedSession, revision, oversizedInspection)!;
        ArtifactTextPreview deniedLarge = await reader.ReadAsync(oversizedSession,
            oversizedInspection, oversizedIdentity, root.FullName, revision);
        Check(!deniedLarge.CanDisplay && deniedLarge.Reason.Contains("preview limit",
                StringComparison.OrdinalIgnoreCase) && !File.Exists(oversizedPath),
            "oversized artifact refused before opening the payload");

        ArtifactTextPreview stale = await reader.ReadAsync(fileSession, fileInspection,
            fileIdentity with { Revision = revision - 1 }, root.FullName, revision);
        ArtifactTextPreview wrongRoot = await reader.ReadAsync(fileSession, fileInspection,
            fileIdentity, Path.GetTempPath(), revision);
        Check(!stale.CanDisplay && stale.Reason.Contains("Stale", StringComparison.Ordinal) &&
            !wrongRoot.CanDisplay && wrongRoot.Reason.Contains("Workspace path", StringComparison.Ordinal),
            "stale identity and mismatched project root never read content");

        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        bool cancellationPropagated;
        try
        {
            _ = await reader.ReadAsync(fileSession, fileInspection, fileIdentity,
                root.FullName, revision, cancelled.Token);
            cancellationPropagated = false;
        }
        catch (OperationCanceledException) { cancellationPropagated = true; }
        Check(cancellationPropagated, "pre-cancelled exact preview stops before reading");

        return checks;
    }

    private static StudioArtifactReference Pinned(StudioArtifactKind kind,
        byte[] bytes, string sha) => new("test-artifact", kind,
            "artifacts/test.txt", sha, bytes.LongLength);

    private static string Sha(byte[] bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private sealed class TempRoot : IDisposable
    {
        public DirectoryInfo Directory { get; } =
            System.IO.Directory.CreateTempSubdirectory("cw-artifact-preview-");

        public void Dispose()
        {
            if (Directory.Exists) Directory.Delete(recursive: true);
        }
    }
}
