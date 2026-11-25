using System.Text;
using System.Text.Json;
using CircuitWeave.Studio.RtlSource.External;
using CircuitWeave.Studio.RtlSource.External.Lsp;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.ToolProviders;
using CircuitWeave.Studio.ToolProviders.External;
using System.Security.Cryptography;
using System.Runtime.InteropServices;

internal static class Program
{
    private const string Digest = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    private const string ToolDigest = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
    private static readonly string Top = "`include \"defs.svh\"\n" +
        "module top;\n" +
        "  for (genvar i=0; i<`W; i++) begin : g\n" +
        "    leaf u_leaf();\n" +
        "  end\n" +
        "  broken_token\n" +
        "endmodule\n";

    private static async Task Main(string[] args)
    {
#if !DEBUG
        if (typeof(WindowsSlangAppContainerRunner).GetMethod("RunBoundaryProbeAsync",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic) is not null)
            throw new InvalidDataException("Release ToolProviders assembly unexpectedly contains the boundary-probe bypass.");
        Console.WriteLine("PASS Release ToolProviders assembly omits the Debug-only boundary-probe seam");
#endif
        if (args.Length == 4 && args[0] == "--job-memory-crash-worker" && OperatingSystem.IsWindows())
        {
            await JobMemoryLimitAppContainerSmoke.RunCrashWorkerAsync(args[1], args[2], args[3]);
            return;
        }
        if (args.Length == 4 && args[0] == "--job-memory-partial-crash-worker" && OperatingSystem.IsWindows())
        {
            await JobMemoryLimitAppContainerSmoke.RunPartialStageCrashWorkerAsync(args[1], args[2], args[3]);
            return;
        }
        await Run("exact multifile snapshot with macros and generate", Snapshot);
        await Run("LSP definitions, references, invalid-token diagnostic", Navigation);
        await Run("versionless diagnostics invalidate prior findings without blocking navigation", VersionlessDiagnostics);
        await Run("persistent idle push and query share one bounded reader", PersistentIdlePush);
        await Run("out-of-order diagnostic observations are refused", DiagnosticOrder);
        await Run("saved snapshot notifications follow server capabilities and host opt-in", SavedSnapshotCapabilities);
        await Run("initialization drains server frames between staged documents", InitializationBarriers);
        await Run("initialization notification burst remains bounded", InitializationNotificationBudget);
        await Run("opt-in versionless diagnostic stays marked unversioned", VersionlessCandidate);
        await Run("approved duplex bridge to pinned multi-file definition", DuplexDefinition);
        await Run("source hardlinks are materialized as independent stage bytes", SourceHardLinkMaterialization);
        await Run("project configuration is excluded from generated multifile stage", ProjectConfigurationIsolation);
        await Run("remote URI refusal", RemoteUri);
        await Run("stale source bytes and version refusal", Stale);
        await Run("mismatched compilation context refusal", ChangedContext);
        await Run("source mutation during LSP response refused", StaleDuringResponse);
        await Run("oversized LSP message refusal", HugeMessage);
        await Run("LSP stream timeout and poisoning", TimeoutRefusal);
        await Run("server workspace command refusal", ServerRequestRefusal);
        await Run("LSP initialization encoding mismatch refused", EncodingMismatch);
        await Run("malformed response poisons stream", MalformedResponse);
        await Run("separate bounded Verible import", Verible);
        await Run("invalid wire UTF8 and framing refused", InvalidWireBytes);
        await Run("mismatched LSP diagnostic ruleset refused", RulesetRefusal);
        await Run("invalid definition end range refused", BadDefinitionRange);
        await Run("out-of-target LocationLink selection refused", BadLocationLink);
        await Run("bounded and portable filelist rejection", PathAndSizeRejection);
        await Run("picker selection stays inside root and retains order", SelectedHdlPathsSmoke.RunAsync);
        await Run("private AppContainer stage enforces raw entry cap and rejects case-only aliases", PrivateStageInputTreeSmoke.RunAsync);
        Console.WriteLine("EXT01 SCRIPTED CONTRACT TESTS PASSED (real EDA NOT RUN)");
        if (args.Length == 3 && args[0] == "--slang-live")
            await SlangLiveSmoke.RunAsync(args[1], args[2], confined: false);
        else if (args.Length == 3 && args[0] == "--slang-container")
        {
            await SlangLiveSmoke.RunAsync(args[1], args[2], confined: true);
            await SlangPersistentLiveSmoke.RunAsync(args[1], args[2]);
        }
        else if (args.Length == 4 && args[0] == "--pulp-common-cells")
            await PulpCommonCellsSmoke.RunAsync(args[1], args[2], args[3]);
        else if (args.Length == 4 && args[0] == "--pulp-common-cells-many")
            await PulpManyFilesSmoke.RunAsync(args[1], args[2], args[3]);
        else if (args.Length == 3 && args[0] == "--sandbox-probe")
            await SlangUriProbe.VerifyBlockedAsync(args[1], args[2]);
        else if (args.Length == 3 && args[0] == "--formatter-sandbox-probe")
            await FormatterSandboxSmoke.RunAsync(args[1], args[2]);
        else if (args.Length == 3 && args[0] == "--lint-sandbox-probe")
            await LintSandboxSmoke.RunAsync(args[1], args[2]);
        else if (args.Length == 3 && args[0] == "--slang-version-sandbox-probe")
            await SlangVersionSandboxSmoke.RunAsync(args[1], args[2]);
        else if (args.Length == 3 && args[0] == "--slang-pinned-version")
            await SlangPinnedVersionSmoke.RunAsync(args[1], args[2]);
        else if (args.Length == 2 && args[0] == "--appcontainer-file-acl-probe")
            await AppContainerFileAclDifferentialSmoke.RunAsync(args[1]);
        else if (args.Length == 3 && args[0] == "--slang-include")
            await SlangIncludeLiveSmoke.RunAsync(args[1], args[2]);
        else if (args.Length == 3 && args[0] == "--slang-outside-probe" && OperatingSystem.IsWindows())
            await SlangOutsideReadProbe.RunAsync(args[1], args[2]);
        else if (args.Length == 3 && args[0] == "--slang-uri-probe")
            await SlangUriProbe.RunAsync(args[1], args[2]);
        else if (args.Length == 3 && args[0] == "--slang-blocked")
            await SlangUriProbe.VerifyBlockedAsync(args[1], args[2]);
        else if (args.Length == 1 && args[0] == "--restricted-token-probe")
            RestrictedTokenProbe.Run();
        else if (args.Length == 3 && args[0] == "--restricted-token-process-probe")
            RestrictedTokenProbe.Run(args[1], args[2]);
        else if (args.Length == 3 && args[0] == "--restricted-token-code-probe")
            RestrictedTokenProbe.Run(args[1], args[2], true);
        else if (args.Length == 3 && args[0] == "--restricted-token-control-probe")
            RestrictedTokenProbe.Run(args[1], args[2], true, true);
        else if (args.Length == 3 && args[0] == "--restricted-token-privileges-probe")
            RestrictedTokenProbe.Run(args[1], args[2], true, false, true);
        else if (args.Length == 3 && args[0] == "--restricted-token-interactive-probe")
            RestrictedTokenProbe.Run(args[1], args[2], true, false, false, true);
        else if (args.Length == 3 && args[0] == "--restricted-token-users-probe")
            RestrictedTokenProbe.Run(args[1], args[2], true, false, false, true, true);
        else if (args.Length == 3 && args[0] == "--restricted-token-system-control")
            RestrictedTokenProbe.Run(args[1], args[2], true, false, false, false, false, true);
        else if (args.Length == 2 && args[0] == "--handle-list-appcontainer")
            await HandleListAppContainerSmoke.RunAsync(args[1]);
        else if (args.Length == 2 && args[0] == "--job-memory-appcontainer" && OperatingSystem.IsWindows())
            await JobMemoryLimitAppContainerSmoke.RunAsync(args[1]);
        else if (args.Length == 2 && args[0] == "--lpac-file-probe" && OperatingSystem.IsWindows())
            await LpacFileBoundaryProbe.RunAsync(args[1]);
        else if (args.Length == 2 && args[0] == "--bfs-sandbox-probe" && OperatingSystem.IsWindows())
            await BfsSandboxFileBoundaryProbe.RunAsync(args[1]);
        else if (args.Length == 2 && args[0] == "--stage-mutation-appcontainer" && OperatingSystem.IsWindows())
            await StageMutationAppContainerProbe.RunAsync(args[1]);
        else if (args.Length == 3 && args[0] == "--slang-large")
            await SlangLargeLiveSmoke.RunAsync(args[1], args[2], 8);
        else if (args.Length == 3 && args[0] == "--slang-medium")
            await SlangLargeLiveSmoke.RunAsync(args[1], args[2], 4);
        else if (args.Length == 4 && args[0] == "--verible-format")
            await VeribleFormatSmoke.RunAsync(args[1], args[2], args[3]);
        else if (args.Length != 0)
            await VeribleLiveSmoke.RunAsync(args);
    }

    private static async Task Run(string name, Func<Task> test)
    {
        await test();
        Console.WriteLine("PASS " + name);
    }

    private static Task DiagnosticOrder()
    {
        var order = new SlangDiagnosticOrder();
        if (order.TryAccept(0) || order.TryAccept(-1) || !order.TryAccept(2) ||
            order.TryAccept(1) || order.TryAccept(2) || !order.TryAccept(3))
            throw new Exception("Diagnostic ordering did not refuse an older or duplicate observation.");
        if (!new SlangDiagnosticOrder().TryAccept(1))
            throw new Exception("A new session did not reset diagnostic ordering.");
        return Task.CompletedTask;
    }

    private static PinnedHdlWorkspace Workspace() => PinnedHdlWorkspace.Create(
        Path.GetFullPath(Path.Combine(Path.GetTempPath(), "ext01-approved-isolated-root")),
        Digest, "top",
        [
            new HdlPinnedText("rtl/defs.svh", "`define W 2\n", 1),
            new HdlPinnedText("rtl/leaf.sv", "module leaf #(parameter N=2) (); endmodule\n", 2),
            new HdlPinnedText("rtl/top.sv", Top, 3)
        ],
        ["rtl"],
        new Dictionary<string, string> { ["SYNTH"] = "1" });

    private static HdlExternalLocation Origin(PinnedHdlWorkspace w, int version = 3) =>
        new("rtl/top.sv", 4, 6, null, w.Source.SnapshotDigest) { DocumentVersion = version };

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    private static async Task Reject<T>(Func<Task> action) where T : Exception
    {
        try { await action(); }
        catch (T) { return; }
        throw new Exception("Expected rejection: " + typeof(T).Name);
    }

    private static Task Snapshot()
    {
        var w = Workspace();
        var second = Workspace();
        Check(w.Source.SnapshotDigest == second.Source.SnapshotDigest, "Non-deterministic digest");
        Check(w.ExactFileList.Contains("-DSYNTH=1\n", StringComparison.Ordinal), "Missing define");
        Check(w.ExactFileList.Contains("-Irtl\n", StringComparison.Ordinal), "Missing include");
        Check(w.ExactFileList.Contains("--top top\n", StringComparison.Ordinal), "Missing top");
        Check(w.Source.SourceFiles.Count == 3 && w.Files[0].RelativePath == "rtl/defs.svh",
            "Source file ordering lost");
        Check(w.ServerConfigurationJson.Contains("\"build\":\"ext01.f\"", StringComparison.Ordinal),
            "Missing controlled filelist configuration");
        using var config = JsonDocument.Parse(w.ServerConfigurationJson);
        Check(config.RootElement.GetProperty("index")[0].GetProperty("dirs")[0].GetString() == ".",
            "The sealed source root must be indexed for cross-file navigation");
        var changed = PinnedHdlWorkspace.Create(
            Path.GetFullPath(Path.Combine(Path.GetTempPath(), "ext01-approved-isolated-root")),
            Digest, "other", [new HdlPinnedText("a.sv", "module a; endmodule\n", 1)],
            [], new Dictionary<string, string>());
        Check(w.Source.SnapshotDigest != changed.Source.SnapshotDigest, "Context digest collision");
        var root = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "ext01-approved-isolated-root"));
        var many = Enumerable.Range(0, PinnedHdlWorkspace.MaximumFiles)
            .Select(i => new HdlPinnedText($"unit{i}.sv", "module m; endmodule\n", 1)).ToArray();
        Check(PinnedHdlWorkspace.Create(root, Digest, "top", many, [], new Dictionary<string, string>()).Files.Count == 128,
            "128-file selection should be accepted");
        try
        {
            _ = PinnedHdlWorkspace.Create(root, Digest, "top", many.Append(new HdlPinnedText("overflow.sv", "", 1)), [], new Dictionary<string, string>());
            throw new Exception("File-count limit was not enforced");
        }
        catch (ArgumentException) { }
        try
        {
            PinnedHdlWorkspace.Create("/tmp/root", Digest, "top",
                [new HdlPinnedText("../evil.sv", "x", 1)], [], new Dictionary<string, string>());
            throw new Exception("Traversal accepted");
        }
        catch (ArgumentException) { }
        try
        {
            PinnedHdlWorkspace.Create(Path.GetFullPath(Path.Combine(Path.GetTempPath(), "ext01-root")),
                Digest, "top", [new HdlPinnedText("CON.sv", "module x; endmodule", 1)],
                [], new Dictionary<string, string>());
            throw new Exception("Windows device alias accepted");
        }
        catch (ArgumentException) { }
        return Task.CompletedTask;
    }

    private static object Response(int id, object result) => new { jsonrpc = "2.0", id, result };

    private static byte[] Frames(params object[] messages)
    {
        using var stream = new MemoryStream();
        foreach (var message in messages)
        {
            var body = JsonSerializer.SerializeToUtf8Bytes(message);
            var header = Encoding.ASCII.GetBytes("Content-Length: " + body.Length + "\r\n\r\n");
            stream.Write(header);
            stream.Write(body);
        }
        return stream.ToArray();
    }

    private static (SlangLspClient Client, MemoryStream Writer, Probe Probe) Client(
        PinnedHdlWorkspace w, Stream replies, TimeSpan? timeout = null,
        bool acceptVersionlessDiagnostics = false)
    {
        var probe = new Probe(w);
        var outgoing = new MemoryStream();
        var wire = new BoundedLspWire(replies, outgoing, timeout ?? TimeSpan.FromSeconds(2));
        return (new SlangLspClient(w, probe, wire, "scripted-pinned", ToolDigest, Digest,
            acceptVersionlessDiagnostics: acceptVersionlessDiagnostics), outgoing, probe);
    }

    private static Task Navigation() => NavigationCore();

    private static async Task SavedSnapshotCapabilities()
    {
        var workspace = Workspace();
        foreach (var (capabilities, announce, expectedSaves, expectText) in new (object, bool, int, bool)[]
        {
            (new { }, true, 0, false),
            (new { textDocumentSync = new { save = false } }, true, 0, false),
            (new { textDocumentSync = new { save = true } }, true, workspace.Files.Count, false),
            (new { textDocumentSync = new { save = new { includeText = true } } }, true, workspace.Files.Count, true),
            (new { textDocumentSync = new { save = new { includeText = true } } }, false, 0, false)
        })
        {
            using var replies = new MemoryStream(Frames(Response(1, new { capabilities })));
            using var outgoing = new MemoryStream();
            var wire = new BoundedLspWire(replies, outgoing, TimeSpan.FromSeconds(2));
            var client = new SlangLspClient(workspace, new Probe(workspace), wire, "scripted-pinned",
                ToolDigest, Digest, announceSavedSnapshot: announce);
            await client.InitializePersistentAsync(CancellationToken.None);
            using var captured = new MemoryStream(outgoing.ToArray());
            var reader = new BoundedLspWire(captured, Stream.Null, TimeSpan.FromSeconds(2));
            var saves = 0;
            while (captured.Position < captured.Length)
            {
                using var frame = await reader.ReadAsync(CancellationToken.None);
                var message = frame.RootElement;
                if (!message.TryGetProperty("method", out var method) || method.GetString() != "textDocument/didSave") continue;
                var parameters = message.GetProperty("params");
                var uri = parameters.GetProperty("textDocument").GetProperty("uri").GetString();
                var file = workspace.Files.Single(f => f.FileUri == uri);
                var hasText = parameters.TryGetProperty("text", out var text);
                Check(hasText == expectText && (!hasText || text.GetString() == file.Utf8Text), "Incorrect saved snapshot text");
                saves++;
            }
            Check(saves == expectedSaves, "Unexpected saved snapshot notification count");
        }
    }

    private static async Task InitializationBarriers()
    {
        var workspace = Workspace();
        foreach (var supportsHover in new[] { false, true })
        {
        var responses = new List<object> { Response(1, new { capabilities = new {
            documentSymbolProvider = true, hoverProvider = supportsHover, textDocumentSync = new { save = true } } }) };
        responses.AddRange(Enumerable.Range(2, workspace.Files.Count * 2)
            .Select(id => Response(id, Array.Empty<object>())));
        using var replies = new MemoryStream(Frames(responses.ToArray()));
        using var outgoing = new MemoryStream();
        var client = new SlangLspClient(workspace, new Probe(workspace),
            new BoundedLspWire(replies, outgoing, TimeSpan.FromSeconds(2)), "scripted-pinned",
            ToolDigest, Digest, announceSavedSnapshot: true);
        await client.InitializePersistentAsync(CancellationToken.None);
        using var captured = new MemoryStream(outgoing.ToArray());
        var reader = new BoundedLspWire(captured, Stream.Null, TimeSpan.FromSeconds(2));
        var methods = new List<string>();
        while (captured.Position < captured.Length)
        {
            using var frame = await reader.ReadAsync(CancellationToken.None);
            if (frame.RootElement.TryGetProperty("method", out var method)) methods.Add(method.GetString()!);
        }
        var expected = new List<string> { "initialize", "initialized" };
        var barrier = supportsHover ? "textDocument/hover" : "textDocument/documentSymbol";
        for (var i = 0; i < workspace.Files.Count; i++) expected.AddRange(["textDocument/didOpen", barrier]);
        for (var i = 0; i < workspace.Files.Count; i++) expected.AddRange(["textDocument/didSave", barrier]);
        Check(methods.SequenceEqual(expected), "Initialization did not interleave each document with a bounded response");
        }
    }

    private static async Task InitializationNotificationBudget()
    {
        var notification = new { jsonrpc = "2.0", method = "window/logMessage", @params = new { type = 3, message = "test" } };
        var moderate = Enumerable.Repeat<object>(notification, 40)
            .Append(Response(1, new { capabilities = new { } })).ToArray();
        var (client, _, _) = Client(Workspace(), new MemoryStream(Frames(moderate)));
        await client.InitializePersistentAsync(CancellationToken.None);
        var flood = Enumerable.Repeat<object>(notification, 256)
            .Append(Response(1, new { capabilities = new { } })).ToArray();
        var (hostile, _, _) = Client(Workspace(), new MemoryStream(Frames(flood)));
        await Reject<InvalidDataException>(() => hostile.InitializePersistentAsync(CancellationToken.None));
    }

    private static async Task DuplexDefinition()
    {
        var root = Directory.CreateTempSubdirectory("cw-ext01-duplex-");
        var install = Directory.CreateDirectory(Path.Combine(root.FullName, "install"));
        var source = Directory.CreateDirectory(Path.Combine(root.FullName, "source"));
        var exe = Path.Combine(install.FullName, OperatingSystem.IsWindows() ? "server.exe" : "server");
        var leafPath = Path.Combine(source.FullName, "leaf.sv");
        var topPath = Path.Combine(source.FullName, "top.sv");
        await File.WriteAllTextAsync(leafPath, "module leaf; endmodule\n");
        await File.WriteAllTextAsync(topPath, "module top; leaf u(); endmodule\n");
        byte[] nativeHeader = OperatingSystem.IsWindows()
            ? [(byte)'M', (byte)'Z', 0, 0] : [0x7f, (byte)'E', (byte)'L', (byte)'F'];
        await File.WriteAllBytesAsync(exe, nativeHeader);
        try
        {
            var digest = Convert.ToHexString(SHA256.HashData(nativeHeader));
            using var stage = await SlangSourceStage.CreateAsync(source.FullName,
                ["leaf.sv", "top.sv"], "top", [], new Dictionary<string, string>());
            var w = stage.Workspace;
            var inputManifest = stage.CreateAppContainerInputManifest();
            Check(inputManifest.FileSha256.Count == 4 &&
                inputManifest.FileSha256.TryGetValue("leaf.sv", out var leafPin) &&
                leafPin == Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(Path.Combine(stage.Root, "leaf.sv")))) &&
                inputManifest.FileSha256.ContainsKey("ext01.f") &&
                inputManifest.FileSha256.ContainsKey(".slang/server.json") &&
                inputManifest.Directories.Contains(".slang"),
                "AppContainer manifest is derived from pinned source plus generated configuration");
            var origin = new HdlExternalLocation("top.sv", 1, 13, null, w.Source.SnapshotDigest)
                { DocumentVersion = 1 };
            var leaf = w.Files.Single(f => f.RelativePath == "leaf.sv");
            var definition = new { uri = leaf.FileUri, range = new {
                start = new { line = 0, character = 7 }, end = new { line = 0, character = 11 } } };
            var runner = new ScriptedDuplex(Frames(Response(1, new { capabilities = new { },
                    serverInfo = new { name = "slang-server", version = "0.3.1" } }),
                Response(2, new[] { definition })));
            var action = new ApprovedToolAction("definitions", "studio.tools.language", [],
                TimeSpan.FromSeconds(3), duplex: true);
            var provider = new ApprovedToolProvider("slang-server", "0.3.1", digest,
                install.FullName, exe, stage.Root, [action]);
            var bridge = new ApprovedToolBridge(new ApprovedToolRegistry([provider]), duplexRunner: runner);
            var request = stage.CreateAppContainerInputManifest().Bind(
                new StudioToolRequest("slang-server", [], stage.Root, TimeSpan.FromSeconds(2)));
            var service = new SlangDefinitionSession(bridge.Executor, stage,
                "0.3.1", digest, Digest);
            var denied = await service.FindAsync(request, origin);
            Check(denied.Receipt.Status == ToolRunStatus.Blocked && runner.Count == 0 &&
                denied.Locations.Count == 0, "Unapproved session reached broker");
            bridge.ApprovalGate.ApproveOnce(request, "definitions", "studio.tools.language");
            var found = await service.FindAsync(request, origin);
            Check(found.Receipt.Status == ToolRunStatus.CompletedUnqualified &&
                found.Locations.Count == 1 && found.Locations[0].FileId == "leaf.sv" &&
                found.Locations[0].Column == 8 && runner.Count == 1,
                "Pinned definition did not cross the approved bridge");
            Check(runner.LastLaunch?.AppContainerInputTree?.FileSha256.Count == 4 &&
                runner.LastLaunch.AppContainerInputTree.FileSha256.ContainsKey("leaf.sv") &&
                runner.LastLaunch.AppContainerInputTree.FileSha256.ContainsKey(".slang/server.json"),
                "approved one-shot definition launch carries source-memory tree manifest into broker");
            Check(Encoding.UTF8.GetString(runner.Written).Contains("textDocument/definition",
                StringComparison.Ordinal), "Definition request was not sent through the duplex stream");
            Check(Encoding.UTF8.GetString(runner.Written).Contains(
                "\"rootUri\":" + JsonSerializer.Serialize(w.RootUri.TrimEnd('/')),
                StringComparison.Ordinal), "LSP root URI did not preserve the pinned root without a trailing separator");
            var configFile = Path.Combine(stage.Root, ".slang", "server.json");
            var configBytes = await File.ReadAllBytesAsync(configFile);
            var tamperingRunner = new ScriptedDuplex(Frames(Response(1, new {
                    capabilities = new { }, serverInfo = new { name = "slang-server", version = "0.3.1" } }),
                Response(2, new[] { definition })),
                afterSession: () => File.WriteAllText(configFile, "{}"));
            var tamperingBridge = new ApprovedToolBridge(new ApprovedToolRegistry([provider]),
                duplexRunner: tamperingRunner);
            var tamperedService = new SlangDefinitionSession(tamperingBridge.Executor, stage,
                "0.3.1", digest, Digest);
            tamperingBridge.ApprovalGate.ApproveOnce(request, "definitions", "studio.tools.language");
            var tampered = await tamperedService.FindAsync(request, origin);
            Check(tampered.Receipt.Status == ToolRunStatus.Blocked && tampered.Locations.Count == 0,
                "Stage mutation after callback must suppress returned locations");
            await File.WriteAllBytesAsync(configFile, configBytes);
            var stagedLeaf = Path.Combine(stage.Root, "leaf.sv");
            var stagedLeafBytes = await File.ReadAllBytesAsync(stagedLeaf);
            var raceRunner = new ScriptedDuplex(Frames(Response(1, new {
                    capabilities = new { }, serverInfo = new { name = "slang-server", version = "0.3.1" } }),
                Response(2, new[] { definition })),
                beforeSession: () => File.WriteAllText(stagedLeaf, "module leaf; logic injected; endmodule\n"),
                afterSession: () => File.WriteAllBytes(stagedLeaf, stagedLeafBytes));
            var raceBridge = new ApprovedToolBridge(new ApprovedToolRegistry([provider]),
                duplexRunner: raceRunner);
            var raceService = new SlangDefinitionSession(raceBridge.Executor, stage,
                "0.3.1", digest, Digest);
            raceBridge.ApprovalGate.ApproveOnce(request, "definitions", "studio.tools.language");
            var raced = await raceService.FindAsync(request, origin);
            Check(raced.Receipt.Status == ToolRunStatus.Blocked && raced.Locations.Count == 0 &&
                runner.Count == 1 && raceRunner.Count == 1 &&
                (await File.ReadAllBytesAsync(stagedLeaf)).SequenceEqual(stagedLeafBytes),
                "Host mutation during approved session is detected before results and restored after the run");
            Console.WriteLine("PASS host-stage mutation during session suppresses navigation results");
            var stagedTop = Path.Combine(stage.Root, "top.sv");
            var stagedBytes = await File.ReadAllBytesAsync(stagedTop);
            await File.WriteAllTextAsync(stagedTop, "altered");
            bridge.ApprovalGate.ApproveOnce(request, "definitions", "studio.tools.language");
            var stale = await service.FindAsync(request, origin);
            Check(stale.Receipt.Status == ToolRunStatus.Blocked && stale.Locations.Count == 0 &&
                runner.Count == 1, "Changed staged source reached broker");
            await File.WriteAllBytesAsync(stagedTop, stagedBytes);
            Check((await service.FindAsync(request, origin)).Receipt.Status == ToolRunStatus.Blocked &&
                runner.Count == 1, "Failed preflight did not revoke approval");
            var extra = Path.Combine(stage.Root, "extra.sv");
            await File.WriteAllTextAsync(extra, "module extra; endmodule");
            await Reject<InvalidDataException>(() => stage.RequireCurrentAsync());
            File.Delete(extra);
            await File.WriteAllTextAsync(topPath, "module changed; endmodule");
            await Reject<InvalidDataException>(() => stage.RequireCurrentAsync());
        }
        finally
        {
            File.Delete(exe);
            File.Delete(leafPath);
            File.Delete(topPath);
            install.Delete();
            source.Delete();
            root.Delete();
        }
    }

    private static async Task ProjectConfigurationIsolation()
    {
        var root = Directory.CreateTempSubdirectory("cw-ext01-config-");
        var config = Directory.CreateDirectory(Path.Combine(root.FullName, ".slang"));
        var projectConfig = Path.Combine(config.FullName, "server.json");
        var first = Path.Combine(root.FullName, "first.sv");
        var second = Path.Combine(root.FullName, "second.sv");
        try
        {
            await File.WriteAllTextAsync(projectConfig, "{\"wcpCommand\":\"project-hook\",\"index\":[{\"dirs\":[\"..\"]}]}" );
            await File.WriteAllTextAsync(first, "module leaf; endmodule\n");
            await File.WriteAllTextAsync(second, "module top; leaf u(); endmodule\n");
            using var stage = await SlangSourceStage.CreateAsync(root.FullName,
                ["first.sv", "second.sv"], "top", [], new Dictionary<string, string>());
            using var generated = JsonDocument.Parse(await File.ReadAllTextAsync(
                Path.Combine(stage.Root, ".slang", "server.json")));
            var properties = generated.RootElement;
            Check(properties.GetProperty("wcpCommand").GetString() == "" &&
                properties.GetProperty("builds").GetArrayLength() == 0 &&
                properties.GetProperty("index")[0].GetProperty("dirs")[0].GetString() == "." &&
                properties.GetProperty("build").GetString() == "ext01.f",
                "Generated configuration was influenced by project hooks or indexing");
            Check(!File.ReadAllText(Path.Combine(stage.Root, ".slang", "server.json"))
                    .Contains("project-hook", StringComparison.Ordinal), "Project config was copied");
            await stage.RequireCurrentAsync();
            await Reject<ArgumentException>(() => SlangSourceStage.CreateAsync(root.FullName,
                [".slang/server.json", "second.sv"], "top", [], new Dictionary<string, string>()));
        }
        finally
        {
            File.Delete(projectConfig);
            File.Delete(first);
            File.Delete(second);
            config.Delete();
            root.Delete();
        }
    }

    private static async Task SourceHardLinkMaterialization()
    {
        var root = Directory.CreateTempSubdirectory("cw-ext01-hardlink-");
        var source = Directory.CreateDirectory(Path.Combine(root.FullName, "source"));
        var outside = Directory.CreateDirectory(Path.Combine(root.FullName, "outside"));
        var external = Path.Combine(outside.FullName, "same-inode.sv");
        var selected = Path.Combine(source.FullName, "selected.sv");
        const string original = "module top; endmodule\n";
        const string changed = "module bad; endmodule\n";
        try
        {
            await File.WriteAllTextAsync(external, original, new UTF8Encoding(false));
            bool linked = OperatingSystem.IsWindows()
                ? CreateHardLinkWindows(selected, external, IntPtr.Zero)
                : LinkUnix(external, selected) == 0;
            if (!linked)
                throw new IOException("Could not establish same-volume hardlink positive control: " +
                    Marshal.GetLastPInvokeError());
            Check(await File.ReadAllTextAsync(selected) == original,
                "Host positive control reads the outside file through its source-root hardlink");

            using SlangSourceStage stage = await SlangSourceStage.CreateAsync(source.FullName,
                ["selected.sv"], "top", [], new Dictionary<string, string>());
            var staged = Path.Combine(stage.Root, "selected.sv");
            byte[] expectedStageBytes = await File.ReadAllBytesAsync(staged);
            Check(Encoding.UTF8.GetString(expectedStageBytes) == original,
                "Staged file begins with the selected hardlinked bytes");

            // Mutating either name of the same source inode must not mutate the
            // stage: Slang sees a byte copy made with CreateNew, not a hardlink.
            await File.WriteAllTextAsync(external, changed, new UTF8Encoding(false));
            Check(await File.ReadAllTextAsync(selected) == changed,
                "Host positive control observes mutation through the second hardlink name");
            Check((await File.ReadAllBytesAsync(staged)).SequenceEqual(expectedStageBytes),
                "Outside inode mutation cannot alter the materialized stage copy");
            await Reject<InvalidDataException>(() => stage.RequireCurrentAsync());
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [DllImport("kernel32.dll", EntryPoint = "CreateHardLinkW", CharSet = CharSet.Unicode,
        SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateHardLinkWindows(string fileName, string existingFileName,
        IntPtr securityAttributes);

    [DllImport("libc", EntryPoint = "link", SetLastError = true)]
    private static extern int LinkUnix(string existingPath, string newPath);

    private static async Task PersistentIdlePush()
    {
        var w = Workspace();
        var file = w.Files.Single(f => f.RelativePath == "rtl/top.sv");
        var push = new { jsonrpc = "2.0", method = "textDocument/publishDiagnostics",
            @params = new { uri = file.FileUri, version = file.DocumentVersion, diagnostics = new[]
            { new { range = new { start = new { line = 0, character = 0 }, end = new { line = 0, character = 1 } },
                severity = 1, message = "idle finding" } } } };
        var serverRequest = new { jsonrpc = "2.0", id = 91, method = "workspace/executeCommand", @params = new { } };
        var (client, outbound, _) = Client(w, new MemoryStream(Frames(
            Response(1, new { capabilities = new { } }), push, serverRequest, Response(2, Array.Empty<object>()))));
        await client.InitializePersistentAsync(CancellationToken.None);
        await client.WaitForServerInputAsync();
        Check(await client.ProcessIdleInputAsync(CancellationToken.None), "Idle push was not dispatched");
        Check((await client.InspectAsync(w.Source, Digest, CancellationToken.None)).Count == 1, "Idle finding was lost");
        await client.WaitForServerInputAsync();
        Check(!await client.ProcessIdleInputAsync(CancellationToken.None), "Server request was treated as diagnostic");
        var pendingResponse = client.WaitForServerInputAsync();
        await client.FindDefinitionsAsync(w.Source, Origin(w), CancellationToken.None);
        Check(pendingResponse.IsCompletedSuccessfully, "Query did not consume the shared pending read");
        Check(Encoding.UTF8.GetString(outbound.ToArray()).Contains("-32601", StringComparison.Ordinal), "Idle server command was not refused");
        var foreignPush = new { jsonrpc = "2.0", method = "textDocument/publishDiagnostics",
            @params = new { uri = "file:///outside.sv", version = 1, diagnostics = Array.Empty<object>() } };
        var (hostile, _, _) = Client(w, new MemoryStream(Frames(Response(1, new { capabilities = new { } }), foreignPush)));
        await hostile.InitializePersistentAsync(CancellationToken.None);
        await hostile.WaitForServerInputAsync();
        await Reject<InvalidDataException>(() => hostile.ProcessIdleInputAsync(CancellationToken.None));
        await Reject<InvalidDataException>(() => hostile.InspectAsync(w.Source, Digest, CancellationToken.None));
    }

    private static async Task VersionlessDiagnostics()
    {
        var w = Workspace();
        var file = w.Files.Single(f => f.RelativePath == "rtl/top.sv");
        var finding = new { range = new { start = new { line = 0, character = 0 },
            end = new { line = 0, character = 1 } }, severity = 1, message = "old" };
        var versioned = new { jsonrpc = "2.0", method = "textDocument/publishDiagnostics",
            @params = new { uri = file.FileUri, version = file.DocumentVersion,
                diagnostics = new[] { finding } } };
        var versionless = new { jsonrpc = "2.0", method = "textDocument/publishDiagnostics",
            @params = new { uri = file.FileUri, diagnostics = Array.Empty<object>() } };
        var (client, _, _) = Client(w, new MemoryStream(Frames(
            Response(1, new { capabilities = new { } }), versioned, Response(2, Array.Empty<object>()),
            versionless, Response(3, Array.Empty<object>()))));
        await client.FindDefinitionsAsync(w.Source, Origin(w), CancellationToken.None);
        Check((await client.InspectAsync(w.Source, Digest, CancellationToken.None)).Count == 1,
            "Versioned diagnostic was not retained");
        await client.FindDefinitionsAsync(w.Source, Origin(w), CancellationToken.None);
        Check((await client.InspectAsync(w.Source, Digest, CancellationToken.None)).Count == 0,
            "Versionless replacement did not invalidate older findings");
    }

    private static async Task VersionlessCandidate()
    {
        var w = Workspace();
        var file = w.Files.Single(f => f.RelativePath == "rtl/top.sv");
        var diagnostic = new { range = new { start = new { line = 5, character = 2 },
            end = new { line = 5, character = 14 } }, severity = 1, message = "invalid token" };
        var push = new { jsonrpc = "2.0", method = "textDocument/publishDiagnostics",
            @params = new { uri = file.FileUri, diagnostics = new[] { diagnostic } } };
        var (client, _, probe) = Client(w, new MemoryStream(Frames(
            Response(1, new { capabilities = new { } }), push, Response(2, Array.Empty<object>()))),
            acceptVersionlessDiagnostics: true);
        await client.FindDefinitionsAsync(w.Source, Origin(w), CancellationToken.None);
        var findings = await client.InspectAsync(w.Source, Digest, CancellationToken.None);
        Check(findings.Count == 1 && findings[0].Location?.Line == 6 &&
            !findings[0].DocumentVersionConfirmed, "Versionless finding lost its provenance marker");
        probe.Observations["rtl/top.sv"] = new HdlSourceObservation(Encoding.UTF8.GetBytes("changed"), 3);
        await Reject<InvalidDataException>(() => client.InspectAsync(w.Source, Digest, CancellationToken.None));
    }

    private static async Task NavigationCore()
    {
        var w = Workspace();
        var files = w.Files.ToDictionary(f => f.RelativePath, StringComparer.Ordinal);
        var definition = new
        {
            uri = files["rtl/leaf.sv"].FileUri,
            range = new { start = new { line = 0, character = 7 },
                end = new { line = 0, character = 11 } }
        };
        var reference = new
        {
            uri = files["rtl/top.sv"].FileUri,
            range = new { start = new { line = 3, character = 4 },
                end = new { line = 3, character = 8 } }
        };
        var diag = new
        {
            jsonrpc = "2.0",
            method = "textDocument/publishDiagnostics",
            @params = new
            {
                uri = files["rtl/top.sv"].FileUri, version = 3,
                diagnostics = new[]
                {
                    new
                    {
                        range = new { start = new { line = 5, character = 2 },
                            end = new { line = 5, character = 14 } },
                        severity = 1, code = "SV_INVALID", message = "invalid token"
                    }
                }
            }
        };
        var replies = new MemoryStream(Frames(Response(1, new { capabilities = new { } }),
            diag, Response(2, new[] { definition }), Response(3, new[] { reference })));
        var (client, writer, _) = Client(w, replies);
        var definitions = await client.FindDefinitionsAsync(w.Source, Origin(w), CancellationToken.None);
        Check(definitions.Count == 1 && definitions[0].FileId == "rtl/leaf.sv" &&
            definitions[0].Line == 1 && definitions[0].Column == 8 &&
            definitions[0].DocumentVersion == 2, "Cross-file definition identity lost");
        var references = await client.FindReferencesAsync(w.Source, Origin(w), CancellationToken.None);
        Check(references.Count == 1 && references[0].FileId == "rtl/top.sv" &&
            references[0].DocumentVersion == 3, "Reference version lost");
        var diags = await client.InspectAsync(w.Source, Digest, CancellationToken.None);
        Check(diags.Count == 1 && diags[0].Message == "invalid token" &&
            diags[0].Location?.Line == 6 && diags[0].Location?.Column == 3 &&
            diags[0].EndLine == 6 && diags[0].EndColumn == 15,
            "Invalid-token diagnostic and range not preserved");
        var written = Encoding.UTF8.GetString(writer.ToArray());
        Check(written.Contains("textDocument/didOpen", StringComparison.Ordinal) &&
            written.Contains("textDocument/definition", StringComparison.Ordinal) &&
            written.Contains("textDocument/references", StringComparison.Ordinal),
            "Client did not send the expected requests");
        writer.Position = 0;
        var wire = new BoundedLspWire(writer, Stream.Null, TimeSpan.FromSeconds(2));
        var opened = new Dictionary<string, string>();
        while (writer.Position < writer.Length)
        {
            using var message = await wire.ReadAsync(CancellationToken.None);
            var root = message.RootElement;
            if (root.GetProperty("method").GetString() != "textDocument/didOpen") continue;
            var document = root.GetProperty("params").GetProperty("textDocument");
            opened.Add(document.GetProperty("uri").GetString()!, document.GetProperty("text").GetString()!);
        }
        Check(opened.Count == w.Files.Count && w.Files.All(file =>
            opened.TryGetValue(file.FileUri, out var content) && content == file.Utf8Text),
            "Client did not send exact source text");
        Check(!written.Contains("workspace/executeCommand", StringComparison.Ordinal) &&
            !written.Contains("workspace/applyEdit", StringComparison.Ordinal),
            "Unsupported server command was advertised");
    }

    private static async Task RemoteUri()
    {
        var w = Workspace();
        var remote = new
        {
            uri = "https://external.example/rtl/leaf.sv",
            range = new { start = new { line = 0, character = 0 },
                end = new { line = 0, character = 1 } }
        };
        var (client, _, _) = Client(w, new MemoryStream(Frames(
            Response(1, new { capabilities = new { } }), Response(2, new[] { remote }))));
        await Reject<InvalidDataException>(async () =>
            { await client.FindDefinitionsAsync(w.Source, Origin(w), CancellationToken.None); });
        await Reject<InvalidDataException>(async () =>
            { await client.FindReferencesAsync(w.Source, Origin(w), CancellationToken.None); });
    }

    private static async Task Stale()
    {
        var w = Workspace();
        var (client, _, probe) = Client(w, new MemoryStream());
        probe.Observations["rtl/top.sv"] = new(Encoding.UTF8.GetBytes(Top + " changed"), 3);
        await Reject<InvalidDataException>(async () =>
            { await client.FindDefinitionsAsync(w.Source, Origin(w), CancellationToken.None); });
        var (other, _, _) = Client(w, new MemoryStream());
        await Reject<InvalidDataException>(async () =>
            { await other.FindDefinitionsAsync(w.Source, Origin(w, 8), CancellationToken.None); });
    }

    private static async Task ChangedContext()
    {
        var w = Workspace();
        var (client, _, _) = Client(w, new MemoryStream());
        var source = w.Source with { TopModule = "other" };
        await Reject<InvalidDataException>(async () =>
            { await client.FindDefinitionsAsync(source, Origin(w), CancellationToken.None); });
    }


    private static async Task StaleDuringResponse()
    {
        var w = Workspace();
        var (client, _, probe) = Client(w, new MemoryStream(Frames(
            Response(1, new { capabilities = new { } }),
            Response(2, Array.Empty<object>()))));
        probe.ChangeOnSecondTopRead = true;
        await Reject<InvalidDataException>(async () =>
        { await client.FindDefinitionsAsync(w.Source, Origin(w), CancellationToken.None); });
        await Reject<InvalidDataException>(async () =>
        { await client.FindDefinitionsAsync(w.Source, Origin(w), CancellationToken.None); });
    }

    private static async Task HugeMessage()
    {
        var bytes = Encoding.ASCII.GetBytes("Content-Length: 1048577\r\n\r\n");
        var wire = new BoundedLspWire(new MemoryStream(bytes), new MemoryStream(),
            TimeSpan.FromSeconds(1));
        await Reject<InvalidDataException>(async () =>
            { using var _ = await wire.ReadAsync(CancellationToken.None); });
    }

    private static async Task TimeoutRefusal()
    {
        var w = Workspace();
        var (client, _, _) = Client(w, new HangingStream(), TimeSpan.FromMilliseconds(30));
        await Reject<TimeoutException>(async () =>
            { await client.FindDefinitionsAsync(w.Source, Origin(w), CancellationToken.None); });
        await Reject<InvalidDataException>(async () =>
            { await client.FindDefinitionsAsync(w.Source, Origin(w), CancellationToken.None); });
    }

    private static async Task ServerRequestRefusal()
    {
        var w = Workspace();
        var request = new { jsonrpc = "2.0", id = 77, method = "workspace/applyEdit",
            @params = new { edit = new { } } };
        var (client, writer, _) = Client(w, new MemoryStream(Frames(
            Response(1, new { capabilities = new { } }), request, Response(2, Array.Empty<object>()))));
        var result = await client.FindDefinitionsAsync(w.Source, Origin(w), CancellationToken.None);
        Check(result.Count == 0, "Empty navigation should remain empty");
        var written = Encoding.UTF8.GetString(writer.ToArray());
        Check(written.Contains("EXT01 refuses all server requests", StringComparison.Ordinal) &&
            written.Contains("-32601", StringComparison.Ordinal), "Server request was not refused");
    }

    private static async Task EncodingMismatch()
    {
        var w = Workspace();
        var (client, _, _) = Client(w, new MemoryStream(Frames(
            Response(1, new { capabilities = new { positionEncoding = "utf-8" } }))));
        await Reject<InvalidDataException>(async () =>
            { await client.FindDefinitionsAsync(w.Source, Origin(w), CancellationToken.None); });
        await Reject<InvalidDataException>(async () =>
            { await client.FindDefinitionsAsync(w.Source, Origin(w), CancellationToken.None); });
    }

    private static async Task MalformedResponse()
    {
        var w = Workspace();
        var (client, _, _) = Client(w, new MemoryStream(Frames(
            Response(1, new { capabilities = new { } }),
            Response(2, new { uri = new { malicious = true }, range = new { } }))));
        await Reject<InvalidOperationException>(async () =>
            { await client.FindDefinitionsAsync(w.Source, Origin(w), CancellationToken.None); });
        await Reject<InvalidDataException>(async () =>
            { await client.FindDefinitionsAsync(w.Source, Origin(w), CancellationToken.None); });
    }

    private static async Task Verible()
    {
        var w = Workspace();
        var probe = new Probe(w);
        var report = new VeribleCapturedReport(
            "rtl/top.sv:6:3: syntax error, rejected token\n", "verible-test",
            ToolDigest, Digest, 1, false) { SnapshotDigest = w.Source.SnapshotDigest };
        var reader = new VeribleImportedDiagnostics(w, probe, report);
        var findings = await reader.InspectAsync(w.Source, Digest, CancellationToken.None);
        Check(findings.Count == 1 && findings[0].DiagnosticId == "syntax" &&
            findings[0].Severity == "Error" && findings[0].Location?.DocumentVersion == 3,
            "Verible finding failed source projection");
        await Reject<InvalidDataException>(async () =>
            { await reader.InspectAsync(w.Source, ToolDigest, CancellationToken.None); });
        await Reject<InvalidDataException>(() => Task.Run(() =>
            { _ = new VeribleImportedDiagnostics(w, probe, report with
                { SnapshotDigest = Digest }); }));
        var invalid = new VeribleImportedDiagnostics(w, probe, report with
            { DiagnosticText = "https://evil.example/file.sv:1:1: injected\n" });
        await Reject<InvalidDataException>(async () =>
            { await invalid.InspectAsync(w.Source, Digest, CancellationToken.None); });
        probe.Observations["rtl/leaf.sv"] = new(Encoding.UTF8.GetBytes("modified"), 2);
        await Reject<InvalidDataException>(async () =>
            { await reader.InspectAsync(w.Source, Digest, CancellationToken.None); });
    }


    private static async Task InvalidWireBytes()
    {
        var prefix = Encoding.ASCII.GetBytes("{\"jsonrpc\":\"2.0\",\"id\":1,\"result\":\"");
        var suffix = Encoding.ASCII.GetBytes("\"}");
        var payload = prefix.Concat(new byte[] { 0xC3, 0x28 }).Concat(suffix).ToArray();
        var wireBytes = Encoding.ASCII.GetBytes("Content-Length: " + payload.Length + "\r\n\r\n")
            .Concat(payload).ToArray();
        var wire = new BoundedLspWire(new MemoryStream(wireBytes), new MemoryStream(),
            TimeSpan.FromSeconds(1));
        await Reject<InvalidDataException>(async () =>
        { using var _ = await wire.ReadAsync(CancellationToken.None); });

        var nonAsciiHeader = Encoding.ASCII.GetBytes("Content-Length: 2\r\n\r\n{}");
        nonAsciiHeader[0] = 0xFF;
        var second = new BoundedLspWire(new MemoryStream(nonAsciiHeader),
            new MemoryStream(), TimeSpan.FromSeconds(1));
        await Reject<InvalidDataException>(async () =>
        { using var _ = await second.ReadAsync(CancellationToken.None); });
    }

    private static async Task RulesetRefusal()
    {
        var w = Workspace();
        var (client, _, _) = Client(w, new MemoryStream());
        await Reject<InvalidDataException>(async () =>
        { await client.InspectAsync(w.Source, ToolDigest, CancellationToken.None); });
    }

    private static async Task BadDefinitionRange()
    {
        var w = Workspace();
        var broken = new
        {
            uri = w.Files[1].FileUri,
            range = new { start = new { line = 0, character = 7 },
                end = new { line = 900, character = 0 } }
        };
        var (client, _, _) = Client(w, new MemoryStream(Frames(
            Response(1, new { capabilities = new { } }), Response(2, broken))));
        await Reject<InvalidDataException>(async () =>
        { await client.FindDefinitionsAsync(w.Source, Origin(w), CancellationToken.None); });
    }

    private static async Task BadLocationLink()
    {
        var w = Workspace();
        var badLink = new
        {
            targetUri = w.Files[1].FileUri,
            targetRange = new { start = new { line = 0, character = 0 },
                end = new { line = 0, character = 4 } },
            targetSelectionRange = new { start = new { line = 0, character = 7 },
                end = new { line = 0, character = 11 } }
        };
        var (client, _, _) = Client(w, new MemoryStream(Frames(
            Response(1, new { capabilities = new { } }), Response(2, badLink))));
        await Reject<InvalidDataException>(async () =>
        { await client.FindDefinitionsAsync(w.Source, Origin(w), CancellationToken.None); });
    }

    private static Task PathAndSizeRejection()
    {
        var root = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "ext01-approved-isolated-root"));
        void Invalid(params HdlPinnedText[] files)
        {
            try
            {
                _ = PinnedHdlWorkspace.Create(root, Digest, "top", files, [],
                    new Dictionary<string, string>());
                throw new Exception("Unsafe filelist unexpectedly accepted.");
            }
            catch (ArgumentException) { }
        }

        Invalid(new HdlPinnedText("rtl/FOO.sv", "module x; endmodule", 1),
                new HdlPinnedText("rtl/foo.sv", "module y; endmodule", 1));
        Invalid(new HdlPinnedText("rtl/COM¹.sv", "module x; endmodule", 1));
        Invalid(new HdlPinnedText(".SLANG/top.sv", "module x; endmodule", 1));
        Invalid(new HdlPinnedText("rtl/$HOME.sv", "module x; endmodule", 1));
        Invalid(new HdlPinnedText("-f.sv", "module x; endmodule", 1));
        Invalid(new HdlPinnedText("rtl/top.sv",
            new string('a', PinnedHdlWorkspace.MaximumFileBytes + 1), 1));
        try
        {
            _ = PinnedHdlWorkspace.Create(root, Digest, "top$ENV",
                [new HdlPinnedText("rtl/top.sv", "module x; endmodule", 1)],
                [], new Dictionary<string, string>());
            throw new Exception("Expandable top accepted");
        }
        catch (ArgumentException) { }
        try
        {
            _ = PinnedHdlWorkspace.Create(root, Digest, "top",
                [new HdlPinnedText("rtl/top.sv", "module x; endmodule", 1)],
                ["rtl/$HOME"], new Dictionary<string, string>());
            throw new Exception("Expandable include path accepted");
        }
        catch (ArgumentException) { }
        var upper = PinnedHdlWorkspace.Create(root, Digest, "top",
            [new HdlPinnedText("rtl/top.SV", "module x; endmodule", 1)],
            [], new Dictionary<string, string>());
        Check(upper.Files.Count == 1, "Case-variant HDL extension should be recognized");
        return Task.CompletedTask;
    }

    private sealed class Probe : IHdlCurrentSourceProbe
    {
        public Dictionary<string, HdlSourceObservation> Observations { get; }
        public bool ChangeOnSecondTopRead { get; set; }
        private int _topReads;

        public Probe(PinnedHdlWorkspace workspace)
        {
            Observations = workspace.Files.ToDictionary(f => f.RelativePath,
                f => new HdlSourceObservation(Encoding.UTF8.GetBytes(f.Utf8Text),
                    f.DocumentVersion), StringComparer.Ordinal);
        }

        public Task<HdlSourceObservation> ReadCurrentAsync(
            string relativePath, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (relativePath == "rtl/top.sv" && ++_topReads > 1 && ChangeOnSecondTopRead)
                return Task.FromResult(new HdlSourceObservation(
                    Encoding.UTF8.GetBytes(Observations[relativePath].Bytes
                        .Length.ToString() + " stale"), 3));
            return Task.FromResult(Observations[relativePath]);
        }
    }

    private sealed class HangingStream : Stream
    {
        public override bool CanRead => true;
        public override bool CanWrite => false;
        public override bool CanSeek => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException();
            set => throw new NotSupportedException(); }
        public override void Flush() => throw new NotSupportedException();
        public override int Read(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException();
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer,
            CancellationToken cancellationToken = default)
        {
            await Task.Delay(System.Threading.Timeout.Infinite, cancellationToken);
            return 0;
        }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException();
    }

    private sealed class ScriptedDuplex(byte[] frames, Action? beforeSession = null,
        Action? afterSession = null) : IConfinedDuplexToolRunner
    {
        public int Count { get; private set; }
        public byte[] Written { get; private set; } = [];
        public ToolLaunchSpec? LastLaunch { get; private set; }

        public async Task RunAsync(ToolLaunchSpec launch, Func<Stream, Stream, CancellationToken, Task> session,
            CancellationToken cancellationToken)
        {
            Count++;
            LastLaunch = launch;
            using var output = new MemoryStream(frames);
            using var input = new MemoryStream();
            beforeSession?.Invoke();
            try { await session(output, input, cancellationToken); }
            finally
            {
                afterSession?.Invoke();
                Written = input.ToArray();
            }
        }
    }
}
