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
        // A failed B must leave the *latest* A value (including changes made
        // during preparation) intact, not roll back to the starting render.
        var candidateTicket = gate.Begin();
        var failedB = rebound.TryRetainAfterUnprepared(accepted.Identity, gate, candidateTicket,
            WorkspaceLoadResult.Refused("TEST-ONLY B refused", b.ProjectPath));
        Check(ReferenceEquals(failedB, rebound) && !rebound.IsStale &&
            ReferenceEquals(rebound.Documents, updatedDocs) && ReferenceEquals(rebound.Bindings, updatedBindings),
            "unrelated refusal keeps current accepted session, tabs, matrix and freshness");
        Check(ReferenceEquals(rebound.TryRetainAfterUnprepared(accepted.Identity, gate, candidateTicket,
            WorkspaceLoadResult.Cancelled()), rebound), "external cancel leaves latest A unchanged");
        Check(ReferenceEquals(rebound.TryRetainAfterUnprepared(accepted.Identity, gate, candidateTicket,
            WorkspaceLoadResult.Refused("TEST-ONLY receipt or solution refusal")), rebound),
            "non-publication refusal does not establish stale");
        var samePathRefused = rebound.TryRetainAfterUnprepared(rebound.Identity, gate, candidateTicket,
            WorkspaceLoadResult.Refused("TEST-ONLY revalidation failed", Path.GetFullPath(a.ProjectPath)));
        Check(samePathRefused is { IsStale: true } && ReferenceEquals(samePathRefused.Session, a) &&
            ReferenceEquals(samePathRefused.Bindings, updatedBindings) &&
            ReferenceEquals(samePathRefused.Documents, updatedDocs), "current-path revalidation failure retains A as stale");
        Check(ReferenceEquals(samePathRefused!.TryRetainAfterUnprepared(rebound.Identity, gate, candidateTicket,
            WorkspaceLoadResult.Cancelled()), samePathRefused),
            "cancellation cannot restore freshness after revalidation refusal");

        // Explicit Cancel Load is not supersession.
        var explicitCancel = gate.Begin();
        gate.RequestCancellation();
        Check(gate.Owns(explicitCancel) && !gate.IsCurrent(explicitCancel),
            "explicit cancel keeps observation ownership, revokes commit");
        Check(ReferenceEquals(rebound.TryRetainAfterUnprepared(rebound.Identity, gate, explicitCancel,
            WorkspaceLoadResult.Cancelled()), rebound), "explicit unrelated cancel retains latest A");
        Check(rebound.TryAccept(rebound.Identity, gate, explicitCancel, explicitCancel.Token,
            b, bBindings, updatedDocs.NewSnapshot("b")) is null, "cancelled ticket cannot commit");
        Check(rebound.TryRetainAfterUnprepared(rebound.Identity, gate, explicitCancel,
            WorkspaceLoadResult.Refused("TEST-ONLY not classified at delivery", a.ProjectPath)) is null,
            "cancelled ticket accepts only classified cancellation");
        candidateTicket = gate.Begin();
        Check(!gate.Owns(explicitCancel) &&
            rebound.TryRetainAfterUnprepared(rebound.Identity, gate, explicitCancel,
                WorkspaceLoadResult.Cancelled()) is null, "supersession retires even cancelled observation ownership");

        // Actual watcher routing, not a simulated freshness restore. The
        // previous watch remains scoped to A while B is pending. Deliver a
        // queued A mutation before B's refusal/cancel, then reject B's ticket.
        var current = rebound;
        string manifest = Path.GetFullPath(a.ProjectPath);
        var watch = new ManifestWatchIdentity(a, a.Project.ProjectId, rebound.Documents.Revision, manifest);
        var queue = new Queue<Action>();
        long watchGeneration = 3;
        bool watchEnabled = true;
        ManifestWatchContext CurrentWatch() => new(watchEnabled, watchEnabled ? watch : null,
            watchGeneration, current.Session, current.Session?.Project.ProjectId,
            current.Documents.Revision, current.Path);
        ManifestWatchSignalRouter.Dispatch(queue.Enqueue, CurrentWatch, (outcome, _) =>
        {
            if (outcome.MarkStale) current = current.TryMarkStale(current.Identity)!;
            gate.Cancel(); // same conservative supersession as StudioRoot
            if (outcome.StopMonitoring) watchEnabled = false;
        }, watch, watchGeneration, fault: false);
        Check(queue.Count == 1 && watchEnabled && !current.IsStale, "pending B leaves A watch enabled");
        queue.Dequeue()();
        Check(!watchEnabled && current.IsStale && ReferenceEquals(current.Session, a) &&
            current.TryRetainAfterUnprepared(rebound.Identity, gate, candidateTicket,
                WorkspaceLoadResult.Cancelled()) is null,
            "watcher mutation invalidates A and obsolete B cancellation cannot clear stale");
        var marked = current;
        Check(marked.IsStale && ReferenceEquals(marked.Session, a) &&
            ReferenceEquals(marked.Bindings, updatedBindings) &&
            ReferenceEquals(marked.Documents, updatedDocs), "staleness retains accepted data");

        var bDocs = updatedDocs.NewSnapshot("b");
        var obsoleteB = gate.Begin();
        var bTicket = gate.Begin();
        Check(marked.TryRetainAfterUnprepared(marked.Identity, gate, obsoleteB,
            WorkspaceLoadResult.Refused("TEST-ONLY obsolete B", a.ProjectPath)) is null,
            "superseded failure cannot alter current state");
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
            replacement.TryMarkStale(marked.Identity) is null &&
            replacement.TryWithDocuments(marked.Identity, updatedDocs, updatedDocs) is null,
            "old session callbacks rejected");

        var recoveryTicket = gate.Begin();
        Check(replacement.TryRetainAfterUnprepared(marked.Identity, gate, recoveryTicket,
            WorkspaceLoadResult.Refused("TEST-ONLY late failure", a.ProjectPath)) is null,
            "old accepted identity cannot mark replacement stale");
        Check(replacement.TryRetainAfterUnprepared(replacement.Identity, gate, recoveryTicket,
            WorkspaceLoadResult.Ready(new(b, bBindings, null, false, false))) is null,
            "prepared success is not a failure transition");
        // Even with the same revision, a root replacement rejects a queued
        // watcher callback scoped to the former accepted object.
        var oldRootWatch = new ManifestWatchIdentity(b, b.Project.ProjectId,
            replacement.Documents.Revision, Path.GetFullPath(b.ProjectPath));
        bool oldRootDelivered = false;
        var rootCurrent = replacement;
        ManifestWatchSignalRouter.Dispatch(queue.Enqueue, () => new(true, oldRootWatch, 9,
            rootCurrent.Session, rootCurrent.Session?.Project.ProjectId,
            rootCurrent.Documents.Revision, rootCurrent.Path),
            (_, _) => oldRootDelivered = true, oldRootWatch, 9, fault: false);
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
        rootCurrent = root;
        queue.Dequeue()();
        Check(!oldRootDelivered && root.TryWithBindings(replacement.Identity, bBindings) is null &&
            root.TryMarkStale(replacement.Identity) is null,
            "same-revision former root callbacks including watcher rejected");
        gate.Dispose();
        Check(root.TryAccept(root.Identity, gate, rootTicket, CancellationToken.None,
            a, aBindings, root.Documents.NewSnapshot("a")) is null, "shutdown refuses commit");

        using (var cancellationFailureGate = new ProjectLoadGate())
        {
            OperationTicket ticket = cancellationFailureGate.Begin();
            bool callbackObservedRevocation = false;
            using var throwingCallback = ticket.Token.Register(() =>
            {
                callbackObservedRevocation = !cancellationFailureGate.IsCurrent(ticket);
                throw new InvalidOperationException("TEST-ONLY cancellation callback failure");
            });
            cancellationFailureGate.Cancel();
            Check(callbackObservedRevocation && !cancellationFailureGate.Owns(ticket) &&
                cancellationFailureGate.LastCancellationCallbackFailure is { Scope: "supersede", Epoch: var failedEpoch,
                    Error: AggregateException } && failedEpoch == ticket.Epoch,
                "throwing cancel callback cannot preserve commit ownership and records the revoked epoch/scope");
        }

        using (var reentrantGate = new ProjectLoadGate())
        {
            OperationTicket firstTicket = reentrantGate.Begin();
            OperationTicket reentrantTicket = default;
            int callbackCalls = 0;
            using var reentrantCallback = firstTicket.Token.Register(() =>
            {
                callbackCalls++;
                reentrantTicket = reentrantGate.Begin();
                throw new InvalidOperationException("TEST-ONLY reentrant cancellation callback failure");
            });
            OperationTicket outerTicket = reentrantGate.Begin();
            Check(callbackCalls == 1 && reentrantGate.Owns(reentrantTicket) &&
                !reentrantGate.Owns(outerTicket) &&
                reentrantGate.LastCancellationCallbackFailure is { Scope: "superseded-by-begin", Error: AggregateException },
                "reentrant Begin wins synchronously and old callback failure records its scope");
            OperationTicket afterFailure = reentrantGate.Begin();
            Check(reentrantGate.IsCurrent(afterFailure), "gate accepts a later request after callback failure");
        }
        // Retiring a source must not dispose it while its own synchronous
        // cancellation callbacks are still on the stack. Exercise explicit
        // cancellation and supersession separately; the latest ticket wins.
        foreach (bool supersede in new[] { false, true })
        foreach (bool disposeInCallback in new[] { false, true })
        using (var retirementGate = new ProjectLoadGate())
        {
            OperationTicket retiring = retirementGate.Begin();
            OperationTicket nested = default;
            bool handleAvailableInside = false;
            bool remainingCallbackRan = false;
            using var remaining = retiring.Token.Register(() =>
            {
                remainingCallbackRan = retiring.Token.WaitHandle.WaitOne(0);
            });
            using var nestedAction = retiring.Token.Register(() =>
            {
                if (disposeInCallback) retirementGate.Dispose();
                else nested = retirementGate.Begin();
                handleAvailableInside = retiring.Token.WaitHandle.WaitOne(0);
            });
            if (supersede) retirementGate.Cancel();
            else retirementGate.RequestCancellation();
            Check(handleAvailableInside && remainingCallbackRan &&
                retirementGate.LastCancellationCallbackFailure is null,
                "retired cancellation source remains available until all callbacks return");
            Check(!retirementGate.Owns(retiring) &&
                (disposeInCallback || retirementGate.IsCurrent(nested)),
                "reentrant retirement never restores revoked ticket ownership");
            bool retiredHandleDisposed = false;
            try { _ = retiring.Token.WaitHandle; }
            catch (ObjectDisposedException) { retiredHandleDisposed = true; }
            Check(retiredHandleDisposed, "retired source disposed after outer cancellation returns");
        }

        using (var retainedGate = new ProjectLoadGate())
        {
            OperationTicket retained = retainedGate.Begin();
            retainedGate.RequestCancellation();
            Check(retainedGate.Owns(retained) && !retainedGate.IsCurrent(retained) &&
                retained.Token.WaitHandle.WaitOne(0),
                "ordinary explicit cancellation retains source and terminal observation ownership");
            OperationTicket retainedReplacementTicket = retainedGate.Begin();
            bool replacedHandleDisposed = false;
            try { _ = retained.Token.WaitHandle; }
            catch (ObjectDisposedException) { replacedHandleDisposed = true; }
            Check(replacedHandleDisposed && retainedGate.IsCurrent(retainedReplacementTicket),
                "replacement retires previously cancelled source without affecting new ticket");
        }
        return checks;
    }
}
