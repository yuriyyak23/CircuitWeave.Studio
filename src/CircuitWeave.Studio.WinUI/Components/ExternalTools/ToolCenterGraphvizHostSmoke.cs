using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Export.GraphLayouts;
using CircuitWeave.Studio.ToolProviders;
using CircuitWeave.Studio.ToolProviders.External;
using CircuitWeave.Studio.WaveformViewers;

namespace CircuitWeave.Studio.WinUI.Components.ExternalTools;

/// <summary>Runs the real ToolCenterHostSession Graphviz wrapper against a fake process runner only.</summary>
internal static class ToolCenterGraphvizHostSmoke
{
    private const string Version = "UX11-GRAPHVIZ-TEST-1";
    private const string VersionOutput = "dot - graphviz version " + Version;
    private const string SafeSvg = "<svg xmlns=\"http://www.w3.org/2000/svg\"><g id=\"graph0\"><title>candidate only</title><rect x=\"0\" y=\"0\" width=\"8\" height=\"8\" fill=\"white\" stroke=\"black\"/></g></svg>";
    private const string UnsafeSvg = "<svg xmlns=\"http://www.w3.org/2000/svg\" onload=\"alert(1)\"/>";

    internal static async Task<int> RunAsync(TextWriter output)
    {
        int failures = 0;
        void Check(bool condition, string description)
        {
            output.WriteLine((condition ? "PASS " : "FAIL ") + description);
            if (!condition) failures++;
        }

        if (!OperatingSystem.IsWindows() || !Environment.Is64BitProcess)
        {
            output.WriteLine("SKIP ToolCenter Graphviz host wrapper fixture requires Windows x64 apphost bytes.");
            return 0;
        }

        string root = Path.Combine(Path.GetTempPath(), "cw-ux11-graphviz-host-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            Fixture fixture = CreateFixture(root);
            FakeRunner positiveRunner = new FakeRunner(VersionOutput, SafeSvg);
            ExternalToolHostSession host = CreateHost(fixture, positiveRunner);
            using ToolCenterHostSession wrapper = ToolCenterHostSession.CreateForTesting(host, fixture.Identity);
            StudioGraphSnapshot graph = Graph();

            Check(positiveRunner.Count == 0,
                "Tool Center Graphviz trusted-profile creation and accepted workspace perform no launch");
            ApprovedToolProvider provider = host.Registry.TryGet("graphviz", out ApprovedToolProvider? registered)
                ? registered! : throw new InvalidOperationException("Graphviz provider was not registered in fixture host.");
            ApprovedToolAction render = provider.Actions["render"];
            StudioToolRequest unapproved = new("graphviz", ["-Tsvg"], host.TrustedWorkingDirectory,
                render.MaximumDuration, Encoding.UTF8.GetBytes("digraph{top->node}"));
            ToolExecutionReceipt denied = host.Bridge.Executor.RunDetailedAsync(unapproved).GetAwaiter().GetResult();
            Check(denied.Status == ToolRunStatus.Blocked && positiveRunner.Count == 0,
                "shared approval bridge refuses a direct Graphviz invocation without a fresh one-use grant");

            GraphvizLayoutResult ready = wrapper.RenderGraphvizCandidateAsync(fixture.Identity, graph,
                CancellationToken.None).GetAwaiter().GetResult();
            Check(ready.Outcome == GraphvizLayoutOutcome.CandidateReady && ready.DisplaySvg is not null &&
                  !ready.DisplaySvg.Markup.Contains("<!DOCTYPE", StringComparison.Ordinal) &&
                  !ready.DisplaySvg.Markup.Contains("onload", StringComparison.OrdinalIgnoreCase) &&
                  !ready.SourceIsVerified && positiveRunner.Count == 2 &&
                  positiveRunner.Launches[0].Arguments.SequenceEqual(["-V"]) &&
                  positiveRunner.Launches[1].Arguments.SequenceEqual(["-Tsvg"]) &&
                  positiveRunner.Launches.All(x => x.ExecutablePath == fixture.DotExe &&
                      x.Environment.TryGetValue("GVBINDIR", out string? bindir) && bindir == fixture.PluginDirectory &&
                      x.WorkingDirectory == host.TrustedWorkingDirectory) &&
                  positiveRunner.Launches[1].StandardInput is { Length: > 0 } input &&
                  input.Length <= render.MaximumInputBytes,
                "Tool Center host wrapper uses pinned dot.exe, fixed argv, trusted GVBINDIR, bounded DOT and sanitized SVG");

            int countAfterReady = positiveRunner.Count;
            bool staleIdentityRejected = false;
            try
            {
                _ = wrapper.RenderGraphvizCandidateAsync(fixture.Identity + ":stale", graph,
                    CancellationToken.None).GetAwaiter().GetResult();
            }
            catch (InvalidOperationException) { staleIdentityRejected = true; }
            Check(staleIdentityRejected && positiveRunner.Count == countAfterReady,
                "Tool Center host wrapper refuses stale accepted-workspace identity before launch");

            FakeRunner unsafeRunner = new FakeRunner(VersionOutput, UnsafeSvg);
            ExternalToolHostSession unsafeHost = CreateHost(fixture, unsafeRunner);
            using (ToolCenterHostSession unsafeWrapper = ToolCenterHostSession.CreateForTesting(unsafeHost, fixture.Identity))
            {
                GraphvizLayoutResult unsafeResult = unsafeWrapper.RenderGraphvizCandidateAsync(fixture.Identity,
                    graph, CancellationToken.None).GetAwaiter().GetResult();
                Check(unsafeResult.Outcome == GraphvizLayoutOutcome.Blocked && unsafeResult.DisplaySvg is null &&
                      unsafeRunner.Count == 2,
                    "Tool Center host wrapper refuses unsafe SVG from the approved render path");
            }

            FakeRunner timeoutRunner = new FakeRunner(VersionOutput, SafeSvg) { HangOnRender = true };
            ExternalToolHostSession timeoutHost = CreateHost(fixture, timeoutRunner, ShortGraphvizLimit());
            using (ToolCenterHostSession timeoutWrapper = ToolCenterHostSession.CreateForTesting(timeoutHost, fixture.Identity))
            {
                GraphvizLayoutResult timedOut = timeoutWrapper.RenderGraphvizCandidateAsync(fixture.Identity,
                    graph, CancellationToken.None).GetAwaiter().GetResult();
                Check(timedOut.Outcome == GraphvizLayoutOutcome.Blocked && timedOut.DisplaySvg is null &&
                      timeoutRunner.Count == 2 && timeoutRunner.RenderCancellationObserved,
                    "Tool Center Graphviz bridge enforces the trusted-profile timeout and returns no candidate");
            }

            FakeRunner cancelRunner = new FakeRunner(VersionOutput, SafeSvg) { HangOnRender = true };
            ExternalToolHostSession cancelHost = CreateHost(fixture, cancelRunner);
            using (ToolCenterHostSession cancelWrapper = ToolCenterHostSession.CreateForTesting(cancelHost, fixture.Identity))
            using (CancellationTokenSource cancellation = new())
            {
                Task cancelWhenRenderStarts = Task.Run(async () =>
                {
                    await cancelRunner.RenderStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
                    cancellation.Cancel();
                });
                bool cancellationPropagated = false;
                try
                {
                    _ = await cancelWrapper.RenderGraphvizCandidateAsync(fixture.Identity, graph, cancellation.Token);
                }
                catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
                {
                    cancellationPropagated = true;
                }
                cancelWhenRenderStarts.GetAwaiter().GetResult();
                Check(cancellationPropagated && cancelRunner.RenderCancellationObserved && cancelRunner.Count == 2,
                    "Tool Center Graphviz wrapper propagates explicit cancellation through the approval bridge");
            }

            await VerifyGtkWaveHandoffCancellation(root, Check, cancelCallerToken: true);
            await VerifyGtkWaveHandoffCancellation(root, Check, cancelCallerToken: false);

            FakeRunner staleRunner = new FakeRunner(VersionOutput, SafeSvg);
            ExternalToolHostSession staleHost = CreateHost(fixture, staleRunner);
            using (ToolCenterHostSession staleWrapper = ToolCenterHostSession.CreateForTesting(staleHost, fixture.Identity))
            {
                File.AppendAllText(fixture.ConfigPath, "stale runtime mutation");
                GraphvizLayoutResult staleResult = staleWrapper.RenderGraphvizCandidateAsync(fixture.Identity,
                    graph, CancellationToken.None).GetAwaiter().GetResult();
                Check(staleResult.Outcome == GraphvizLayoutOutcome.Blocked && staleResult.DisplaySvg is null &&
                      staleRunner.Count == 0,
                    "Tool Center Graphviz wrapper refuses stale runtime bytes before process invocation");
            }
        }
        catch (Exception ex)
        {
            Check(false, "Tool Center Graphviz host-wrapper fixture failed: " + ex.GetType().Name);
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        return failures == 0 ? 0 : 1;
    }

    private static Fixture CreateFixture(string root)
    {
        string install = Path.Combine(root, "install");
        string bin = Path.Combine(install, "bin");
        string plugin = Path.Combine(install, "lib", "graphviz");
        Directory.CreateDirectory(bin);
        Directory.CreateDirectory(plugin);
        string dot = Path.Combine(bin, "dot.exe");
        File.Copy(Environment.ProcessPath ?? throw new InvalidOperationException("Native apphost path unavailable."), dot);
        string config = Path.Combine(plugin, "config6");
        File.WriteAllText(config, "fixture plugin index\n");
        GraphvizRuntimeSnapshot snapshot = GraphvizRuntimeSnapshot.CaptureAsync(dot, plugin).GetAwaiter().GetResult();
        string sha = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(dot)));
        ExternalToolProfile profile = new ExternalToolProfile(Path.Combine(root, "installation-report.json"),
            [new ExternalToolProfileEntry("graphviz", Version, dot, sha)],
            GraphvizRuntime: new GraphvizRuntimeProfile(plugin, snapshot.FileSha256, snapshot.IdentitySha256),
            ExecutionLimits: ExternalToolExecutionLimitDefaults.Create());
        return new Fixture(profile, dot, plugin, config, "accepted-graphviz-revision");
    }

    private static ExternalToolHostSession CreateHost(Fixture fixture, FakeRunner runner,
        IReadOnlyDictionary<string, ApprovedToolExecutionLimits>? limits = null)
    {
        string work = Path.Combine(Path.GetDirectoryName(fixture.ConfigPath)!, "..", "..", "..",
            "host-work-" + Guid.NewGuid().ToString("N"));
        work = Path.GetFullPath(work);
        Directory.CreateDirectory(work);
        ExternalToolProfile profile = limits is null ? fixture.Profile : fixture.Profile with { ExecutionLimits = limits };
        return ExternalToolHostSession.Create(profile, work, runner);
    }

    private static IReadOnlyDictionary<string, ApprovedToolExecutionLimits> ShortGraphvizLimit()
    {
        Dictionary<string, ApprovedToolExecutionLimits> limits =
            new(ExternalToolExecutionLimitDefaults.Create(), StringComparer.Ordinal)
            {
                ["graphviz"] = new(500, 1024 * 1024, 4 * 1024 * 1024, 4 * 1024 * 1024)
            };
        return limits;
    }

    private static async Task VerifyGtkWaveHandoffCancellation(string root,
        Action<bool, string> check, bool cancelCallerToken)
    {
        const string version = "UX11-GTKWAVE-TEST-1";
        string scenario = cancelCallerToken ? "gtk-token-cancel" : "gtk-session-dispose";
        string install = Path.Combine(root, scenario, "install");
        string bin = Path.Combine(install, "bin");
        string library = Path.Combine(install, "lib");
        string work = Path.Combine(root, scenario, "host-work");
        Directory.CreateDirectory(bin);
        Directory.CreateDirectory(library);
        Directory.CreateDirectory(work);
        string executable = Path.Combine(bin, "gtkwave.exe");
        File.Copy(Environment.ProcessPath ?? throw new InvalidOperationException("Native apphost path unavailable."), executable);
        string dependency = Path.Combine(library, "fixture.dll");
        File.WriteAllBytes(dependency, [0x4D, 0x5A, 0x55, 0x58]);
        string waveform = Path.Combine(root, "gtk-candidate.vcd");
        byte[] waveformBytes = Encoding.UTF8.GetBytes("$date\nUX11 fixture\n$end\n$enddefinitions $end\n");
        await File.WriteAllBytesAsync(waveform, waveformBytes);

        Dictionary<string, string> filePins = new(StringComparer.Ordinal)
        {
            ["bin/gtkwave.exe"] = HashFile(executable),
            ["lib/fixture.dll"] = HashFile(dependency)
        };
        string canonical = string.Join('\n', filePins.OrderBy(x => x.Key, StringComparer.Ordinal)
            .Select(x => x.Key + ":" + x.Value)) + "\n";
        string identitySha = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
        GtkWaveRuntimeProfile runtime = new GtkWaveRuntimeProfile(library, filePins, identitySha);
        string executableSha = filePins["bin/gtkwave.exe"];
        ExternalToolProfile profile = new(Path.Combine(install, "installation-report.json"),
            [new ExternalToolProfileEntry("gtkwave", version, executable, executableSha)],
            GtkWaveRuntime: runtime);
        BlockingGtkWaveRunner runner = new BlockingGtkWaveRunner(version);
        ExternalToolHostSession host = ExternalToolHostSession.Create(profile, work, runner);
        ToolCenterHostSession wrapper = ToolCenterHostSession.CreateForTesting(host, "gtk-accepted-revision");
        ViewerLaunchPreview preview = new ViewerLaunchPreview("gtk-test", ViewerKind.GtkWave, executable,
            executableSha.ToLowerInvariant(), waveform, waveformBytes.Length, "VCD",
            "Read-only candidate waveform handoff; NOT RUN / UNQUALIFIED RTL verification.")
        {
            WaveformSha256 = Convert.ToHexString(SHA256.HashData(waveformBytes))
        };
        using CancellationTokenSource cancellation = new();
        try
        {
            Task<ViewerOpenResult> opening = wrapper.OpenGtkWaveAsync("gtk-accepted-revision", preview,
                cancellation.Token);
            Task completed = await Task.WhenAny(runner.OpenStarted.Task, opening.WaitAsync(TimeSpan.FromSeconds(5)));
            if (completed != runner.OpenStarted.Task)
            {
                ViewerOpenResult early = await opening;
                check(false, "GTKWave host lifetime fixture reached no open action: " + early.Status +
                    " / " + early.Diagnostic + " / fake calls=" + runner.Arguments.Count);
                return;
            }
            string? openToken = runner.OpenToken;
            if (cancelCallerToken) cancellation.Cancel();
            else wrapper.Dispose();
            ViewerOpenResult result = await opening.WaitAsync(TimeSpan.FromSeconds(5));
            bool tokenOpaque = openToken is not null &&
                System.Text.RegularExpressions.Regex.IsMatch(openToken, "\\A[0-9A-F]{64}\\z");
            bool passed = result.Status == ViewerStatus.Cancelled && runner.CancellationObserved &&
                runner.Arguments.Count == 2 && tokenOpaque;
            check(passed,
                (cancelCallerToken
                    ? "caller cancellation token cancels pending GTKWave handoff before runner completion"
                    : "disposing Tool Center session cancels pending GTKWave handoff before runner completion") +
                (passed ? string.Empty : $" · status={result.Status}, cancellation={runner.CancellationObserved}, calls={runner.Arguments.Count}, tokenShape={tokenOpaque}"));
        }
        finally
        {
            wrapper.Dispose();
        }
    }

    private static string HashFile(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

    private static StudioGraphSnapshot Graph() => new(StudioContractVersions.Graph, "graphviz-wrapper-test",
        "module:top", "Graphviz wrapper test", [new StudioGraphNode("module:top", "Top", StudioGraphNodeKind.Module),
            new StudioGraphNode("op:0", "Operation", StudioGraphNodeKind.Operation, "module:top")],
        [new StudioGraphEdge("edge:0", "module:top", "op:0", StudioGraphEdgeKind.Data)],
        Trust: StudioDocumentTrust.StructuralOnly, Notice: "Candidate layout only; no source or hardware proof.");

    private sealed record Fixture(ExternalToolProfile Profile, string DotExe,
        string PluginDirectory, string ConfigPath, string Identity);

    private sealed class FakeRunner(string versionOutput, string svgOutput) : IToolProcessRunner
    {
        public List<ToolLaunchSpec> Launches { get; } = [];
        public int Count => Launches.Count;
        public bool HangOnRender { get; init; }
        public bool RenderCancellationObserved { get; private set; }
        public TaskCompletionSource RenderStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<ToolProcessResult> RunAsync(ToolLaunchSpec launch, CancellationToken cancellationToken)
        {
            Launches.Add(launch);
            if (launch.Arguments.SequenceEqual(["-V"]))
                return new(0, Encoding.UTF8.GetBytes(versionOutput), [], false);
            if (!launch.Arguments.SequenceEqual(["-Tsvg"]))
                throw new InvalidDataException("Graphviz wrapper fake received non-fixed argv.");
            RenderStarted.TrySetResult();
            if (HangOnRender)
            {
                try { await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken); }
                catch (OperationCanceledException)
                {
                    RenderCancellationObserved = true;
                    throw;
                }
            }
            return new(0, Encoding.UTF8.GetBytes(svgOutput), [], false);
        }
    }

    private sealed class BlockingGtkWaveRunner(string version) : IToolProcessRunner
    {
        internal List<IReadOnlyList<string>> Arguments { get; } = [];
        internal TaskCompletionSource OpenStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal string? OpenToken { get; private set; }
        internal bool CancellationObserved { get; private set; }

        public async Task<ToolProcessResult> RunAsync(ToolLaunchSpec launch, CancellationToken cancellationToken)
        {
            Arguments.Add(launch.Arguments.ToArray());
            if (launch.Arguments.SequenceEqual(["--version"]))
                return new(0, Encoding.UTF8.GetBytes("GTKWave Analyzer v" + version + "\n"), [], false);
            if (launch.Arguments.Count == 2 && launch.Arguments[0] == "--open-token")
            {
                OpenToken = launch.Arguments[1];
                OpenStarted.TrySetResult();
                try { await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken); }
                catch (OperationCanceledException)
                {
                    CancellationObserved = true;
                    throw;
                }
            }
            throw new InvalidDataException("GTKWave lifetime fake received unexpected fixed arguments.");
        }
    }
}
