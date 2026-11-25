using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.RtlSource.External;
using CircuitWeave.Studio.RtlSource.External.Lsp;
using CircuitWeave.Studio.ToolProviders;
using CircuitWeave.Studio.ToolProviders.External;

// Test-only byte tap. Output contains only booleans, never the server payload.
internal static class SlangUriProbe
{
    public static async Task VerifyBlockedAsync(string executable, string sha)
    {
        var root = Directory.CreateTempSubdirectory("cw-slang-blocked-");
        var source = Path.Combine(root.FullName, "top.sv");
        try
        {
            await File.WriteAllTextAsync(source, "module top; endmodule\n");
            try
            {
                await SlangLiveWorkspace.OpenAsync(executable, "0.3.1+2ad996f", sha, root.FullName,
                    ["top.sv"], "top", [], new Dictionary<string, string>(), true);
                throw new Exception("Live session bypassed the block.");
            }
            catch (InvalidDataException ex) when (ex.Message.Contains("outside the selected stage", StringComparison.OrdinalIgnoreCase)) { }
            using var stage = await SlangSourceStage.CreateAsync(root.FullName, ["top.sv"], "top", [], new Dictionary<string, string>());
            var action = new ApprovedToolAction("definition", "studio.tools.language", [], TimeSpan.FromSeconds(20), duplex: true);
            var provider = new ApprovedToolProvider("slang-server", "0.3.1+2ad996f", sha,
                Path.GetDirectoryName(executable)!, executable, stage.Root, [action]);
            var bridge = new ApprovedToolBridge(new ApprovedToolRegistry([provider]), duplexRunner: new WindowsSlangAppContainerRunner());
            var request = stage.CreateAppContainerInputManifest().Bind(
                new StudioToolRequest("slang-server", [], stage.Root, TimeSpan.FromSeconds(20)));
            var origin = new HdlExternalLocation("top.sv", 1, 8, null, stage.Workspace.Source.SnapshotDigest) { DocumentVersion = 1 };
            bridge.ApprovalGate.ApproveOnce(request, "definition", "studio.tools.language");
            var result = await new SlangDefinitionSession(bridge.Executor, stage, "0.3.1+2ad996f", sha,
                new string('a', 64)).NavigateAsync(request, origin, false);
            if (result.Receipt.Status != ToolRunStatus.Blocked || result.Locations.Count != 0)
                throw new Exception("Approved direct session bypassed the block.");
            Console.WriteLine("PASS persistent and direct approved slang-server sessions are blocked before execution");
        }
        finally { File.Delete(source); root.Delete(); }
    }
    public static async Task RunAsync(string executable, string sha)
    {
        var root = Directory.CreateTempSubdirectory("cw-slang-uri-probe-");
        var source = Path.Combine(root.FullName, "top.sv");
        try
        {
            await File.WriteAllTextAsync(source, "`include \"C:/Windows/win.ini\"\nmodule top; endmodule\n");
            using var stage = await SlangSourceStage.CreateAsync(root.FullName, ["top.sv"], "top", [], new Dictionary<string, string>());
            var action = new ApprovedToolAction("definition", "studio.tools.language", [], TimeSpan.FromSeconds(20), duplex: true);
            var provider = new ApprovedToolProvider("slang-server", "0.3.1+2ad996f", sha,
                Path.GetDirectoryName(executable)!, executable, stage.Root, [action]);
            var tap = new TapRunner();
            var bridge = new ApprovedToolBridge(new ApprovedToolRegistry([provider]), duplexRunner: tap);
            var request = stage.CreateAppContainerInputManifest().Bind(
                new StudioToolRequest("slang-server", [], stage.Root, TimeSpan.FromSeconds(20)));
            var origin = new HdlExternalLocation("top.sv", 2, 8, null, stage.Workspace.Source.SnapshotDigest) { DocumentVersion = 1 };
            bridge.ApprovalGate.ApproveOnce(request, "definition", "studio.tools.language");
            var result = await new SlangDefinitionSession(bridge.Executor, stage, "0.3.1+2ad996f", sha,
                new string('a', 64)).NavigateAsync(request, origin, false);
            var bytes = tap.Captured.ToArray();
            using var capture = new MemoryStream(bytes);
            var frames = new BoundedLspWire(capture, Stream.Null, TimeSpan.FromSeconds(2));
            bool externalDiagnostic = false;
            while (capture.Position < capture.Length)
            {
                using var frame = await frames.ReadAsync(CancellationToken.None);
                var json = frame.RootElement;
                if (json.TryGetProperty("method", out var method) && method.GetString() == "textDocument/publishDiagnostics" &&
                    json.TryGetProperty("params", out var parameters) && parameters.TryGetProperty("uri", out var uri) &&
                    Uri.TryCreate(uri.GetString(), UriKind.Absolute, out var parsed) && parsed.IsFile &&
                    string.Equals(parsed.LocalPath, @"C:\Windows\win.ini", StringComparison.OrdinalIgnoreCase) &&
                    parameters.TryGetProperty("diagnostics", out var diagnostics) && diagnostics.GetArrayLength() > 0)
                    externalDiagnostic = true;
            }
            Console.WriteLine("Server published diagnostics for outside win.ini=" + externalDiagnostic +
                "; client status=" + result.Receipt.Status + "; locations=" + result.Locations.Count);
            if (!externalDiagnostic || result.Receipt.Status != ToolRunStatus.Blocked || result.Locations.Count != 0)
                throw new InvalidDataException("Unpinned server response was not rejected.");
        }
        finally { File.Delete(source); root.Delete(); }
    }

    private sealed class TapRunner : IConfinedDuplexToolRunner
    {
        public MemoryStream Captured { get; } = new();
        public Task RunAsync(ToolLaunchSpec launch, Func<Stream, Stream, CancellationToken, Task> session, CancellationToken token) =>
            new WindowsSlangAppContainerRunner().RunAsync(launch,
                (output, input, ct) => session(new TapStream(output, Captured), input, ct), token);
    }

    private sealed class TapStream(Stream inner, MemoryStream capture) : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count)
        { var n = inner.Read(buffer, offset, count); Record(buffer.AsSpan(offset, n)); return n; }
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default)
        { var n = await inner.ReadAsync(buffer, token); Record(buffer.Span[..n]); return n; }
        private void Record(ReadOnlySpan<byte> data)
        {
            if (capture.Length + data.Length > 2 * 1024 * 1024) throw new InvalidDataException("Probe capture limit exceeded.");
            capture.Write(data);
        }
        public override void Flush() => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
