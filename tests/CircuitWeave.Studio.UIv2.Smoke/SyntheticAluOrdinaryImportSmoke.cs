using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Bindings;
using CircuitWeave.Studio.UIv2.Navigation;
using CircuitWeave.Studio.UIv2.Services;
using CircuitWeave.Studio.UIv2.State;

/// <summary>Ordinary studio.project.json import for a synthetic-only HWIR fixture.</summary>
internal static class SyntheticAluOrdinaryImportSmoke
{
    public static async Task<int> RunAsync(string studioProjectPath)
    {
        int checks = 0;
        void Check(bool condition, string name)
        {
            checks++;
            if (!condition) throw new InvalidOperationException("Synthetic ALU ordinary import smoke: " + name);
        }

        string sourceManifest = Path.GetFullPath(studioProjectPath);
        byte[] sourceManifestBytes = await File.ReadAllBytesAsync(sourceManifest);
        using JsonDocument sourceDoc = JsonDocument.Parse(sourceManifestBytes);
        JsonElement sourceRootElement = sourceDoc.RootElement;
        string sourceProjectRoot = Path.GetDirectoryName(sourceManifest)!;
        string selectedId = sourceRootElement.GetProperty("defaultGraphArtifactId").GetString() ??
            throw new InvalidDataException("Synthetic ALU project has no default graph artifact.");
        JsonElement sourceArtifacts = sourceRootElement.GetProperty("artifacts");
        JsonElement selected = sourceArtifacts.EnumerateArray().Single(a =>
            a.GetProperty("id").GetString() == selectedId &&
            a.GetProperty("kind").GetString() == "hardwareIr");
        string selectedRelativePath = selected.GetProperty("relativePath").GetString() ??
            throw new InvalidDataException("Synthetic ALU HWIR path is missing.");
        string sourceArtifactPath = Path.GetFullPath(Path.Combine(sourceProjectRoot, selectedRelativePath));
        if (!sourceArtifactPath.StartsWith(sourceProjectRoot + Path.DirectorySeparatorChar,
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            throw new InvalidDataException("Synthetic ALU HWIR path escapes its package.");
        byte[] hwir = await File.ReadAllBytesAsync(sourceArtifactPath);
        string hwirSha = Convert.ToHexString(SHA256.HashData(hwir)).ToLowerInvariant();
        string root = Path.Combine(Path.GetTempPath(), "cwstudio-synthetic-alu-import-" + Guid.NewGuid().ToString("N"));
        string packageRoot = Path.Combine(root, "package");
        Directory.CreateDirectory(packageRoot);
        try
        {
            foreach (JsonElement sourceArtifact in sourceArtifacts.EnumerateArray())
            {
                string relative = sourceArtifact.GetProperty("relativePath").GetString() ??
                    throw new InvalidDataException("Project artifact has no relative path.");
                string source = Path.GetFullPath(Path.Combine(sourceProjectRoot, relative));
                if (!source.StartsWith(sourceProjectRoot + Path.DirectorySeparatorChar,
                        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                    throw new InvalidDataException("Project artifact path escapes its package.");
                string destination = Path.GetFullPath(Path.Combine(packageRoot, relative));
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                File.Copy(source, destination);
            }
            string manifestPath = Path.Combine(packageRoot, "studio.project.json");
            await File.WriteAllBytesAsync(manifestPath, sourceManifestBytes);

            var gateway = new ReadOnlyProjectGateway();
            var bindingReader = new AcceptedBindingsReader();
            var coordinator = new WorkspaceLoadCoordinator(gateway.OpenAsync,
                gateway.OpenCSharpHlsAsync, bindingReader.ReadAsync);
            using var gate = new ProjectLoadGate();
            AcceptedWorkspaceState state = AcceptedWorkspaceState.Initial;
            OperationTicket open = gate.Begin();
            WorkspaceLoadResult loaded = await coordinator.PrepareAsync(
                new WorkspaceLoadRequest(manifestPath, OpenHwir: true), state.Documents, [], open.Token);
            Check(loaded.Status == WorkspaceLoadStatus.Prepared && loaded.Prepared is not null,
                "ordinary project loader admits pinned fixture: " + loaded.Error);
            PreparedWorkspaceLoad prepared = loaded.Prepared!;
            StudioGraphSnapshot graph = prepared.Session.Graph;
            Check(graph.TopModuleId == "module:synthetic_alu" && graph.Trust == StudioDocumentTrust.StructuralOnly,
                $"selected graph top and StructuralOnly trust (observed top={graph.TopModuleId}, trust={graph.Trust})");
            Check(graph.Nodes.Any(n => n.Id == "module:synthetic_alu") &&
                graph.Nodes.Any(n => n.Id == "port:synthetic_alu:a") &&
                graph.Nodes.Any(n => n.Id == "port:synthetic_alu:b") &&
                graph.Nodes.Any(n => n.Id == "port:synthetic_alu:carry_in") &&
                graph.Nodes.Any(n => n.Id == "port:synthetic_alu:result") &&
                graph.Nodes.Any(n => n.Id == "port:synthetic_alu:carry") &&
                graph.Nodes.Any(n => n.Id == "hwir:synthetic_alu:sum9"),
                "ALU module, operand/result ports and operation nodes visible");
            StudioArtifactInspection inspectedArtifact = prepared.Session.Artifacts.Single(a => a.Artifact.Id == selectedId);
            Check(inspectedArtifact.ActualSize == hwir.LongLength && inspectedArtifact.ActualSha256 == hwirSha &&
                inspectedArtifact.Artifact.ByteLength == hwir.LongLength && inspectedArtifact.Artifact.Sha256 == hwirSha,
                "captured artifact bytes match declared length and SHA-256");

            var priorDocs = prepared.CreateDocuments(state.Documents);
            AcceptedWorkspaceState accepted = state.TryAccept(state.Identity, gate, open, open.Token,
                prepared.Session, prepared.Bindings, priorDocs) ??
                throw new InvalidOperationException("Synthetic ALU ordinary import smoke: initial commit failed");
            Check(accepted.Session?.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
                accepted.Documents.Tabs.Contains(WorkbenchView.Hwir), "ordinary UI state accepts structural graph view");

            JsonNode badManifest = JsonNode.Parse(sourceManifestBytes) ??
                throw new InvalidDataException("Project manifest is empty.");
            JsonArray artifactArray = badManifest["artifacts"]?.AsArray() ??
                throw new InvalidDataException("Project manifest artifacts are missing.");
            JsonObject graphArtifact = artifactArray.OfType<JsonObject>().Single(a =>
                a["id"]?.GetValue<string>() == selectedId);
            graphArtifact["sha256"] = new string('0', 64);
            await File.WriteAllBytesAsync(manifestPath, JsonSerializer.SerializeToUtf8Bytes(badManifest));
            OperationTicket badReload = gate.Begin();
            WorkspaceLoadResult refused = await coordinator.PrepareAsync(
                new WorkspaceLoadRequest(manifestPath, WorkspaceOpenKind.Reload), accepted.Documents, [], badReload.Token);
            AcceptedWorkspaceState retained = accepted.TryRetainAfterUnprepared(
                accepted.Identity, gate, badReload, refused) ?? accepted;
            Check(refused.Status == WorkspaceLoadStatus.Refused && refused.Prepared is null &&
                refused.RevalidationPath == manifestPath, "tampered digest is refused by ordinary loader");
            Check(retained.IsStale && ReferenceEquals(retained.Session, accepted.Session) &&
                ReferenceEquals(retained.Bindings, accepted.Bindings) &&
                ReferenceEquals(retained.Documents, accepted.Documents),
                "failed replacement retains last accepted graph, bindings and UI documents");
            return checks;
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

}
