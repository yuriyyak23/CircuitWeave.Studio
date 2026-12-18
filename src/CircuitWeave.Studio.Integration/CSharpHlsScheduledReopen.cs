using System.Buffers.Binary;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CircuitWeave.Studio.Integration;

/// <summary>Bounded codec for bundles held by Studio's trusted local recovery store.</summary>
public static class CSharpHlsScheduledReopen
{
    public const string Schema = "circuitweave.studio.scheduled-reopen/v1";
    private const int MaximumMetadataBytes = 16 * 1024;
    private const int MaximumScheduleBytes = 1024 * 1024;
    private const long MaximumBundleLength = sizeof(uint) + MaximumMetadataBytes +
        StudioCSharpHlsRequestCaptureScope.MaximumRequestBytes + MaximumScheduleBytes +
        CSharpHlsTransitionResultReader.MaximumStdoutBytes;

    private sealed record Metadata(string schema, string requestSha256, string captureSha256,
        string producerImageSha256, string producerSourceSnapshotSha256, string scheduleSha256,
        bool emitRtl, int exitCode, string stdoutSha256, string manifestSha256,
        int requestLength, int scheduleLength, int responseLength);

    private static readonly JsonSerializerOptions MetadataOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        AllowDuplicateProperties = false,
        MaxDepth = 4
    };

    public static async Task WriteAsync(Stream destination,
        ReadOnlyMemory<byte> request, string requestSha256, string captureSha256,
        string imageSha256, string sourceSha256, ReadOnlyMemory<byte> schedule,
        string scheduleSha256, bool emitRtl, int exitCode, ReadOnlyMemory<byte> response,
        string stdoutSha256, string manifestSha256, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(destination);
        cancellationToken.ThrowIfCancellationRequested();
        if (!destination.CanWrite || !destination.CanSeek)
            throw new ArgumentException("Recovery destination must be writable and seekable.", nameof(destination));
        ValidateLengths(request.Length, schedule.Length, response.Length);
        ValidateDigests(requestSha256, captureSha256, imageSha256, sourceSha256,
            scheduleSha256, stdoutSha256, manifestSha256);
        ValidatePayloadDigest(request.Span, requestSha256);
        ValidatePayloadDigest(schedule.Span, scheduleSha256);
        _ = new CSharpHlsScheduledPublication(request, requestSha256, captureSha256, imageSha256,
            sourceSha256, schedule, scheduleSha256, emitRtl, exitCode, response, stdoutSha256, manifestSha256);
        byte[] metadata = JsonSerializer.SerializeToUtf8Bytes(new Metadata(Schema, Normalize(requestSha256),
            Normalize(captureSha256), Normalize(imageSha256), Normalize(sourceSha256), Normalize(scheduleSha256),
            emitRtl, exitCode, Normalize(stdoutSha256), Normalize(manifestSha256),
            request.Length, schedule.Length, response.Length), MetadataOptions);
        if (metadata.Length is < 1 or > MaximumMetadataBytes)
            throw new InvalidDataException("Recovery metadata exceeds its byte bound.");

        cancellationToken.ThrowIfCancellationRequested();
        destination.Position = 0;
        destination.SetLength(0);
        byte[] header = new byte[sizeof(uint)];
        BinaryPrimitives.WriteUInt32LittleEndian(header, checked((uint)metadata.Length));
        await destination.WriteAsync(header, cancellationToken).ConfigureAwait(false);
        await destination.WriteAsync(metadata, cancellationToken).ConfigureAwait(false);
        await destination.WriteAsync(request, cancellationToken).ConfigureAwait(false);
        await destination.WriteAsync(schedule, cancellationToken).ConfigureAwait(false);
        await destination.WriteAsync(response, cancellationToken).ConfigureAwait(false);
        await destination.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    public static async Task<CSharpHlsScheduledPublication> ReadAsync(Stream source,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        cancellationToken.ThrowIfCancellationRequested();
        if (!source.CanRead || !source.CanSeek || source.Length < sizeof(uint) + 1 ||
            source.Length > MaximumBundleLength || source.Position != 0)
            throw new InvalidDataException("Recovery bundle is unavailable or truncated.");
        byte[] header = new byte[sizeof(uint)];
        await source.ReadExactlyAsync(header, cancellationToken).ConfigureAwait(false);
        uint metadataLength = BinaryPrimitives.ReadUInt32LittleEndian(header);
        if (metadataLength is 0 or > MaximumMetadataBytes)
            throw new InvalidDataException("Recovery metadata length is outside its byte bound.");
        byte[] metadataBytes = new byte[metadataLength];
        await source.ReadExactlyAsync(metadataBytes, cancellationToken).ConfigureAwait(false);
        Metadata metadata;
        try
        {
            metadata = JsonSerializer.Deserialize<Metadata>(metadataBytes, MetadataOptions)
                ?? throw new InvalidDataException("Recovery metadata is empty.");
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("Recovery metadata schema is invalid.", ex);
        }
        if (metadata.schema != Schema || metadata.exitCode != 0)
            throw new InvalidDataException("Recovery metadata identity is invalid.");
        ValidateLengths(metadata.requestLength, metadata.scheduleLength, metadata.responseLength);
        ValidateDigests(metadata.requestSha256, metadata.captureSha256, metadata.producerImageSha256,
            metadata.producerSourceSnapshotSha256, metadata.scheduleSha256, metadata.stdoutSha256, metadata.manifestSha256);
        long expectedLength = sizeof(uint) + metadataLength + (long)metadata.requestLength +
            metadata.scheduleLength + metadata.responseLength;
        if (source.Length != expectedLength)
            throw new InvalidDataException("Recovery payload lengths differ from the exact bundle length.");

        byte[] request = new byte[metadata.requestLength];
        byte[] schedule = new byte[metadata.scheduleLength];
        byte[] response = new byte[metadata.responseLength];
        await source.ReadExactlyAsync(request, cancellationToken).ConfigureAwait(false);
        await source.ReadExactlyAsync(schedule, cancellationToken).ConfigureAwait(false);
        await source.ReadExactlyAsync(response, cancellationToken).ConfigureAwait(false);
        if (source.ReadByte() != -1)
            throw new InvalidDataException("Recovery bundle has trailing bytes.");
        // The publication constructor validates all three payload pins before use.
        cancellationToken.ThrowIfCancellationRequested();
        return new CSharpHlsScheduledPublication(request, metadata.requestSha256, metadata.captureSha256,
            metadata.producerImageSha256, metadata.producerSourceSnapshotSha256, schedule,
            metadata.scheduleSha256, metadata.emitRtl, metadata.exitCode, response,
            metadata.stdoutSha256, metadata.manifestSha256);
    }

    private static void ValidateLengths(int request, int schedule, int response)
    {
        if (request is < 1 or > StudioCSharpHlsRequestCaptureScope.MaximumRequestBytes ||
            schedule is < 1 or > MaximumScheduleBytes ||
            response is < 1 or > CSharpHlsTransitionResultReader.MaximumStdoutBytes)
            throw new InvalidDataException("Recovery payload length is outside its supported bound.");
    }

    private static void ValidateDigests(params string[] digests)
    {
        if (digests.Any(value => value is not { Length: 64 } || !value.All(Uri.IsHexDigit)))
            throw new InvalidDataException("Recovery metadata contains an invalid digest.");
    }

    private static void ValidatePayloadDigest(ReadOnlySpan<byte> bytes, string expected)
    {
        string actual = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes));
        if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Recovery payload differs from its digest.");
    }

    private static string Normalize(string digest) => digest.ToLowerInvariant();
}
