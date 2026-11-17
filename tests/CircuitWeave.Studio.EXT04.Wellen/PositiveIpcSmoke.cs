// SPDX-License-Identifier: GPL-3.0-only
using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using CircuitWeave.Studio.Traces.External;
using CircuitWeave.Studio.Traces.External.Wellen;

/// <summary>
/// A bounded deterministic in-memory native peer. It extracts the *actual* request nonce
/// from the outgoing IPC frame before returning the corresponding synthetic native frame.
/// No native binary is started by these tests.
/// </summary>
internal static class PositiveIpcSmoke
{
    private const string Hash = "aabbccdd00112233445566778899aabbccdd00112233445566778899aabbccdd";

    public static async Task RunAsync()
    {
        var source = new List<string> { "top.clk", "top.alias" };
        var request = new ExternalWaveformQuery(Hash, source, 0, 8, 8, null);
        await WithReplyAsync(request, nonce =>
        {
            // The original caller list may change after the request was submitted.
            // IPC and response validation must use the frozen snapshot, not this list.
            source.Clear();
            source.Add("top.injected");
            return Page(nonce);
        }, page =>
        {
            Check(page.Transitions.Count == 8, "valid nonce-bound waveform page accepted");
            Check(page.Transitions.Select(t => t.FourStateValue).Distinct()
                    .OrderBy(x => x).SequenceEqual(new[] { "0", "1", "X", "Z" }),
                "all four signal states retained");
            Check(page.Transitions.Count(x => x.SignalId == "top.alias") == 4,
                "distinct alias names retained");
            Check(page.Timebase?.Factor == 10 && page.Timebase.Unit == "PicoSeconds",
                "exact timescale retained");
            Check(page.ContinuationToken is null && page.ReaderVersion == "wellen/0.25.6",
                "no fabricated continuation");
        });

        var bmp = "top.\uE000";
        var supplementary = "top.\U00010000";
        var unicodeRequest = new ExternalWaveformQuery(Hash, [supplementary, bmp], 0, 8, 8, null);
        string UnicodePage(string nonce, bool reverse) => JsonSerializer.Serialize(new
        {
            protocol_version = 1, request_id = nonce, status = "ok", waveform_sha256 = Hash,
            reader_version = "wellen/0.25.6", timebase = new { factor = 1, unit = "NanoSeconds" },
            transitions = (reverse ? new[] { supplementary, bmp } : new[] { bmp, supplementary })
                .Select(name => new { signal_id = name, tick = 0, value = "1" }).ToArray(),
            continuation_token = (string?)null, error = (string?)null
        });
        await WithReplyAsync(unicodeRequest, nonce => UnicodePage(nonce, false), page =>
            Check(page.Transitions.Select(x => x.SignalId).SequenceEqual(new[] { bmp, supplementary }),
                "Rust UTF-8 ordering retained across BMP and supplementary code points"));
        try
        {
            await WithReplyAsync(unicodeRequest, nonce => UnicodePage(nonce, true), _ => { });
            throw new InvalidOperationException("Reverse UTF-8 order was accepted.");
        }
        catch (InvalidDataException) { Console.WriteLine("REJECTED: reverse Unicode signal order"); }
        try
        {
            await WithReplyAsync(unicodeRequest with { SignalIds = ["top.\uD800"] }, Page, _ => { });
            throw new InvalidOperationException("Invalid Unicode signal name was accepted.");
        }
        catch (ArgumentException) { Console.WriteLine("REJECTED: unpaired UTF-16 surrogate"); }

        await MustRejectAsync(nonce => Page(nonce).Replace(
            "\"protocol_version\":1,", "\"protocol_version\":1,\"protocol_version\":1,"),
            "duplicate root member");
        await MustRejectAsync(nonce => Page(nonce).Replace(
            "\"factor\":10,", "\"factor\":10,\"factor\":10,"),
            "duplicate timebase member");
        await MustRejectAsync(nonce => Page(nonce).Replace(
            "\"tick\":0,", "\"tick\":0,\"tick\":0,"),
            "duplicate transition member");
        await MustRejectAsync(nonce => Page(nonce).Replace(
            "\"timebase\":", "\"unknown\":false,\"timebase\":"),
            "unknown protocol member");
        await MustRejectAsync(nonce => Page(nonce).Replace(
            "\"continuation_token\":null", "\"continuation_token\":\"forged\""),
            "unapproved continuation cursor");
        await MustRejectAsync(nonce => Page(nonce).Replace(
            "\"value\":\"X\"", "\"value\":\"U\""),
            "nine-state value refused");
        await MustRejectAsync(nonce => Page(nonce).Replace(
            "\"request_id\":\"" + nonce + "\"", "\"request_id\":\"" + new string('0', 32) + "\""),
            "foreign nonce refused");
        await MustRejectAsync(nonce => Page(nonce).Replace(
            "\"waveform_sha256\":\"" + Hash + "\"", "\"waveform_sha256\":\"" + new string('0', 64) + "\""),
            "unbound response digest refused");
        await MustRejectAsync(nonce => Page(nonce).Replace(
            "\"reader_version\":\"wellen/0.25.6\"", "\"reader_version\":\"wellen/0.0.0\""),
            "wrong native bridge version refused");
        await MustRejectAsync(nonce => Page(nonce).Replace(
            "\"status\":\"ok\"", "\"status\":\"unknown\""),
            "unknown response status refused");
        await MustRejectAsync(nonce => Page(nonce).Replace(
            "\"error\":null", "\"error\":\"parser failed\""),
            "contradictory successful response refused");
        foreach (var diagnostic in new[] { "bad\u202Estatus", new string('a', 260) + "\u2066hidden" })
        {
            try
            {
                await WithReplyAsync(new ExternalWaveformQuery(Hash, ["top.clk"], 0, 8, 8, null), nonce =>
                    Page(nonce).Replace("\"status\":\"ok\"", "\"status\":\"error\"")
                        .Replace("\"error\":null", "\"error\":" + JsonSerializer.Serialize(diagnostic)), _ => { });
                throw new InvalidOperationException("Unsafe diagnostic was accepted.");
            }
            catch (InvalidDataException ex) when (ex.Message.Contains("unsafe diagnostic text", StringComparison.Ordinal))
            { Console.WriteLine("REJECTED: native diagnostic display controls"); }
        }
        // Cancellation after emitting a frame invalidates this IPC session permanently.
        using (var sent = new MemoryStream())
        using (var receiver = new CancellationReadStream())
        using (var backend = new WellenIpcQueryBackend(sent, receiver,
                   Path.Combine(Path.GetTempPath(), "ext04-pinned.vcd"), Hash))
        using (var cancellation = new CancellationTokenSource())
        {
            var inFlight = backend.QueryAsync(
                new ExternalWaveformQuery(Hash, ["top.clk"], 0, 8, 8, null),
                cancellation.Token);
            cancellation.Cancel();
            try
            {
                await inFlight;
                throw new InvalidOperationException("In-flight IPC cancellation was not enforced.");
            }
            catch (OperationCanceledException) { }
            Check(sent.Length > 0, "in-flight cancellation exercised an emitted frame");
            try
            {
                await backend.QueryAsync(
                    new ExternalWaveformQuery(Hash, ["top.clk"], 0, 8, 8, null),
                    CancellationToken.None);
                throw new InvalidOperationException("Poisoned session was reused.");
            }
            catch (InvalidOperationException ex) when (
                ex.Message.Contains("invalidated", StringComparison.Ordinal))
            {
                Console.WriteLine("REJECTED: poisoned session reuse after cancellation");
            }
        }

        Console.WriteLine("EXT04 nonce-bound positive, alias, four-state and strict JSON cases PASS.");
    }

    private static async Task MustRejectAsync(Func<string, string> replyFactory, string scenario)
    {
        var request = new ExternalWaveformQuery(Hash, ["top.clk", "top.alias"], 0, 8, 8, null);
        try
        {
            await WithReplyAsync(request, replyFactory, _ => { });
            throw new InvalidOperationException("Unexpected acceptance: " + scenario);
        }
        catch (InvalidDataException)
        {
            Console.WriteLine("REJECTED: " + scenario);
        }
    }

    private static async Task WithReplyAsync(ExternalWaveformQuery request,
        Func<string, string> replyFactory, Action<ExternalWaveformPage> assertion)
    {
        using var sent = new MemoryStream();
        using var received = new DynamicReplyStream(sent, replyFactory);
        using var backend = new WellenIpcQueryBackend(sent, received,
            Path.Combine(Path.GetTempPath(), "ext04-pinned.vcd"), Hash);
        var page = await backend.QueryAsync(request, CancellationToken.None);
        assertion(page);
    }

    private static string Page(string requestId)
    {
        string[] names = ["top.clk", "top.alias"];
        var changes = (from tick in new ulong[] { 0, 5, 7, 8 }
                       from name in names.OrderBy(x => x, StringComparer.Ordinal)
                       select new
                       {
                           signal_id = name,
                           tick,
                           value = tick switch { 0 => "X", 5 => "1", 7 => "0", _ => "Z" }
                       }).ToArray();
        return JsonSerializer.Serialize(new
        {
            protocol_version = 1,
            request_id = requestId,
            status = "ok",
            waveform_sha256 = Hash,
            reader_version = "wellen/0.25.6",
            timebase = new { factor = 10, unit = "PicoSeconds" },
            transitions = changes,
            continuation_token = (string?)null,
            error = (string?)null
        });
    }

    private static void Check(bool condition, string scenario)
    {
        if (!condition) throw new InvalidOperationException("EXT04: " + scenario);
    }

    private sealed class CancellationReadStream : Stream
    {
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer,
            CancellationToken cancellationToken = default)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return 0;
        }
        public override int Read(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException();
        public override void Flush() => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) =>
            throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException();
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }
    }

    private sealed class DynamicReplyStream(MemoryStream request,
        Func<string, string> replyFactory) : Stream
    {
        private MemoryStream? _reply;

        public override async ValueTask<int> ReadAsync(Memory<byte> destination,
            CancellationToken cancellationToken = default)
        {
            if (_reply is null)
            {
                // The backend has already written the complete request when it reads.
                if (request.Length < 5 || request.Length > 32772)
                    throw new InvalidDataException("Request was not framed correctly.");
                var bytes = request.ToArray();
                int length = checked((int)BinaryPrimitives.ReadUInt32LittleEndian(bytes));
                if (length != bytes.Length - 4)
                    throw new InvalidDataException("Request frame length mismatch.");
                using var doc = JsonDocument.Parse(bytes.AsMemory(4));
                string nonce = doc.RootElement.GetProperty("request_id").GetString()!;
                var payload = Encoding.UTF8.GetBytes(replyFactory(nonce));
                if (payload.Length > WellenIpcQueryBackend.MaxFrameBytes)
                    throw new InvalidDataException("Fixture response frame overflow.");
                var frame = new byte[payload.Length + 4];
                BinaryPrimitives.WriteUInt32LittleEndian(frame, (uint)payload.Length);
                payload.CopyTo(frame.AsSpan(4));
                _reply = new MemoryStream(frame, writable: false);
            }
            return await _reply.ReadAsync(destination, cancellationToken);
        }

        public override int Read(byte[] buffer, int offset, int count) =>
            ReadAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();

        public override void Flush() => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) =>
            throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException();
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _reply?.Dispose();
            base.Dispose(disposing);
        }
    }
}
