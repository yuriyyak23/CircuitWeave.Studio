using CircuitWeave.Studio.ToolProviders.External;
using CircuitWeave.Studio.ToolProviders;
using CircuitWeave.Studio.Contracts;

internal static class SlangPersistentLiveSmoke
{
    public static async Task RunAsync(string executable, string sha)
    {
        if (!OperatingSystem.IsWindows()) return;
        var source = Directory.CreateTempSubdirectory("cw-slang-persistent-test-");
        var leaf = Path.Combine(source.FullName, "leaf.sv");
        var top = Path.Combine(source.FullName, "top.sv");
        await File.WriteAllTextAsync(leaf, "module leaf; endmodule\n//" + new string('a', 800) + "FOCUS" + new string('b', 500) + "\n");
        await File.WriteAllTextAsync(top, "module top; leaf u_leaf(); endmodule\n");
        try
        {
            try
            {
                await SlangLiveWorkspace.OpenAsync(executable, "0.3.1+2ad996f", sha, source.FullName,
                    ["leaf.sv", "top.sv"], "top", [], new Dictionary<string, string>(), false);
                throw new Exception("Unapproved session was accepted.");
            }
            catch (UnauthorizedAccessException) { }
            await using var live = await SlangLiveWorkspace.OpenAsync(executable, "0.3.1+2ad996f", sha,
                source.FullName, ["leaf.sv", "top.sv"], "top", [], new Dictionary<string, string>(), true);
            var definition = await live.QueryAsync("top.sv", 1, 14, false);
            if (definition.Locations.Count != 1 || definition.Locations[0].FileId != "leaf.sv")
                throw new Exception("Persistent definition failed.");
            var excerpt = await live.ReadExcerptAsync(definition.Locations[0]);
            if (excerpt.FileId != "leaf.sv" || excerpt.FocusLine != 1 ||
                !excerpt.Lines.Any(x => x.Text.Contains("module leaf", StringComparison.Ordinal)))
                throw new Exception("Definition did not navigate to the pinned source excerpt.");
            try { await live.ReadExcerptAsync(definition.Locations[0] with { FileId = "../outside.sv" }); throw new Exception("Outside excerpt accepted."); }
            catch (InvalidDataException) { }
            try { await live.ReadExcerptAsync(definition.Locations[0] with { SnapshotDigest = new string('0', 64) }); throw new Exception("Stale excerpt accepted."); }
            catch (InvalidDataException) { }
            try { await live.ReadExcerptAsync(definition.Locations[0] with { Column = 9999 }); throw new Exception("Invalid excerpt coordinate accepted."); }
            catch (InvalidDataException) { }
            var longLocation = definition.Locations[0] with { Line = 2, Column = 805 };
            var longExcerpt = await live.ReadExcerptAsync(longLocation);
            var longLine = longExcerpt.Lines.Single(x => x.Number == 2).Text;
            if (!longLine.Contains("FOCUS", StringComparison.Ordinal) || !longLine.StartsWith("…", StringComparison.Ordinal) || longLine.Length > 514)
                throw new Exception("Long source line does not include its selected position within bounds.");
            using var excerptCancelled = new CancellationTokenSource(); excerptCancelled.Cancel();
            try { await live.ReadExcerptAsync(definition.Locations[0], excerptCancelled.Token); throw new Exception("Cancelled excerpt accepted."); }
            catch (OperationCanceledException) { }
            Console.WriteLine("PASS pinned source excerpt and outside/stale/invalid-position refusal");
            var references = await live.QueryAsync("top.sv", 1, 14, true);
            if (!references.Locations.Any(x => x.FileId == "top.sv"))
                throw new Exception("Persistent references failed.");
            if (live.Completion.IsCompleted) throw new Exception("Session ended between requests.");
            var unrelated = Path.Combine(source.FullName, "unrelated.txt");
            await File.WriteAllTextAsync(unrelated, "not selected");
            await Task.Delay(300);
            if (live.Completion.IsCompleted) throw new Exception("Unrelated file invalidated the session.");
            File.Delete(unrelated);
            await File.AppendAllTextAsync(leaf, "// changed\n");
            var ended = await live.Completion.WaitAsync(TimeSpan.FromSeconds(10));
            if (ended.Status != ToolRunStatus.Cancelled || live.InvalidationReason?.StartsWith("STALE", StringComparison.Ordinal) != true)
                throw new Exception("Source change did not terminate the session: " + ended.Status);
            try { await live.ReadExcerptAsync(definition.Locations[0]); throw new Exception("Excerpt from invalidated snapshot accepted."); }
            catch (InvalidDataException) { }
            try { await live.QueryAsync("top.sv", 1, 14, false); throw new Exception("Stale source accepted."); }
            catch (InvalidDataException) { }
            Console.WriteLine("PASS real persistent slang-server: definition, references, automatic source invalidation and no consent");

            await using (var renamedSession = await SlangLiveWorkspace.OpenAsync(executable, "0.3.1+2ad996f", sha,
                source.FullName, ["leaf.sv", "top.sv"], "top", [], new Dictionary<string, string>(), true))
            {
                var renamed = Path.Combine(source.FullName, "renamed.sv");
                File.Move(leaf, renamed);
                try
                {
                    var closed = await renamedSession.Completion.WaitAsync(TimeSpan.FromSeconds(10));
                    if (closed.Status != ToolRunStatus.Cancelled || renamedSession.InvalidationReason is null)
                        throw new Exception("Renamed selected source did not close the session.");
                }
                finally { File.Move(renamed, leaf); }
            }

            await using (var rootRenameSession = await SlangLiveWorkspace.OpenAsync(executable, "0.3.1+2ad996f", sha,
                source.FullName, ["leaf.sv", "top.sv"], "top", [], new Dictionary<string, string>(), true))
            {
                var movedRoot = source.FullName + "-renamed";
                Directory.Move(source.FullName, movedRoot);
                try
                {
                    var closed = await rootRenameSession.Completion.WaitAsync(TimeSpan.FromSeconds(10));
                    if (closed.Status != ToolRunStatus.Cancelled || rootRenameSession.InvalidationReason is null)
                        throw new Exception("Renamed source root did not close the session.");
                    Console.WriteLine("PASS real confined session closes on source-root rename");
                }
                finally { Directory.Move(movedRoot, source.FullName); }
            }

            await using (var explicitlyStopped = await SlangLiveWorkspace.OpenAsync(executable, "0.3.1+2ad996f", sha,
                source.FullName, ["leaf.sv", "top.sv"], "top", [], new Dictionary<string, string>(), true))
            {
                await explicitlyStopped.DisposeAsync();
                var stopped = await explicitlyStopped.Completion.WaitAsync(TimeSpan.FromSeconds(10));
                if (stopped.Status != ToolRunStatus.Cancelled) throw new Exception("Explicit stop did not end the process.");
            }
            await File.WriteAllTextAsync(top, "module top; leaf u_leaf(); @@@ endmodule\n");
            await File.WriteAllTextAsync(leaf, "module leaf; @@@ endmodule\n");
            await using (var diagnosticSession = await SlangLiveWorkspace.OpenAsync(executable, "0.3.1+2ad996f", sha,
                source.FullName, ["leaf.sv", "top.sv"], "top", [], new Dictionary<string, string>(), true))
            {
                SlangNavigationResult? refreshed = null;
                for (var attempt = 0; attempt < 5; attempt++)
                {
                    refreshed = await diagnosticSession.QueryAsync("top.sv", 1, 1, false, refreshDiagnostics: true);
                    if (refreshed.Diagnostics.Count > 0) break;
                    await Task.Delay(300);
                }
                if (refreshed is null || !refreshed.Diagnostics.Any(x => x.Location?.FileId == "top.sv"))
                    throw new Exception("Diagnostic refresh did not observe the invalid source.");
                if (refreshed.Locations.Count != 0) throw new Exception("Diagnostic refresh returned navigation locations.");
                for (var attempt = 0; attempt < 5; attempt++)
                {
                    refreshed = await diagnosticSession.RefreshAllDiagnosticsAsync();
                    if (refreshed.Diagnostics.Any(x => x.Location?.FileId == "top.sv") &&
                        refreshed.Diagnostics.Any(x => x.Location?.FileId == "leaf.sv")) break;
                    await Task.Delay(300);
                }
                if (!refreshed.Diagnostics.Any(x => x.Location?.FileId == "top.sv") ||
                    !refreshed.Diagnostics.Any(x => x.Location?.FileId == "leaf.sv"))
                    throw new Exception("Refresh-all did not observe diagnostics in both selected files.");
                var previousSequence = refreshed.DiagnosticSequence;
                refreshed = await diagnosticSession.RefreshAllDiagnosticsAsync();
                if (previousSequence <= 0 || refreshed.DiagnosticSequence <= previousSequence)
                    throw new Exception("Persistent diagnostic observation sequence did not increase.");
                var diagnosticLocation = refreshed.Diagnostics.First(x => x.Location?.FileId == "leaf.sv").Location!;
                var diagnosticExcerpt = await diagnosticSession.ReadExcerptAsync(diagnosticLocation);
                if (diagnosticExcerpt.FileId != "leaf.sv" || diagnosticExcerpt.FocusLine != diagnosticLocation.Line ||
                    diagnosticExcerpt.FocusColumn != diagnosticLocation.Column)
                    throw new Exception("Diagnostic source position did not map to the current snapshot.");
                Console.WriteLine("PASS real confined refresh observes diagnostics in two selected files");
                using (var waitPush = new CancellationTokenSource(TimeSpan.FromSeconds(5)))
                {
                    var delivered = false;
                    await foreach (var pushed in diagnosticSession.ReadDiagnosticsAsync(waitPush.Token))
                    {
                        if (pushed.Sequence < refreshed.DiagnosticSequence ||
                            !pushed.Findings.Any(x => x.Location?.FileId == "top.sv")) continue;
                        delivered = true; break;
                    }
                    if (!delivered) throw new Exception("Observed diagnostic was not delivered through the bounded channel.");
                }

                Console.WriteLine("PASS real confined diagnostic refresh observed invalid source");
            }
            await using (var staleDelivery = await SlangLiveWorkspace.OpenAsync(executable, "0.3.1+2ad996f", sha,
                source.FullName, ["leaf.sv", "top.sv"], "top", [], new Dictionary<string, string>(), true))
            {
                await staleDelivery.QueryAsync("top.sv", 1, 1, false, refreshDiagnostics: true);
                await File.AppendAllTextAsync(top, "// invalidate queued observations\n");
                await staleDelivery.Completion.WaitAsync(TimeSpan.FromSeconds(10));
                var delivered = 0;
                await foreach (var ignored in staleDelivery.ReadDiagnosticsAsync()) delivered++;
                if (delivered != 0) throw new Exception("Queued stale diagnostics were delivered after session invalidation.");
                Console.WriteLine("PASS queued diagnostics suppressed after selected source changed");
            }
            await File.WriteAllTextAsync(top, "module top; leaf u_leaf(); endmodule\n");
            await File.WriteAllTextAsync(leaf, "module leaf; endmodule\n");
            using var stage = await SlangSourceStage.CreateAsync(source.FullName, ["leaf.sv", "top.sv"],
                "top", [], new Dictionary<string, string>());
            var action = new ApprovedToolAction("session", "studio.tools.language", [], TimeSpan.FromSeconds(5),
                1024 * 1024, duplex: true);
            var provider = new ApprovedToolProvider("slang-server", "0.3.1+2ad996f", sha,
                Path.GetDirectoryName(executable)!, executable, stage.Root, [action]);
            var bridge = new ApprovedToolBridge(new ApprovedToolRegistry([provider]), duplexRunner: new WindowsSlangAppContainerRunner());
            var request = stage.CreateAppContainerInputManifest().Bind(
                new StudioToolRequest(provider.Id, [], stage.Root, TimeSpan.FromSeconds(3)));
            bridge.ApprovalGate.ApproveOnce(request, action.Id, action.Permission);
            await using var shortSession = await SlangPersistentSession.OpenAsync(bridge.Executor, stage, request,
                provider.VersionPin, sha, new string('a', 64));
            var expired = await shortSession.Completion.WaitAsync(TimeSpan.FromSeconds(10));
            if (expired.Status != ToolRunStatus.TimedOut) throw new Exception("Session deadline returned " + expired.Status);
            Console.WriteLine("PASS explicit session stop and real confined session deadline");
        }
        finally { File.Delete(leaf); File.Delete(top); source.Delete(); }
    }
}
