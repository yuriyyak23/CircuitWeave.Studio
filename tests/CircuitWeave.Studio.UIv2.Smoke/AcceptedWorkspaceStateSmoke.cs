using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Bindings;
using CircuitWeave.Studio.UIv2.Navigation;
using CircuitWeave.Studio.UIv2.Services;
using CircuitWeave.Studio.UIv2.State;

internal static class AcceptedWorkspaceStateSmoke
{
    public static int Run()
    {
        int checks = 0;
        void Check(bool condition, string name)
        {
            checks++;
            if (!condition) throw new InvalidOperationException("Accepted workspace smoke: " + name);
        }
        // TEST-ONLY DTOs; no claim that these are admitted production publications.
        StudioWorkspaceSession Fixture(string id) => new(
            "TEST-ONLY/" + id + "/studio.project.json",
            new StudioProjectManifest(StudioContractVersions.Project, id, "TEST-ONLY", []),
            new StudioGraphSnapshot(StudioContractVersions.Graph, id, "top", "TEST-ONLY", [], []),
            [], null, null, null, null, []);
        BindingMatrixSnapshot Matrix(string id) =>
            BindingMatrixSnapshot.Empty(id, BindingMatrixAvailability.NoArtifact, "TEST-ONLY");

        AcceptedWorkspaceState initial = AcceptedWorkspaceState.Initial;
        Check(initial.Session is null && initial.Bindings is null && initial.Path is null &&
            initial.Documents.Revision == 0 && !initial.IsStale, "empty startup");
        using var gate = new ProjectLoadGate();
        using var foreign = new ProjectLoadGate();
        var a = Fixture("a");
        var b = Fixture("b");
        var aBindings = Matrix("a");
        var bBindings = Matrix("b");
        var aDocs = initial.Documents.NewSnapshot("a").Open(WorkbenchView.Sources);
        var aTicket = gate.Begin();
        Check(initial.TryAccept(initial.Identity, gate, foreign.Begin(), CancellationToken.None,
            a, aBindings, aDocs) is null, "foreign gate rejected");
        Check(initial.TryAccept(initial.Identity, gate, aTicket, CancellationToken.None,
            a, bBindings, aDocs) is null, "wrong binding project rejected");
        Check(initial.TryAccept(initial.Identity, gate, aTicket, CancellationToken.None,
            a, aBindings, initial.Documents.NewSnapshot("b")) is null, "wrong documents project rejected");
        Check(initial.TryAccept(initial.Identity, gate, aTicket, CancellationToken.None,
            a, aBindings, aDocs.NewSnapshot("a")) is null, "skipped revision rejected");
        var accepted = initial.TryAccept(initial.Identity, gate, aTicket, CancellationToken.None,
            a, aBindings, aDocs)!;
        Check(accepted is not null && ReferenceEquals(accepted.Session, a) &&
            ReferenceEquals(accepted.Bindings, aBindings) && ReferenceEquals(accepted.Documents, aDocs) &&
            accepted.Path == a.ProjectPath && !accepted.IsStale, "coherent first commit");

        var updatedDocs = aDocs.Open(WorkbenchView.Hwir);
        var navigated = accepted.TryWithDocuments(accepted.Identity, aDocs, updatedDocs)!;
        Check(navigated is not null && ReferenceEquals(navigated.Bindings, aBindings) &&
            ReferenceEquals(navigated.Documents, updatedDocs), "navigation preserves bindings");
        Check(navigated.TryWithDocuments(accepted.Identity, aDocs, aDocs.Open(WorkbenchView.Rtl)) is null,
            "old document callback cannot replace newer tabs");
        var updatedBindings = Matrix("a");
        var rebound = navigated.TryWithBindings(accepted.Identity, updatedBindings)!;
        Check(rebound is not null && ReferenceEquals(rebound.Documents, updatedDocs) &&
            ReferenceEquals(rebound.Bindings, updatedBindings), "binding completion preserves newer tabs");
        Check(rebound.TryWithBindings(rebound.Identity, bBindings) is null, "wrong binding update rejected");
        var marked = rebound.TryWithStale(rebound.Identity, true)!;
        Check(marked.IsStale && ReferenceEquals(marked.Session, a) &&
            ReferenceEquals(marked.Bindings, updatedBindings) &&
            ReferenceEquals(marked.Documents, updatedDocs), "staleness retains accepted data");

        var bDocs = updatedDocs.NewSnapshot("b");
        var bTicket = gate.Begin();
        using var external = new CancellationTokenSource();
        external.Cancel();
        Check(marked.TryAccept(marked.Identity, gate, bTicket, external.Token, b, bBindings, bDocs) is null,
            "external cancellation before commit");
        Check(marked.TryAccept(marked.Identity, gate, aTicket, CancellationToken.None, b, bBindings, bDocs) is null,
            "superseded ticket rejected");
        Check(marked.TryAccept(initial.Identity, gate, bTicket, CancellationToken.None, b, bBindings, bDocs) is null,
            "obsolete accepted identity rejected");
        Check(marked.IsStale && ReferenceEquals(marked.Session, a) && ReferenceEquals(marked.Documents, updatedDocs),
            "refused replacement leaves last accepted state unchanged");
        var replacement = marked.TryAccept(marked.Identity, gate, bTicket, CancellationToken.None,
            b, bBindings, bDocs)!;
        gate.Cancel();
        Check(replacement is not null && ReferenceEquals(replacement.Session, b) &&
            ReferenceEquals(replacement.Bindings, bBindings) && replacement.Documents.Revision == 2 &&
            replacement.Path == b.ProjectPath && !replacement.IsStale, "late cancel cannot undo committed replacement");
        Check(replacement.TryWithBindings(marked.Identity, aBindings) is null &&
            replacement.TryWithStale(marked.Identity, true) is null &&
            replacement.TryWithDocuments(marked.Identity, updatedDocs, updatedDocs) is null,
            "old session callbacks rejected");

        var rootTicket = gate.Begin();
        var selectedRoot = b with { SelectedCSharpHlsRootId = "test-root" };
        Check(replacement.TryAccept(replacement.Identity, gate, rootTicket, CancellationToken.None,
            Fixture("b"), bBindings, bDocs, rootSelection: true) is null,
            "root switch cannot substitute a different manifest");
        var root = replacement.TryAccept(replacement.Identity, gate, rootTicket, CancellationToken.None,
            selectedRoot, bBindings, bDocs.Open(WorkbenchView.Hwir), rootSelection: true)!;
        Check(root is not null && ReferenceEquals(root.Session, selectedRoot) &&
            root.Documents.Revision == replacement.Documents.Revision &&
            root.Documents.Active == WorkbenchView.Hwir, "root commit preserves revision and selects view");
        Check(root.TryWithBindings(replacement.Identity, bBindings) is null,
            "same-revision former root callback rejected");
        gate.Dispose();
        Check(root.TryAccept(root.Identity, gate, rootTicket, CancellationToken.None,
            a, aBindings, root.Documents.NewSnapshot("a")) is null, "shutdown refuses commit");
        return checks;
    }
}
