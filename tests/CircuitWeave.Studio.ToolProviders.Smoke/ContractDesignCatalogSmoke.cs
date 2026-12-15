using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;

// Synthetic accepted metadata only. Loader integration is separate from wire fixtures.
internal static class ContractDesignCatalogSmoke
{
    private static string Pin(char c) => new(c, 64);
    private static StudioArtifactReference Artifact(string id, StudioArtifactKind kind, char pin) =>
        new(id, kind, id + ".fixture", Pin(pin), 8, "application/json");
    private static StudioArtifactInspection Inspection(StudioArtifactReference row) =>
        new(row, "/not-opened/" + row.RelativePath, row.Sha256!, true, row.ByteLength!.Value);
    private static StudioWorkspaceSession Session(IReadOnlyList<StudioArtifactReference> refs,
        string? graphId, StudioCSharpHlsDesignIndex? index = null)
    {
        var project = new StudioProjectManifest("studio.project/v1", "project", "test", refs, graphId);
        var graph = new StudioGraphSnapshot("studio.graph/v1", "preview-id", "module:preview", "preview",
            Array.Empty<StudioGraphNode>(), Array.Empty<StudioGraphEdge>());
        return new("unused", project, graph, refs.Select(Inspection).ToArray(), null, null, null, null,
            Array.Empty<string>(), CSharpHlsDesignIndex: index, ProjectManifestSha256: Pin('a'));
    }

    public static void Run()
    {
        var preview = Artifact("preview", StudioArtifactKind.HardwareIr, 'b');
        var hwir = Artifact("root-a-hwir", StudioArtifactKind.HardwareIr, 'c');
        var rtl = Artifact("root-a-rtl", StudioArtifactKind.SystemVerilog, 'd');
        var other = Artifact("unrelated-rtl", StudioArtifactKind.SystemVerilog, 'e');
        var indexRef = Artifact(CSharpHlsDesignIndexReader.ArtifactId, StudioArtifactKind.CandidateRunProvenance, 'f');
        var published = new StudioCSharpHlsRoot("A", "CandidateHwirPublished", "ok", "", "module-a",
            hwir.Id, hwir.Sha256, Pin('1'), "CandidateOnly", "Unmapped", rtl.Id, rtl.Sha256, "ok", "");
        var refused = new StudioCSharpHlsRoot("B", "NeedsContract", "needs", "", null,
            null, null, null, "NotRun", "Unmapped", null, null, "", "");
        foreach (string schema in new[] { CSharpHlsDesignIndexReader.SchemaV2, CSharpHlsDesignIndexReader.SchemaV3 })
        {
            var index = new StudioCSharpHlsDesignIndex(schema, Pin('2'), Pin('3'), "A", new[] { refused, published });
            var session = Session(new[] { preview, hwir, rtl, other, indexRef }, preview.Id, index);
            var catalog = CompiledDesignCatalog.Project(session)!;
            Check(catalog.Kind == StudioCompiledDesignCatalogKind.CSharpHlsDesignIndex &&
                catalog.DefaultDesign?.DesignId == "A" && catalog.Designs.Count == 2 &&
                catalog.DesignIndexSchema == schema && catalog.CoreSnapshotSha256 == Pin('2') &&
                catalog.CompanionSha256 == Pin('3') && catalog.DesignIndexArtifact?.RawSha256 == Pin('f') &&
                !catalog.CanAuthorizeExecution, "index identity and exact default (not first row)");
            var selected = catalog.Find(catalog.DefaultDesign!)!;
            Check(selected.RootId == "A" && selected.ModuleName == "module-a" && selected.TopModuleId is null &&
                selected.ProfileId is null && selected.Hwir?.RawSha256 == Pin('c') &&
                selected.CanonicalHwirSha256 == Pin('1') && selected.Rtl?.ArtifactId == rtl.Id &&
                catalog.Find(new("project", Pin('a'), "B"))?.Status == StudioCompiledDesignStatus.NeedsContract &&
                catalog.Find(new("project", Pin('0'), "A")) is null &&
                catalog.Find(new("project", Pin('a'), "a")) is null &&
                catalog.Find(new("other", Pin('a'), "A")) is null, "exact root identity and digest domains");
            Check(catalog.PublicationArtifacts.Any(a => a.ArtifactId == other.Id) &&
                catalog.Designs.All(d => d.Rtl?.ArtifactId != other.Id), "no unrelated RTL association");
            var view = session with { DesignCatalog = catalog, SelectedCSharpHlsRootId = "B" };
            Check(ReferenceEquals(view.DesignCatalog, (view with { SelectedCSharpHlsRootId = "A" }).DesignCatalog),
                "selection does not mutate publication catalog");
            var unpinned = session with { Artifacts = session.Artifacts.Select(a => a.Artifact.Id == indexRef.Id
                ? a with { HasDeclaredDigest = false } : a).ToArray() };
            Check(CompiledDesignCatalog.Project(unpinned)!.Find(catalog.DefaultDesign!)!.Hwir?.PinStatus ==
                StudioCatalogArtifactPinStatus.Unpinned, "index without manifest pin cannot establish root association pin");
            Refuse(session with { CSharpHlsDesignIndex = index with { DefaultRootId = "B" } });
            Refuse(session with { CSharpHlsDesignIndex = index with { Roots = new[] { published, published } } });
            Refuse(session with { CSharpHlsDesignIndex = index with { Roots = new[] { published with { HwirSha256 = Pin('0') } } } });
            Refuse(session with { CSharpHlsDesignIndex = index with { Roots = new[] { published with { RtlArtifactId = hwir.Id } } } });
            Refuse(session with { Artifacts = session.Artifacts.Append(session.Artifacts[0]).ToArray() });
        }
        var legacy = Session(new[] { preview, rtl, other }, preview.Id);
        var legacyCatalog = CompiledDesignCatalog.Project(legacy)!;
        Check(legacyCatalog.Kind == StudioCompiledDesignCatalogKind.ManifestDefault &&
            legacyCatalog.DefaultDesign?.DesignId == preview.Id && legacyCatalog.Designs.Single().RootId is null &&
            legacyCatalog.Designs.Single().Rtl is null && legacyCatalog.Designs.Single().TopModuleId == "module:preview",
            "legacy explicit default, never first RTL");
        var old = legacy with { Artifacts = legacy.Artifacts.Select(a => a with { HasDeclaredDigest = false }).ToArray() };
        Check(CompiledDesignCatalog.Project(old)!.Designs.Single().Hwir?.PinStatus == StudioCatalogArtifactPinStatus.Unpinned,
            "legacy without digest remains preview only");
        Check(CompiledDesignCatalog.Project(legacy with { ProjectManifestSha256 = null }) is null, "no invented publication revision");
        var draft = CompiledDesignCatalog.Project(Session(Array.Empty<StudioArtifactReference>(), null))!;
        Check(draft.Kind == StudioCompiledDesignCatalogKind.SourceOnly && draft.Designs.Count == 0 &&
            draft.DefaultDesign is null, "source-only has no invented design");
        Console.WriteLine("PASS managed ContractDesignCatalogSmoke (synthetic metadata controls).");
    }

    private static void Refuse(StudioWorkspaceSession session)
    {
        try { _ = CompiledDesignCatalog.Project(session); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException("Catalog negative control accepted.");
    }
    private static void Check(bool value, string message)
    {
        if (!value) throw new InvalidOperationException("Catalog smoke: " + message);
    }
}
