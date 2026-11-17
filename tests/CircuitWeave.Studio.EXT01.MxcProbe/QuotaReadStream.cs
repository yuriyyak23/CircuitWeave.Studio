// Cumulative output quota for the research runner, not a production broker.
internal sealed class QuotaReadStream(Stream inner, int limit) : Stream
{
    private long total;
    private bool poisoned;
    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (poisoned) throw new InvalidDataException("Output stream is poisoned.");
        var count = await inner.ReadAsync(buffer, cancellationToken);
        total += count;
        if (total > limit) { poisoned = true; throw new InvalidDataException("MXC stdout quota exceeded."); }
        return count;
    }

    public override int Read(byte[] buffer, int offset, int count) =>
        ReadAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();
    public override void Flush() => throw new NotSupportedException();
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
