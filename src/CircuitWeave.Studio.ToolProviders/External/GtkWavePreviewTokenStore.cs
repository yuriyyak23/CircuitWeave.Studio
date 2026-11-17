using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using CircuitWeave.Studio.WaveformViewers;

namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>Bounded, expiring, one-use host mapping from opaque argv token to an approved preview.</summary>
internal sealed class GtkWavePreviewTokenStore(TimeProvider? timeProvider = null)
{
    private const int MaximumEntries = 32;
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(2);
    private readonly TimeProvider _time = timeProvider ?? TimeProvider.System;
    private readonly ConcurrentDictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    private readonly object _capacityLock = new();

    public string Register(ViewerLaunchPreview preview, string expectedExecutablePath, string expectedExecutableSha256)
    {
        ArgumentNullException.ThrowIfNull(preview);
        if (preview.Viewer != ViewerKind.GtkWave ||
            !SafeToolPaths.Equal(SafeToolPaths.RequireCanonicalAbsolute(preview.ExecutablePath),
                SafeToolPaths.RequireCanonicalAbsolute(expectedExecutablePath)) ||
            !string.Equals(preview.ExecutableSha256, expectedExecutableSha256, StringComparison.OrdinalIgnoreCase) ||
            !Regex.IsMatch(preview.WaveformSha256, "\\A[0-9a-fA-F]{64}\\z", RegexOptions.CultureInvariant) ||
            preview.WaveformBytes <= 0 || preview.WaveformBytes > 8L * 1024 * 1024 * 1024)
            throw new InvalidDataException("Invalid GTKWave preview token payload.");
        lock (_capacityLock)
        {
            PruneExpired();
            if (_entries.Count >= MaximumEntries)
                throw new InvalidOperationException("GTKWave preview token capacity is full.");
            for (int attempt = 0; attempt < 4; attempt++)
            {
                string token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
                if (_entries.TryAdd(token, new Entry(preview, _time.GetUtcNow().Add(Lifetime)))) return token;
            }
        }
        throw new InvalidOperationException("Could not allocate a GTKWave preview token.");
    }

    public bool TryConsume(string token, out ViewerLaunchPreview? preview)
    {
        preview = null;
        if (string.IsNullOrEmpty(token) ||
            !Regex.IsMatch(token, "\\A[0-9A-F]{64}\\z", RegexOptions.CultureInvariant) ||
            !_entries.TryRemove(token, out Entry? entry) || entry.Expires <= _time.GetUtcNow())
            return false;
        preview = entry.Preview;
        return true;
    }

    public void Revoke(string token)
    {
        if (!string.IsNullOrEmpty(token)) _entries.TryRemove(token, out _);
    }

    private void PruneExpired()
    {
        DateTimeOffset now = _time.GetUtcNow();
        foreach ((string token, Entry entry) in _entries)
            if (entry.Expires <= now) _entries.TryRemove(token, out _);
    }

    private sealed record Entry(ViewerLaunchPreview Preview, DateTimeOffset Expires);
}
