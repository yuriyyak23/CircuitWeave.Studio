using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Bindings;

internal static class BindingArtifactChoiceChecks
{
    internal static void Run(Action<bool, string> check, StudioWorkspaceSession seed)
    {
        // TEST ONLY: byte identities and exact routing; no JSON read, resolver or hardware claims.
        string a = new('a', 64), b = new('b', 64), c = new('c', 64), d = new('d', 64);
        StudioArtifactReference m1 = new("manifest-1", StudioArtifactKind.HardwareBindings,
            "m1.json", a, 120);
        StudioArtifactReference m2 = new("manifest-2", StudioArtifactKind.HardwareBindings,
            "m2.json", b, 140);
        StudioArtifactReference l1 = new("lock-1", StudioArtifactKind.ToolchainLock,
            "l1.json", c, 130);
        StudioArtifactReference l2 = new("lock-2", StudioArtifactKind.ToolchainLock,
            "l2.json", d, 160);
        StudioArtifactInspection Inspect(StudioArtifactReference item) =>
            new(item, "C:\\test\\published\\" + item.RelativePath, item.Sha256!, true,
                item.ByteLength!.Value);
        var manifestA = Inspect(m1);
        var manifestB = Inspect(m2);
        var lockA = Inspect(l1);
        var lockB = Inspect(l2);
        StudioWorkspaceSession Make(IReadOnlyList<StudioArtifactReference> refs,
            IReadOnlyList<StudioArtifactInspection> inspected) => seed with
        {
            Project = seed.Project with { Artifacts = refs },
            Artifacts = inspected
        };

        var published = Make([m1, l1, m2, l2], [manifestA, lockA, manifestB, lockB]);
        var inventory = BindingArtifactSelection.Inventory(published);
        check(inventory.Refusal is null &&
            inventory.Manifests.Select(x => x.Artifact.Id).SequenceEqual(["manifest-1", "manifest-2"]) &&
            inventory.Locks.Select(x => x.Artifact.Id).SequenceEqual(["lock-1", "lock-2"]),
            "S02 explicit picker preserves loader-listed exact IDs with no implicit join");
        var chosen = BindingArtifactSelection.Choose(published, "manifest-2", "lock-1");
        check(chosen.Admitted &&
            chosen.Manifest?.Artifact.Id == "manifest-2" &&
            chosen.Lock?.Artifact.Id == "lock-1" &&
            chosen.Reason.Contains("NOT RUN", StringComparison.Ordinal),
            "S02 independently select any accepted manifest and lock; no inferred compatibility");
        check(!BindingArtifactSelection.Choose(published, "manifest-2", null).Admitted &&
            !BindingArtifactSelection.Choose(published, "manifest-2", "unknown").Admitted &&
            !BindingArtifactSelection.Choose(published, "unknown", "lock-1").Admitted,
            "S02 multiple accepted locks require explicit ID, no fallback to first");
        check(!BindingArtifactSelection.Choose(published, "manifest-1", "manifest-1").Admitted,
            "S02 cannot use manifest itself as a lock");

        var noLock = Make([m1], [manifestA]);
        check(BindingArtifactSelection.Choose(noLock, "manifest-1", null).Admitted &&
            BindingArtifactSelection.Choose(noLock, "manifest-1", null).Lock is null &&
            !BindingArtifactSelection.Choose(noLock, "manifest-1", "lock-1").Admitted,
            "S02 explicit no-lock authoring is allowed only with zero published locks");
        var forged = Make([m1, l1], [manifestA with { ActualSha256 = b }, lockA]);
        check(!BindingArtifactSelection.Choose(forged, "manifest-1", "lock-1").Admitted,
            "S02 changed observed manifest SHA cannot be selected");
        var changedLength = Make([m1, l1], [manifestA, lockA with { ActualSize = 999 }]);
        check(!BindingArtifactSelection.Choose(changedLength, "manifest-1", "lock-1").Admitted,
            "S02 changed observed lock size cannot be selected");
        var unpinned = Make([m1 with { Sha256 = null }, l1],
            [manifestA with { Artifact = m1 with { Sha256 = null }, HasDeclaredDigest = false }, lockA]);
        check(!BindingArtifactSelection.Choose(unpinned, "manifest-1", "lock-1").Admitted,
            "S02 an accepted but unpinned manifest is not a pinned explicit choice");
        var missingRef = Make([m1, l1], [manifestA, lockB]);
        check(!BindingArtifactSelection.Choose(missingRef, "manifest-1", "lock-2").Admitted,
            "S02 an observed artifact absent from the publication cannot be selected");
        var duplicate = Make([m1, l1], [manifestA, manifestA, lockA]);
        check(BindingArtifactSelection.Inventory(duplicate).Refusal is not null &&
            !BindingArtifactSelection.Choose(duplicate, "manifest-1", "lock-1").Admitted,
            "S02 duplicated loader artifact ID is rejected before picker render");
        var tooMany = Enumerable.Range(0, BindingArtifactSelection.MaxSelectable + 1).Select(i =>
        {
            var artifact = m1 with { Id = "manifest-" + i };
            return Inspect(artifact);
        }).ToArray();
        var oversized = Make(tooMany.Select(x => x.Artifact).ToArray(), tooMany);
        check(BindingArtifactSelection.Inventory(oversized).Refusal is not null &&
            !BindingArtifactSelection.Choose(oversized, "manifest-0", null).Admitted,
            "S02 more than 16 selectable manifests fail closed");
        var wrongCase = BindingArtifactSelection.Choose(published, "MANIFEST-2", "lock-1");
        check(!wrongCase.Admitted, "S02 artifact IDs are ordinal case sensitive");
        check(BindingArtifactSelection.Choose(published, "manifest-1", "lock-2").Admitted &&
            !BindingArtifactSelection.Choose(published, "manifest-1", "lock-2")
                .Reason.Contains("Verified", StringComparison.Ordinal),
            "S02 selecting an accepted lock never implies qualified hardware");
    }
}
