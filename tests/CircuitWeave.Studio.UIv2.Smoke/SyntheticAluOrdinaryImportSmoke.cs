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
        string experimentManifestPath = Path.Combine(sourceProjectRoot, "experiment-manifest.json");
        int experimentArtifactCount = ValidateExperimentManifest(experimentManifestPath);
        using JsonDocument experimentSourceDoc = JsonDocument.Parse(await File.ReadAllBytesAsync(experimentManifestPath));
        Check(experimentArtifactCount == 12,
            "all 12 experiment artifacts are contained and match declared byte length/SHA-256; status remains SyntheticOnly/CandidateOnly/NotAdmitted, Unmapped, NotEstablished");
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
            string bundleMutationRoot = Path.Combine(root, "bundle-mutation");
            CopyExperimentBundle(experimentManifestPath, bundleMutationRoot);
            string mutatedArtifact = Path.Combine(bundleMutationRoot, "artifacts", "alu-source.cs.txt");
            byte[] mutatedBytes = await File.ReadAllBytesAsync(mutatedArtifact);
            mutatedBytes[0] ^= 0x01;
            await File.WriteAllBytesAsync(mutatedArtifact, mutatedBytes);
            bool artifactMutationRefused = false;
            try { ValidateExperimentManifest(Path.Combine(bundleMutationRoot, "experiment-manifest.json")); }
            catch (InvalidDataException) { artifactMutationRefused = true; }
            Check(artifactMutationRefused, "one-byte mutation in experiment bundle is refused by its byte pins");

            bool ancestorLinkRefused = false;
            bool ancestorLinkUnavailable = false;
            string ancestorLinkRoot = Path.Combine(root, "ancestor-link");
            CopyExperimentBundle(experimentManifestPath, ancestorLinkRoot);
            string linkedArtifactsPath = Path.Combine(ancestorLinkRoot, "artifacts");
            Directory.Move(linkedArtifactsPath, Path.Combine(ancestorLinkRoot, "artifacts-in-package"));
            try
            {
                Directory.CreateSymbolicLink(linkedArtifactsPath, Path.Combine(sourceProjectRoot, "artifacts"));
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or PlatformNotSupportedException or IOException)
            { ancestorLinkUnavailable = true; }
            if (!ancestorLinkUnavailable)
            {
                try { ValidateExperimentManifest(Path.Combine(ancestorLinkRoot, "experiment-manifest.json")); }
                catch (InvalidDataException) { ancestorLinkRefused = true; }
            }
            Check(ancestorLinkRefused || ancestorLinkUnavailable,
                "ancestor-directory symlink escape is refused or explicitly unavailable");
            if (ancestorLinkUnavailable)
                Console.WriteLine("SKIPPED: ancestor-directory symlink probe unavailable on this host.");

            string promotedManifestPath = Path.Combine(bundleMutationRoot, "experiment-manifest-promoted.json");
            JsonNode promotedManifest = JsonNode.Parse(await File.ReadAllBytesAsync(
                Path.Combine(bundleMutationRoot, "experiment-manifest.json"))) ??
                throw new InvalidDataException("Experiment manifest is empty.");
            promotedManifest["scope"] = "Actual8080";
            await File.WriteAllBytesAsync(promotedManifestPath, JsonSerializer.SerializeToUtf8Bytes(promotedManifest));
            bool promotionRefused = false;
            try { ValidateExperimentManifest(promotedManifestPath); }
            catch (InvalidDataException) { promotionRefused = true; }
            Check(promotionRefused, "experiment status promotion is refused");

            JsonNode adcEquivalentManifest = JsonNode.Parse(await File.ReadAllBytesAsync(
                Path.Combine(bundleMutationRoot, "experiment-manifest.json"))) ??
                throw new InvalidDataException("Experiment manifest is empty.");
            adcEquivalentManifest["actualOpsAdc"] = "Equivalent";
            string adcEquivalentManifestPath = Path.Combine(bundleMutationRoot, "experiment-manifest-adc-equivalent.json");
            await File.WriteAllBytesAsync(adcEquivalentManifestPath,
                JsonSerializer.SerializeToUtf8Bytes(adcEquivalentManifest));
            bool actualAdcPromotionRefused = false;
            try { ValidateExperimentManifest(adcEquivalentManifestPath); }
            catch (InvalidDataException ex) when (ex.Message.Contains(
                       "status promotion or changed lineage/equivalence status", StringComparison.Ordinal))
            { actualAdcPromotionRefused = true; }
            Check(actualAdcPromotionRefused,
                "actualOpsAdc equivalence promotion is refused with its own status-field mutation");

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
            string topModuleId = graph.TopModuleId;
            Check((topModuleId == "module:synthetic_alu" ||
                   topModuleId == "module:synthetic_selected_carry_alu") &&
                  graph.Trust == StudioDocumentTrust.StructuralOnly,
                $"selected graph top and StructuralOnly trust (observed top={graph.TopModuleId}, trust={graph.Trust})");
            string moduleName = topModuleId["module:".Length..];
            bool moduleVisible = graph.Nodes.Any(n => n.Id == topModuleId);
            if (moduleName == "synthetic_alu")
            {
                Check(moduleVisible &&
                    graph.Nodes.Any(n => n.Id == "port:synthetic_alu:a") &&
                    graph.Nodes.Any(n => n.Id == "port:synthetic_alu:b") &&
                    graph.Nodes.Any(n => n.Id == "port:synthetic_alu:carry_in") &&
                    graph.Nodes.Any(n => n.Id == "port:synthetic_alu:result") &&
                    graph.Nodes.Any(n => n.Id == "port:synthetic_alu:carry") &&
                    graph.Nodes.Any(n => n.Id == "hwir:synthetic_alu:sum9"),
                    "ALU module, operand/result ports and operation nodes visible");
            }
            else
            {
                string[] expectedPorts = ["a", "b", "choose_carry", "result", "cy", "ac", "z", "s", "p"];
                Check(moduleVisible && expectedPorts.All(port =>
                    graph.Nodes.Any(n => n.Id == $"port:{moduleName}:{port}")) &&
                    graph.Nodes.Any(n => n.Id.StartsWith($"hwir:{moduleName}:", StringComparison.Ordinal)),
                    "six-output ALU module, selector, all flag/result ports and operations visible");
            }
            bool everyProjectArtifactMatches = sourceArtifacts.EnumerateArray().All(sourceArtifact =>
            {
                string artifactId = sourceArtifact.GetProperty("id").GetString() ?? string.Empty;
                string relative = sourceArtifact.GetProperty("relativePath").GetString() ?? string.Empty;
                string artifactPath = Path.GetFullPath(Path.Combine(sourceProjectRoot, relative));
                byte[] bytes = File.ReadAllBytes(artifactPath);
                string sha = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
                StudioArtifactInspection? inspection = prepared.Session.Artifacts
                    .SingleOrDefault(a => a.Artifact.Id == artifactId);
                return inspection is not null && inspection.ActualSize == bytes.LongLength &&
                    inspection.ActualSha256 == sha && inspection.Artifact.ByteLength == bytes.LongLength &&
                    inspection.Artifact.Sha256 == sha;
            });
            Check(prepared.Session.Artifacts.Count == sourceArtifacts.GetArrayLength() && everyProjectArtifactMatches,
                "every imported project artifact matches its declared and actual length/SHA-256");
            StudioSyntheticAluExperiment experiment = prepared.Session.SyntheticAluExperiment ??
                throw new InvalidOperationException("Synthetic ALU ordinary import smoke: experiment view is missing");
            Check(experiment.Scope == "SyntheticOnly" && experiment.Qualification == "CandidateOnly" &&
                experiment.Admission == "NotAdmitted" && experiment.RequestedMode == "Prototype" &&
                experiment.EffectiveMode == "Prototype" && experiment.ActualOpsAdc == "NotEstablished" &&
                experiment.SourceToRtl == "Unmapped" && prepared.Session.Graph.Trust == StudioDocumentTrust.StructuralOnly,
                "ordinary import exposes experiment status without changing graph trust");
            Check(experiment.VerifiedArtifactCount == 12 && experiment.DeclaredArtifactCount == 12 &&
                experiment.ArtifactPaths.SequenceEqual(experimentSourceDoc.RootElement.GetProperty("artifacts")
                    .EnumerateArray().Select(artifact => artifact.GetProperty("path").GetString() ?? string.Empty),
                    StringComparer.Ordinal) &&
                experiment.RequestSha256 == experimentSourceDoc.RootElement.GetProperty("requestSha256").GetString(),
                "imported experiment view exposes all full manifest-relative paths and request identity");
            Check(experiment.Checks == experimentSourceDoc.RootElement.GetProperty("checks").GetString() &&
                experiment.ValidatorDigest == experimentSourceDoc.RootElement.GetProperty("validatorDigest").GetString(),
                "imported experiment view exposes the exact checks summary and validator digest");

            var priorDocs = prepared.CreateDocuments(state.Documents);
            AcceptedWorkspaceState accepted = state.TryAccept(state.Identity, gate, open, open.Token,
                prepared.Session, prepared.Bindings, priorDocs) ??
                throw new InvalidOperationException("Synthetic ALU ordinary import smoke: initial commit failed");
            Check(accepted.Session?.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
                accepted.Documents.Tabs.Contains(WorkbenchView.Hwir), "ordinary UI state accepts structural graph view");

            JsonNode duplicateExperimentPin = JsonNode.Parse(await File.ReadAllBytesAsync(
                Path.Combine(packageRoot, "experiment-manifest.json"))) ??
                throw new InvalidDataException("Experiment manifest is empty.");
            JsonArray duplicateExperimentRows = duplicateExperimentPin["artifacts"]?.AsArray() ??
                throw new InvalidDataException("Experiment manifest artifacts are missing.");
            duplicateExperimentRows[duplicateExperimentRows.Count - 1] = duplicateExperimentRows[0]!.DeepClone();
            byte[] duplicateExperimentBytes = JsonSerializer.SerializeToUtf8Bytes(duplicateExperimentPin);
            await File.WriteAllBytesAsync(Path.Combine(packageRoot, "experiment-manifest.json"), duplicateExperimentBytes);
            JsonNode duplicateExperimentProject = JsonNode.Parse(sourceManifestBytes) ??
                throw new InvalidDataException("Project manifest is empty.");
            JsonObject experimentManifestArtifact = duplicateExperimentProject["artifacts"]?.AsArray()?
                .OfType<JsonObject>().Single(a => a["mediaType"]?.GetValue<string>() ==
                    "application/vnd.circuitweave.synthetic-alu-experiment+json") ??
                throw new InvalidDataException("Project experiment-manifest artifact is missing.");
            experimentManifestArtifact["sha256"] = Convert.ToHexString(SHA256.HashData(duplicateExperimentBytes)).ToLowerInvariant();
            experimentManifestArtifact["byteLength"] = duplicateExperimentBytes.LongLength;
            await File.WriteAllBytesAsync(manifestPath, JsonSerializer.SerializeToUtf8Bytes(duplicateExperimentProject));
            OperationTicket duplicateExperimentReload = gate.Begin();
            WorkspaceLoadResult duplicateExperiment = await coordinator.PrepareAsync(
                new WorkspaceLoadRequest(manifestPath, WorkspaceOpenKind.Reload), accepted.Documents, [], duplicateExperimentReload.Token);
            AcceptedWorkspaceState retainedAfterDuplicateExperiment = accepted.TryRetainAfterUnprepared(
                accepted.Identity, gate, duplicateExperimentReload, duplicateExperiment) ?? accepted;
            Check(duplicateExperiment.Status == WorkspaceLoadStatus.Refused && duplicateExperiment.Prepared is null,
                "ordinary import refuses duplicate experiment-manifest pins even when outer project bytes are repinned");
            Check(retainedAfterDuplicateExperiment.IsStale &&
                ReferenceEquals(retainedAfterDuplicateExperiment.Session, accepted.Session),
                "duplicate experiment-manifest pins retain last accepted workspace");
            await File.WriteAllBytesAsync(Path.Combine(packageRoot, "experiment-manifest.json"),
                await File.ReadAllBytesAsync(experimentManifestPath));
            await File.WriteAllBytesAsync(manifestPath, sourceManifestBytes);

            JsonNode missingBundleArtifact = JsonNode.Parse(sourceManifestBytes) ??
                throw new InvalidDataException("Project manifest is empty.");
            JsonArray missingBundleRows = missingBundleArtifact["artifacts"]?.AsArray() ??
                throw new InvalidDataException("Project manifest artifacts are missing.");
            JsonNode? vectorsArtifact = missingBundleRows.OfType<JsonObject>().SingleOrDefault(a =>
                a["relativePath"]?.GetValue<string>() == "artifacts/alu-vectors.hex");
            if (vectorsArtifact is null) throw new InvalidDataException("Project vector artifact is missing.");
            missingBundleRows.Remove(vectorsArtifact);
            await File.WriteAllBytesAsync(manifestPath, JsonSerializer.SerializeToUtf8Bytes(missingBundleArtifact));
            OperationTicket missingBundleReload = gate.Begin();
            WorkspaceLoadResult missingBundle = await coordinator.PrepareAsync(
                new WorkspaceLoadRequest(manifestPath, WorkspaceOpenKind.Reload), accepted.Documents, [], missingBundleReload.Token);
            AcceptedWorkspaceState retainedAfterMissingBundle = accepted.TryRetainAfterUnprepared(
                accepted.Identity, gate, missingBundleReload, missingBundle) ?? accepted;
            Check(missingBundle.Status == WorkspaceLoadStatus.Refused && missingBundle.Prepared is null,
                "ordinary import refuses experiment manifest references absent from project artifact pins");
            Check(retainedAfterMissingBundle.IsStale && ReferenceEquals(retainedAfterMissingBundle.Session, accepted.Session) &&
                ReferenceEquals(retainedAfterMissingBundle.Documents, accepted.Documents),
                "missing experiment artifact retains last accepted workspace");

            JsonNode duplicateBundleArtifact = JsonNode.Parse(sourceManifestBytes) ??
                throw new InvalidDataException("Project manifest is empty.");
            JsonArray duplicateBundleRows = duplicateBundleArtifact["artifacts"]?.AsArray() ??
                throw new InvalidDataException("Project manifest artifacts are missing.");
            JsonObject vectorRow = duplicateBundleRows.OfType<JsonObject>().Single(a =>
                a["relativePath"]?.GetValue<string>() == "artifacts/alu-vectors.hex");
            duplicateBundleRows.Add(vectorRow.DeepClone());
            await File.WriteAllBytesAsync(manifestPath, JsonSerializer.SerializeToUtf8Bytes(duplicateBundleArtifact));
            OperationTicket duplicateBundleReload = gate.Begin();
            WorkspaceLoadResult duplicateBundle = await coordinator.PrepareAsync(
                new WorkspaceLoadRequest(manifestPath, WorkspaceOpenKind.Reload), accepted.Documents, [], duplicateBundleReload.Token);
            AcceptedWorkspaceState retainedAfterDuplicateBundle = accepted.TryRetainAfterUnprepared(
                accepted.Identity, gate, duplicateBundleReload, duplicateBundle) ?? accepted;
            Check(duplicateBundle.Status == WorkspaceLoadStatus.Refused && duplicateBundle.Prepared is null,
                "ordinary import refuses duplicate project artifact IDs in experiment bundle");
            Check(retainedAfterDuplicateBundle.IsStale && ReferenceEquals(retainedAfterDuplicateBundle.Session, accepted.Session),
                "duplicate experiment artifact retains last accepted workspace");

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

    private static int ValidateExperimentManifest(string manifestPath)
    {
        byte[] manifestBytes = File.ReadAllBytes(manifestPath);
        using JsonDocument document = JsonDocument.Parse(manifestBytes);
        JsonElement manifest = document.RootElement;
        void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidDataException("Synthetic ALU experiment manifest: " + message);
        }

        Require(manifest.GetProperty("schema").GetString() == "circuitweave.synthetic-alu-experiment/v1",
            "unexpected schema");
        Require(manifest.GetProperty("scope").GetString() == "SyntheticOnly" &&
            manifest.GetProperty("qualification").GetString() == "CandidateOnly" &&
            manifest.GetProperty("admission").GetString() == "NotAdmitted" &&
            manifest.GetProperty("sourceToRtl").GetString() == "Unmapped" &&
            manifest.GetProperty("actualOpsAdc").GetString() == "NotEstablished",
            "status promotion or changed lineage/equivalence status");

        string packageRoot = Path.GetDirectoryName(Path.GetFullPath(manifestPath))!;
        string canonicalRoot = ResolvePathThroughLinks(packageRoot);
        JsonElement artifacts = manifest.GetProperty("artifacts");
        Require(artifacts.ValueKind == JsonValueKind.Array && artifacts.GetArrayLength() == 12,
            "expected exactly 12 pinned artifacts");
        var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (JsonElement artifact in artifacts.EnumerateArray())
        {
            string relative = artifact.GetProperty("path").GetString() ?? string.Empty;
            Require(relative.Length > 0 && !Path.IsPathRooted(relative), "artifact path must be relative");
            string candidate = Path.GetFullPath(Path.Combine(packageRoot, relative));
            string relativeToRoot = Path.GetRelativePath(packageRoot, candidate);
            Require(relativeToRoot != ".." && !relativeToRoot.StartsWith(".." + Path.DirectorySeparatorChar,
                StringComparison.Ordinal) && !Path.IsPathRooted(relativeToRoot), "artifact path escapes package root");
            string canonicalCandidate = ResolvePathThroughLinks(candidate);
            string canonicalRelative = Path.GetRelativePath(canonicalRoot, canonicalCandidate);
            Require(canonicalRelative != ".." && !canonicalRelative.StartsWith(".." + Path.DirectorySeparatorChar,
                StringComparison.Ordinal) && !Path.IsPathRooted(canonicalRelative), "artifact symlink escapes package root");
            Require(seenPaths.Add(relative), "duplicate artifact path");
            byte[] bytes = File.ReadAllBytes(canonicalCandidate);
            long expectedLength = artifact.GetProperty("bytes").GetInt64();
            string expectedSha = artifact.GetProperty("sha256").GetString() ?? string.Empty;
            string actualSha = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
            Require(bytes.LongLength == expectedLength &&
                string.Equals(actualSha, expectedSha, StringComparison.OrdinalIgnoreCase),
                "artifact byte length/SHA-256 mismatch: " + relative);
        }
        return artifacts.GetArrayLength();
    }

    private static string ResolvePathThroughLinks(string path)
    {
        string fullPath = Path.GetFullPath(path);
        string current = Path.GetPathRoot(fullPath) ?? throw new InvalidDataException("Path has no root.");
        string remainder = fullPath[current.Length..];
        foreach (string segment in remainder.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
                     StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, segment);
            FileSystemInfo item = Directory.Exists(current) ? new DirectoryInfo(current) : new FileInfo(current);
            if (item.LinkTarget is not null)
            {
                FileSystemInfo resolved = item.ResolveLinkTarget(returnFinalTarget: true) ??
                    throw new InvalidDataException("Could not resolve package path link: " + current);
                current = Path.GetFullPath(resolved.FullName);
            }
        }
        return Path.GetFullPath(current);
    }

    private static void CopyExperimentBundle(string manifestPath, string destinationRoot)
    {
        Directory.CreateDirectory(destinationRoot);
        byte[] bytes = File.ReadAllBytes(manifestPath);
        using JsonDocument document = JsonDocument.Parse(bytes);
        string sourceRoot = Path.GetDirectoryName(Path.GetFullPath(manifestPath))!;
        foreach (JsonElement artifact in document.RootElement.GetProperty("artifacts").EnumerateArray())
        {
            string relative = artifact.GetProperty("path").GetString()!;
            string source = Path.GetFullPath(Path.Combine(sourceRoot, relative));
            string destination = Path.GetFullPath(Path.Combine(destinationRoot, relative));
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(source, destination);
        }
        File.WriteAllBytes(Path.Combine(destinationRoot, "experiment-manifest.json"), bytes);
    }

}
