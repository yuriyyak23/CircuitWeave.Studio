namespace CircuitWeave.Studio.SnapshotIndex;

public sealed record SnapshotCacheTelemetry(
    long Hits, long Misses, long Evictions, long ResidentBytes, int EntryCount);

/// <summary>
/// Bounded in-memory cache of already-validated immutable structural indexes.
/// A hash bucket match is never sufficient: full identities and payloads are
/// compared to guard against accidental or simulated key/hash collisions.
/// No disk persistence, no evidence/proof restoration.
/// </summary>
public sealed class SnapshotLruCache
{
    private readonly long _maxBytes;
    private readonly Func<SnapshotMetadataIndex, string> _bucketSelector;
    private readonly LinkedList<SnapshotMetadataIndex> _lru = new();
    private readonly Dictionary<string, List<LinkedListNode<SnapshotMetadataIndex>>> _buckets =
        new(StringComparer.Ordinal);
    private long _bytes, _hits, _misses, _evictions;
    private readonly object _sync = new();

    public SnapshotLruCache(long maxBytes) : this(maxBytes, null) { }

    // Test-only: force all digest buckets to collide without disabling real SHA checks.
    internal SnapshotLruCache(long maxBytes, Func<SnapshotMetadataIndex, string>? bucketSelector)
    {
        if (maxBytes < 512 || maxBytes > 1L << 32)
            throw new ArgumentOutOfRangeException(nameof(maxBytes));
        _maxBytes = maxBytes;
        _bucketSelector = bucketSelector ?? (index => index.CacheDigest);
    }

    public SnapshotCacheTelemetry Telemetry
    {
        get
        {
            lock (_sync) return new(_hits, _misses, _evictions, _bytes, _lru.Count);
        }
    }

    /// <summary>
    /// Call only after SnapshotIndexReader has revalidated files (or after a
    /// trusted in-memory accepted-session Build). Cache is never an admission gate.
    /// </summary>
    public SnapshotMetadataIndex Remember(SnapshotMetadataIndex candidate)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        var bucket = _bucketSelector(candidate);
        if (string.IsNullOrEmpty(bucket)) throw new ArgumentException("Empty cache bucket.");
        lock (_sync)
        {
            if (_buckets.TryGetValue(bucket, out var existing))
            {
                foreach (var node in existing)
                {
                    if (!Same(node.Value, candidate)) continue;
                    _hits++;
                    _lru.Remove(node);
                    _lru.AddFirst(node);
                    return node.Value;
                }
            }
            _misses++;
            if (candidate.EstimatedBytes > _maxBytes) return candidate;
            while (_lru.Count != 0 && _bytes > _maxBytes - candidate.EstimatedBytes)
                EvictOldest();
            var inserted = _lru.AddFirst(candidate);
            if (!_buckets.TryGetValue(bucket, out var list))
                _buckets.Add(bucket, list = []);
            list.Add(inserted);
            _bytes += candidate.EstimatedBytes;
            return candidate;
        }
    }

    /// <summary>Clear on explicit workspace invalidation; never resurrect previous trust.</summary>
    public void Invalidate()
    {
        lock (_sync)
        {
            _lru.Clear();
            _buckets.Clear();
            _bytes = 0;
        }
    }

    private void EvictOldest()
    {
        var last = _lru.Last!;
        _lru.RemoveLast();
        var bucket = _bucketSelector(last.Value);
        var entries = _buckets[bucket];
        entries.Remove(last);
        if (entries.Count == 0) _buckets.Remove(bucket);
        _bytes -= last.Value.EstimatedBytes;
        _evictions++;
    }

    private static bool Same(SnapshotMetadataIndex a, SnapshotMetadataIndex b)
    {
        if (a.SchemaVersion != b.SchemaVersion ||
            a.ProjectId != b.ProjectId || a.ManifestId != b.ManifestId ||
            a.GraphSnapshotId != b.GraphSnapshotId || a.GraphDigest != b.GraphDigest ||
            a.CacheDigest != b.CacheDigest ||
            a.Build.SchemaVersion != b.Build.SchemaVersion ||
            a.Build.BuildId != b.Build.BuildId ||
            a.Build.TargetName != b.Build.TargetName ||
            a.Build.TargetFamily != b.Build.TargetFamily ||
            a.Build.BackendId != b.Build.BackendId ||
            a.Build.SourceDigest != b.Build.SourceDigest ||
            a.Build.BindingsLockDigest != b.Build.BindingsLockDigest ||
            a.Build.ToolchainDigest != b.Build.ToolchainDigest ||
            !a.Build.DeclaredSourceIdentities.SequenceEqual(b.Build.DeclaredSourceIdentities,
                StringComparer.Ordinal) ||
            !a.Nodes.SequenceEqual(b.Nodes) ||
            !a.Artifacts.SequenceEqual(b.Artifacts))
            return false;
        return true;
    }
}
