using System.Buffers;
using System.Diagnostics;
using System.Text;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.RtlSource;

/// <summary>Only data and positions. Render Text/line text as escaped UI text, never as HTML.</summary>
public sealed record RtlSourceLine(int Number, int Offset, int Length, string Text);
public sealed record RtlSourceToken(RtlTokenKind Kind, int Offset, int Length);
public sealed record RtlModuleBoundary(string Name, int StartLine, int? EndLine);
public sealed record RtlSourceDiagnostic(string Code, string Message, int? Line = null);
public sealed record RtlSearchHit(int Line, int Column, string LineText);

public enum RtlTokenKind
{
    Keyword, Identifier, EscapedIdentifier, Number, String, LineComment,
    BlockComment, Directive
}

/// <summary>
/// A bounded, immutable, candidate-only snapshot. It deliberately has no source-to-RTL links
/// and no API which can assert VerifiedEvidence from bytes, comments or metadata.
/// </summary>
public sealed class RtlSourceDocument
{
    private readonly string _text;

    internal RtlSourceDocument(string artifactId, string digest, long byteLength,
        string text, bool truncated, RtlSourceLine[] lines, RtlSourceToken[] tokens,
        RtlModuleBoundary[] modules, RtlSourceDiagnostic[] diagnostics)
    {
        ArtifactId = artifactId;
        ArtifactSha256 = digest;
        DeclaredByteLength = byteLength;
        _text = text;
        IsTruncated = truncated;
        Lines = Array.AsReadOnly(lines);
        Tokens = Array.AsReadOnly(tokens);
        Modules = Array.AsReadOnly(modules);
        Diagnostics = Array.AsReadOnly(diagnostics);
    }

    public string ArtifactId { get; }
    public string ArtifactSha256 { get; }
    public long DeclaredByteLength { get; }
    public string Origin => "CircuitWeave candidate SystemVerilog artifact";
    public StudioEvidenceStatus EvidenceStatus => StudioEvidenceStatus.NotRun;
    public string Qualification => "UNQUALIFIED";
    public string Notice => "CANDIDATE / NOT RUN / UNQUALIFIED. SHA-256 is byte integrity, not hardware equivalence. Lexical preview only.";
    public bool IsTruncated { get; }
    public string Text => _text;
    public IReadOnlyList<RtlSourceLine> Lines { get; }
    public IReadOnlyList<RtlSourceToken> Tokens { get; }
    public IReadOnlyList<RtlModuleBoundary> Modules { get; }
    public IReadOnlyList<RtlSourceDiagnostic> Diagnostics { get; }

    public RtlSourceLine? LineAt(int number) =>
        number > 0 && number <= Lines.Count ? Lines[number - 1] : null;

    public IReadOnlyList<RtlModuleBoundary> FindModules(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return Array.AsReadOnly(Modules.Where(m =>
            string.Equals(m.Name, name, StringComparison.Ordinal)).ToArray());
    }

    /// <summary>Literal, case-insensitive, bounded search; never interprets regex or markup.</summary>
    public IReadOnlyList<RtlSearchHit> Search(string query, int maxResults = 100,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.Length > 256 || query.Contains('\n') || query.Contains('\r') ||
            maxResults is < 1 or > 100)
            throw new ArgumentOutOfRangeException(nameof(query), "Search limits exceeded.");
        if (query.Length == 0) return Array.Empty<RtlSearchHit>();
        List<RtlSearchHit> found = new List<RtlSearchHit>();
        foreach (RtlSourceLine line in Lines)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int from = 0;
            while (from <= line.Text.Length - query.Length)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int offset = line.Text.IndexOf(query, from, StringComparison.OrdinalIgnoreCase);
                if (offset < 0) break;
                found.Add(new RtlSearchHit(line.Number, offset + 1, line.Text));
                if (found.Count == maxResults) return found.AsReadOnly();
                from = offset + Math.Max(1, query.Length);
            }
        }
        return found.AsReadOnly();
    }
}

public sealed record RtlSourceOpenResult(RtlSourceDocument? Document, string? Error)
{
    public bool Success => Document is not null && Error is null;
}

/// <summary>
/// Receives a stream from the consumer's already integrity-checked immutable artifact handle.
/// Never opens RelativePath, never runs provider/source code and never recomputes trust.
/// The caller must verify SHA-256 and length on that handle before invoking this adapter.
/// </summary>
public sealed class RtlSourcePreview
{
    public const int MaxPreviewBytes = 2 * 1024 * 1024;
    public const int MaxLines = 20_000;
    public const int MaxTokens = 100_000;
    public const long MaxDeclaredBytes = 32L * 1024 * 1024;
    private static readonly TimeSpan TimeBudget = TimeSpan.FromSeconds(5);

    public async Task<RtlSourceOpenResult> OpenAsync(StudioArtifactReference artifact,
        Stream verifiedImmutableStream, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(artifact);
        ArgumentNullException.ThrowIfNull(verifiedImmutableStream);
        cancellationToken.ThrowIfCancellationRequested();
        if (!IsValidReference(artifact))
            return new(null, "Only digest-and-size-qualified candidate SystemVerilog references are accepted.");
        if (!verifiedImmutableStream.CanRead || verifiedImmutableStream.CanWrite)
            return new(null, "An already-validated read-only stream is required.");

        using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeBudget);
        Stopwatch started = Stopwatch.StartNew();
        try
        {
            if (verifiedImmutableStream.CanSeek &&
                (verifiedImmutableStream.Position != 0 ||
                 verifiedImmutableStream.Length != artifact.ByteLength!.Value))
                return new(null, "Validated stream position/length does not match artifact.");
            int limit = artifact.ByteLength!.Value <= MaxPreviewBytes
                ? checked((int)artifact.ByteLength.Value + 1) : MaxPreviewBytes;
            using MemoryStream buffer = new MemoryStream(Math.Min(limit, MaxPreviewBytes));
            byte[] block = new byte[16 * 1024];
            while (buffer.Length < limit)
            {
                deadline.Token.ThrowIfCancellationRequested();
                int length = Math.Min(block.Length, limit - (int)buffer.Length);
                int read = await verifiedImmutableStream.ReadAsync(
                    block.AsMemory(0, length), deadline.Token).ConfigureAwait(false);
                if (read == 0) break;
                buffer.Write(block, 0, read);
            }
            // For <=2 MiB inputs consume the extra byte, so length lies fail closed even
            // when the supplied stream does not support seeking.
            if (artifact.ByteLength <= MaxPreviewBytes &&
                buffer.Length != artifact.ByteLength)
                return new(null, "Validated stream size differs from artifact reference.");
            if (artifact.ByteLength > MaxPreviewBytes &&
                buffer.Length != MaxPreviewBytes)
                return new(null, "Validated stream ended before the preview byte bound.");

            bool truncated = artifact.ByteLength > MaxPreviewBytes;
            Span<byte> bytes = buffer.GetBuffer().AsSpan(0, (int)buffer.Length);
            string text = DecodeUtf8(bytes, truncated);
            List<RtlSourceDiagnostic> diagnostics = new List<RtlSourceDiagnostic>();
            if (truncated)
                diagnostics.Add(new("RTL_BYTES_TRUNCATED", "Preview limited to 2 MiB; rest of artifact was not inspected."));
            RtlSourceLine[] lines = BuildLineIndex(ref text, ref truncated, diagnostics, deadline.Token);
            RtlLexicalResult syntax = RtlSyntaxLexer.Scan(text, lines, diagnostics, started, TimeBudget,
                deadline.Token);
            if (started.Elapsed > TimeBudget)
                return new(null, "RTL preview time budget exceeded.");
            RtlSourceDocument doc = new RtlSourceDocument(artifact.Id, artifact.Sha256!, artifact.ByteLength.Value,
                text, truncated || syntax.IsTruncated, lines, syntax.Tokens, syntax.Modules,
                diagnostics.ToArray());
            return new(doc, null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return new(null, "RTL preview time budget exceeded.");
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or
            UnauthorizedAccessException or InvalidDataException or ArgumentException or TimeoutException)
        {
            return new(null, "RTL preview rejected: " + ex.Message);
        }
    }

    private static string DecodeUtf8(ReadOnlySpan<byte> bytes, bool truncated)
    {
        int position = 0;
        while (position < bytes.Length)
        {
            OperationStatus status = Rune.DecodeFromUtf8(bytes[position..], out _, out int consumed);
            if (status == OperationStatus.Done)
            {
                position += consumed;
                continue;
            }
            if (status == OperationStatus.NeedMoreData && truncated)
                break; // An incomplete terminal code point only, not arbitrary malformed input.
            throw new InvalidDataException("Invalid UTF-8 (no replacement characters permitted).");
        }
        string result = Encoding.UTF8.GetString(bytes[..position]);
        return result.Length > 0 && result[0] == '\uFEFF' ? result[1..] : result;
    }

    private static RtlSourceLine[] BuildLineIndex(ref string text, ref bool truncated,
        List<RtlSourceDiagnostic> diagnostics, CancellationToken cancellationToken)
    {
        List<RtlSourceLine> lines = new List<RtlSourceLine>(Math.Min(MaxLines, 256));
        int offset = 0;
        while (offset <= text.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (lines.Count == MaxLines)
            {
                text = text[..offset];
                truncated = true;
                diagnostics.Add(new("RTL_LINES_TRUNCATED", "Preview limited to 20,000 lines."));
                break;
            }
            int end = offset;
            while (end < text.Length && text[end] is not ('\r' or '\n'))
                end++;
            lines.Add(new RtlSourceLine(lines.Count + 1, offset, end - offset,
                text.Substring(offset, end - offset)));
            if (end == text.Length) break;
            offset = end + (text[end] == '\r' && end + 1 < text.Length &&
                text[end + 1] == '\n' ? 2 : 1);
        }
        return lines.ToArray();
    }

    private static bool IsValidReference(StudioArtifactReference artifact)
    {
        if (artifact.Kind != StudioArtifactKind.SystemVerilog ||
            artifact.Id is not { Length: >= 1 and <= 128 } ||
            !artifact.Id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_') ||
            artifact.Sha256 is not { Length: 64 } ||
            !artifact.Sha256.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f') ||
            artifact.ByteLength is null or < 0 or > MaxDeclaredBytes)
            return false;

        string path = artifact.RelativePath;
        if (string.IsNullOrWhiteSpace(path) || path.Length > 512 ||
            path.StartsWith('/') || path.Contains('\\') || path.Contains(':') ||
            path.Contains("//") ||
            !path.EndsWith(".sv", StringComparison.OrdinalIgnoreCase) &&
            !path.EndsWith(".v", StringComparison.OrdinalIgnoreCase) ||
            !path.All(c => char.IsAsciiLetterOrDigit(c) || c is '/' or '.' or '_' or '-'))
            return false;
        return path.Split('/').All(segment => segment.Length > 0 && segment is not ("." or ".."));
    }
}
