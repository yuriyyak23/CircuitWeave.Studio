using System.Diagnostics;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.RtlSource.External;
using CircuitWeave.Studio.ToolProviders;
using CircuitWeave.Studio.ToolProviders.External;

/// <summary>
/// Explicit local integration probe for trusted test fixtures. This runner is intentionally
/// test-only and does not provide the confinement required for production workspace input.
/// </summary>
internal static class SlangLiveSmoke
{
    public static async Task RunAsync(string executable, string expectedSha256, bool confined)
    {
        var source = Directory.CreateTempSubdirectory("cw-live-lsp-source-");
        var leaf = Path.Combine(source.FullName, "leaf.sv");
        var top = Path.Combine(source.FullName, "top.sv");
        await File.WriteAllTextAsync(leaf, "module leaf; logic [`WIDTH-1:0] value; endmodule\n");
        await File.WriteAllTextAsync(top, "module top; leaf u_leaf(); endmodule\n");
        try
        {
            using var stage = await SlangSourceStage.CreateAsync(source.FullName,
                ["leaf.sv", "top.sv"], "top", [], new Dictionary<string, string> { ["WIDTH"] = "8" });
            var action = new ApprovedToolAction("definition", "studio.tools.language", [],
                TimeSpan.FromSeconds(20), duplex: true);
            var provider = new ApprovedToolProvider("slang-server", "0.3.1+2ad996f", expectedSha256,
                Path.GetDirectoryName(executable)!, executable, stage.Root, [action]);
            IConfinedDuplexToolRunner runner = confined && OperatingSystem.IsWindows()
                ? new WindowsSlangAppContainerRunner() : new TestOnlyProcessRunner();
            var bridge = new ApprovedToolBridge(new ApprovedToolRegistry([provider]), duplexRunner: runner);
            var request = stage.CreateAppContainerInputManifest().Bind(
                new StudioToolRequest("slang-server", [], stage.Root, TimeSpan.FromSeconds(20)));
            var origin = new HdlExternalLocation("top.sv", 1, 14, null,
                stage.Workspace.Source.SnapshotDigest) { DocumentVersion = 1 };
            var session = new SlangDefinitionSession(bridge.Executor, stage,
                "0.3.1+2ad996f", expectedSha256, new string('a', 64));
            bridge.ApprovalGate.ApproveOnce(request, "definition", "studio.tools.language");
            var result = await session.FindAsync(request, origin);
            if (result.Receipt.Status != ToolRunStatus.CompletedUnqualified ||
                result.Locations.Count != 1 || result.Locations[0].FileId != "leaf.sv" ||
                result.Locations[0].Line != 1 || result.Locations[0].Column != 8)
                throw new Exception($"Real slang definition failed: {result.Receipt.Status}, " +
                    $"{result.Receipt.Diagnostic}, locations={result.Locations.Count}");
            Console.WriteLine("PASS real slang-server two-file definition through approved bridge " +
                (confined ? "(AppContainer runner; verification NOT RUN)" :
                    "(test-only unconfined runner; verification NOT RUN)"));
            await File.WriteAllTextAsync(top, "module top; leaf u_leaf(); assign broken = ; endmodule\n");
            using var invalidStage = await SlangSourceStage.CreateAsync(source.FullName,
                ["leaf.sv", "top.sv"], "top", [], new Dictionary<string, string> { ["WIDTH"] = "8" });
            var invalidProvider = new ApprovedToolProvider("slang-server", "0.3.1+2ad996f", expectedSha256,
                Path.GetDirectoryName(executable)!, executable, invalidStage.Root, [action]);
            var invalidBridge = new ApprovedToolBridge(new ApprovedToolRegistry([invalidProvider]), duplexRunner: runner);
            var invalidRequest = invalidStage.CreateAppContainerInputManifest().Bind(
                new StudioToolRequest("slang-server", [], invalidStage.Root, TimeSpan.FromSeconds(20)));
            var invalidOrigin = new HdlExternalLocation("top.sv", 1, 14, null,
                invalidStage.Workspace.Source.SnapshotDigest) { DocumentVersion = 1 };
            var invalidSession = new SlangDefinitionSession(invalidBridge.Executor, invalidStage,
                "0.3.1+2ad996f", expectedSha256, new string('a', 64));
            invalidBridge.ApprovalGate.ApproveOnce(invalidRequest, "definition", "studio.tools.language");
            var observed = await invalidSession.NavigateAsync(invalidRequest, invalidOrigin, findReferences: false);
            if (observed.Receipt.Status != ToolRunStatus.CompletedUnqualified ||
                !observed.Diagnostics.Any(d => d.Severity == "Error" &&
                    d.Location?.FileId == "top.sv" && !d.DocumentVersionConfirmed))
                throw new Exception($"Real slang diagnostic not observed: {observed.Receipt.Status}, " +
                    $"{observed.Receipt.Diagnostic}, diagnostics={observed.Diagnostics.Count}");
            Console.WriteLine("PASS real slang-server versionless syntax diagnostic observed for staged source");
            var leafOrigin = new HdlExternalLocation("leaf.sv", 1, 8, null,
                invalidStage.Workspace.Source.SnapshotDigest) { DocumentVersion = 1 };
            invalidBridge.ApprovalGate.ApproveOnce(invalidRequest, "definition", "studio.tools.language");
            var references = await invalidSession.NavigateAsync(invalidRequest, leafOrigin, findReferences: true);
            if (references.Receipt.Status != ToolRunStatus.CompletedUnqualified ||
                !references.Locations.Any(location => location.FileId == "top.sv"))
                throw new Exception($"Real slang reference not found: {references.Receipt.Status}, " +
                    $"{references.Receipt.Diagnostic}, locations={references.Locations.Count}");
            Console.WriteLine("PASS real slang-server cross-file references through approved bridge");
        }
        finally
        {
            File.Delete(leaf);
            File.Delete(top);
            source.Delete();
        }
    }

    private sealed class TestOnlyProcessRunner : IConfinedDuplexToolRunner
    {
        public async Task RunAsync(ToolLaunchSpec launch, Func<Stream, Stream, CancellationToken, Task> session,
            CancellationToken cancellationToken)
        {
            var start = new ProcessStartInfo
            {
                FileName = launch.ExecutablePath,
                WorkingDirectory = launch.WorkingDirectory,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            start.Environment.Clear();
            foreach (var name in new[] { "SystemRoot", "WINDIR", "TEMP", "TMP" })
            {
                if (Environment.GetEnvironmentVariable(name) is { } value)
                    start.Environment[name] = value;
            }
            start.Environment["HOME"] = launch.WorkingDirectory;
            start.Environment["USERPROFILE"] = launch.WorkingDirectory;
            start.Environment["APPDATA"] = launch.WorkingDirectory;
            start.Environment["LOCALAPPDATA"] = launch.WorkingDirectory;
            foreach (var argument in launch.Arguments) start.ArgumentList.Add(argument);
            using var process = Process.Start(start) ?? throw new IOException("Could not start slang-server");
            using var errorStop = new CancellationTokenSource();
            var errors = DrainErrorsAsync(process.StandardError.BaseStream, errorStop.Token);
            try
            {
                await session(process.StandardOutput.BaseStream, process.StandardInput.BaseStream, cancellationToken);
                if (errors.IsCompleted) await errors;
            }
            finally
            {
                if (!process.HasExited) process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(2));
                errorStop.Cancel();
                try { await errors; }
                catch (OperationCanceledException) when (errorStop.IsCancellationRequested) { }
            }
        }

        private static async Task DrainErrorsAsync(Stream stream, CancellationToken token)
        {
            var buffer = new byte[4096];
            var total = 0;
            while (true)
            {
                var count = await stream.ReadAsync(buffer, token);
                if (count == 0) return;
                total += count;
                if (total > 1024 * 1024) throw new InvalidDataException("Server stderr limit exceeded.");
            }
        }
    }
}
