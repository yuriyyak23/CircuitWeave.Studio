// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.ObjectModel;

namespace CircuitWeave.Studio.Integration.External.CrossProbe;

/// <summary>Only explicitly declared directions are indexable; spelling of identifiers is never a join.</summary>
public static class CrossProbeKinds
{
    public const string Source = "source";
    public const string Net = "yosys-net";
    public const string Signal = "waveform-signal";
    public const string Witness = "formal-witness";
    public const string SourceToNet = "source-to-net";
    public const string NetToSignal = "net-to-signal";
    public const string WitnessToSignal = "witness-to-signal";
}

/// <summary>
/// Immutable, single-hop, read-only projection. The caller MUST supply independently admitted
/// snapshot/artifact/selection identities and a documented producer relation manifest.
/// This class cannot authenticate those inputs and never declares proof or a trusted status.
/// An empty response is the only result for missing, conflicting or unknown relations.
/// </summary>
public sealed class ExactExternalSelectionMapper : IExternalSelectionMapper
{
    private const int MaxAnchors = 100_000;
    private const int MaxRelations = 100_000;
    private readonly string _snapshotDigest;
    private readonly IReadOnlyDictionary<ExternalSelectionAnchor, IReadOnlyList<ExternalSelectionRelation>> _index;

    public ExactExternalSelectionMapper(
        string admittedSnapshotDigest, string admittedProducerMappingDigest,
        IReadOnlyCollection<ExternalSelectionAnchor> admittedSelections,
        IReadOnlyCollection<ExternalSelectionRelation> producerRelations,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(admittedSelections);
        ArgumentNullException.ThrowIfNull(producerRelations);
        if (!IsSha(admittedSnapshotDigest) || !IsSha(admittedProducerMappingDigest))
            throw new ArgumentException("Snapshot and producer mapping require full lowercase SHA-256 pins.");
        if (admittedSelections.Count > MaxAnchors || producerRelations.Count > MaxRelations)
            throw new ArgumentException("Cross-probe index exceeds its item limit.");
        _snapshotDigest = admittedSnapshotDigest;

        // Copy once. Repeated admitted identities are ambiguous, not 'last write wins'.
        ExternalSelectionAnchor[] selections = CopyBounded(admittedSelections, MaxAnchors, cancellationToken);
        ExternalSelectionRelation[] relations = CopyBounded(producerRelations, MaxRelations, cancellationToken);
        long chars = 0;
        void BoundAnchor(ExternalSelectionAnchor? anchor)
        {
            if (anchor is null) return;
            foreach (string? field in new[] { anchor.SnapshotDigest, anchor.ArtifactDigest,
                anchor.RepresentationKind, anchor.SelectionId, anchor.SemanticScopeDigest })
            {
                if (field?.Length > 1024)
                    throw new ArgumentException("Oversized cross-probe anchor.");
                chars += field?.Length ?? 0;
            }
            if (chars > 16 * 1024 * 1024)
                throw new ArgumentException("Cross-probe metadata exceeds 16 Mi characters.");
        }
        foreach (ExternalSelectionAnchor? anchor in selections)
        {
            cancellationToken.ThrowIfCancellationRequested();
            BoundAnchor(anchor);
        }
        foreach (ExternalSelectionRelation? relation in relations)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (relation is null) continue;
            if (relation.RelationKind?.Length > 64 ||
                relation.MappingProvenanceDigest?.Length > 64)
                throw new ArgumentException("Oversized cross-probe provenance.");
            chars += (relation.RelationKind?.Length ?? 0) +
                (relation.MappingProvenanceDigest?.Length ?? 0);
            BoundAnchor(relation.From);
            BoundAnchor(relation.To);
        }
        Dictionary<ExternalSelectionAnchor, int> counts = new Dictionary<ExternalSelectionAnchor, int>();
        foreach (ExternalSelectionAnchor? anchor in selections)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (anchor is null || !ValidAnchor(anchor, _snapshotDigest)) continue;
            counts[anchor] = counts.GetValueOrDefault(anchor) + 1;
        }
        HashSet<ExternalSelectionAnchor> accepted = counts.Where(kv => kv.Value == 1).Select(kv => kv.Key).ToHashSet();

        // Count *every* declared candidate before filtering malformed relations. A bad
        // duplicate must not cause an otherwise plausible single candidate to win.
        Dictionary<ExternalSelectionAnchor, int> fromCounts = new Dictionary<ExternalSelectionAnchor, int>();
        Dictionary<(string FromKind, ExternalSelectionAnchor To), int> toCounts = new Dictionary<(string FromKind, ExternalSelectionAnchor To), int>();
        HashSet<ExternalSelectionAnchor> unknownOriginTargets = new HashSet<ExternalSelectionAnchor>();
        foreach (ExternalSelectionRelation? relation in relations)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (relation is null) continue;
            if (relation.From is not null)
                fromCounts[relation.From] = fromCounts.GetValueOrDefault(relation.From) + 1;
            if (relation.To is not null && relation.From is null)
                unknownOriginTargets.Add(relation.To);
            if (relation.From is null || relation.To is null) continue;
            // The same target with two distinct candidate edges from the SAME representation
            // is ambiguous even when one edge advertises a bogus/unknown relation kind.
            // Different producer channels (net and witness) may legitimately select
            // the same waveform signal, so we partition by source representation.
            (string RepresentationKind, ExternalSelectionAnchor To) reverse = (relation.From.RepresentationKind, relation.To);
            toCounts[reverse] = toCounts.GetValueOrDefault(reverse) + 1;
        }

        Dictionary<ExternalSelectionAnchor, IReadOnlyList<ExternalSelectionRelation>> result = new Dictionary<ExternalSelectionAnchor, IReadOnlyList<ExternalSelectionRelation>>();
        foreach (ExternalSelectionRelation? relation in relations)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (relation is null || relation.From is null || relation.To is null ||
                !accepted.Contains(relation.From) || !accepted.Contains(relation.To) ||
                !string.Equals(relation.MappingProvenanceDigest,
                    admittedProducerMappingDigest, StringComparison.Ordinal) ||
                fromCounts[relation.From] != 1 ||
                unknownOriginTargets.Contains(relation.To) ||
                toCounts[(relation.From.RepresentationKind, relation.To)] != 1 ||
                !ValidDirection(relation))
                continue;
            // Expose a defensive singleton; no caller-supplied list is retained.
            result[relation.From] = Array.AsReadOnly(new[] { relation });
        }
        _index = new ReadOnlyDictionary<ExternalSelectionAnchor,
            IReadOnlyList<ExternalSelectionRelation>>(result);
    }

    public Task<IReadOnlyList<ExternalSelectionRelation>> MapAsync(
        ExternalSelectionAnchor selection, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        IReadOnlyList<ExternalSelectionRelation> empty = Array.Empty<ExternalSelectionRelation>();
        if (selection is null || !ValidAnchor(selection, _snapshotDigest) ||
            !_index.TryGetValue(selection, out IReadOnlyList<ExternalSelectionRelation>? found))
            return Task.FromResult(empty);
        return Task.FromResult(found);
    }

    private static bool ValidDirection(ExternalSelectionRelation relation)
    {
        (string?, string?) expected = relation.RelationKind switch
        {
            CrossProbeKinds.SourceToNet => (CrossProbeKinds.Source, CrossProbeKinds.Net),
            CrossProbeKinds.NetToSignal => (CrossProbeKinds.Net, CrossProbeKinds.Signal),
            CrossProbeKinds.WitnessToSignal => (CrossProbeKinds.Witness, CrossProbeKinds.Signal),
            _ => ((string?)null, (string?)null)
        };
        // Clock/domain/timebase must be explicit and identical on both sides.
        // Two different clock contexts must never be bridged by an equal net name.
        return expected.Item1 is not null &&
            relation.From.RepresentationKind == expected.Item1 &&
            relation.To.RepresentationKind == expected.Item2 &&
            relation.From.SemanticScopeDigest is { } context &&
            IsSha(context) &&
            string.Equals(context, relation.To.SemanticScopeDigest, StringComparison.Ordinal) &&
            !relation.From.Equals(relation.To);
    }

    private static bool ValidAnchor(ExternalSelectionAnchor anchor, string snapshot) =>
        string.Equals(anchor.SnapshotDigest, snapshot, StringComparison.Ordinal) &&
        IsSha(anchor.ArtifactDigest) &&
        (anchor.RepresentationKind is CrossProbeKinds.Source or CrossProbeKinds.Net
            or CrossProbeKinds.Signal or CrossProbeKinds.Witness) &&
        anchor.SelectionId is { Length: > 0 and <= 1024 } &&
        !anchor.SelectionId.Any(char.IsControl) &&
        (anchor.SemanticScopeDigest is null || IsSha(anchor.SemanticScopeDigest));

    private static T[] CopyBounded<T>(IReadOnlyCollection<T> source, int limit,
        CancellationToken cancellationToken)
    {
        List<T> result = new List<T>(Math.Min(Math.Max(source.Count, 0), limit));
        foreach (T? item in source)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (result.Count >= limit)
                throw new ArgumentException("Cross-probe collection exceeds its item limit.");
            result.Add(item);
        }
        return result.ToArray();
    }

    private static bool IsSha(string? value) =>
        value is { Length: 64 } &&
        value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
}
