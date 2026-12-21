using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using System.Text;

namespace CircuitWeave.Studio.UIv2.Source;

public enum SourceFactsAvailability { Available, NoProject, NoInventory, NoSelection, Ambiguous, Stale, Unsupported }

/// <summary>Already-accepted source-only metadata. Never an admitted Roslyn CFG or verification verdict.</summary>
public sealed record SourceFact(string Label, string Value);

/// <summary>
/// An immutable, bounded projection from exact member/assembly/type identity.
/// SourceDependencies is a producer observation and can be omitted or ambiguous;
/// the pipe-delimited legacy key must NOT be used when collisions are possible.
/// </summary>
public sealed record SourceSymbolFacts(
    SourceFactsAvailability Availability, string Reason,
    string? EntryKey, IReadOnlyList<SourceFact> Properties,
    IReadOnlyList<StudioObservedDependency> Dependencies,
    bool DependenciesPartial)
{
    public const int MaxDependencies = 32;
    public const int DependenciesPerPage = 8;
    public const int MaxDependencyQueryLength = 128;

    public bool DependenciesPublished { get; init; }

    public int DependencyPageCount =>
        (Dependencies.Count + DependenciesPerPage - 1) / DependenciesPerPage;

    public IReadOnlyList<StudioObservedDependency> DependencyPage(int page) =>
        page < 0 || page >= DependencyPageCount
            ? []
            : Dependencies.Skip(page * DependenciesPerPage)
                .Take(DependenciesPerPage).ToArray();

    public IReadOnlyList<StudioObservedDependency> FilterDependencies(string? query)
    {
        if (!CanCopy || !DependenciesPublished || query?.Length > MaxDependencyQueryLength)
            return [];

        string term = query?.Trim() ?? "";
        if (term.Length == 0) return Dependencies;

        static bool Matches(string? field, string term) =>
            field?.Contains(term, StringComparison.OrdinalIgnoreCase) == true;

        return Dependencies.Where(d => Matches(d.Kind, term) || Matches(d.Assembly, term) ||
            Matches(d.Target, term) || Matches(d.File, term)).ToArray();
    }

    public bool CanCopy => Availability == SourceFactsAvailability.Available;

    public static SourceSymbolFacts Capture(StudioWorkspaceSession? session,
        long revision, SourceOutlineEntry? entry, bool stale)
    {
        static SourceSymbolFacts Refuse(SourceFactsAvailability availability, string reason) =>
            new(availability, reason, null, [], [], false);

        if (session is null) return Refuse(SourceFactsAvailability.NoProject, "Open a published project.");
        if (stale || revision < 0) return Refuse(SourceFactsAvailability.Stale,
            "Previous accepted snapshot retained after a refused refresh. Revalidate before selecting new facts.");
        if (session.SourceInventory is null) return Refuse(SourceFactsAvailability.NoInventory,
            "This accepted publication has no supported source inventory.");
        if (entry is null) return Refuse(SourceFactsAvailability.NoSelection, "Select an exact published symbol.");

        StudioArtifactInspection[] inspected = session.Artifacts.Where(a =>
            a.Artifact.Kind == StudioArtifactKind.SourceInventory).Take(2).ToArray();
        if (inspected.Length != 1 || !inspected[0].HasDeclaredDigest ||
            !ValidSha(inspected[0].ActualSha256) ||
            !string.Equals(inspected[0].ActualSha256, inspected[0].Artifact.Sha256,
                StringComparison.OrdinalIgnoreCase) ||
            inspected[0].Artifact.ByteLength is not >= 0 ||
            inspected[0].Artifact.ByteLength != inspected[0].ActualSize)
            return Refuse(SourceFactsAvailability.Unsupported, "SourceInventory container is not uniquely digest-and-size inspected.");

        StudioArtifactReference inventoryArtifact = inspected[0].Artifact;
        if (session.Project.Artifacts.Count(a => a.Kind == StudioArtifactKind.SourceInventory) != 1 ||
            session.Project.Artifacts.Count(a => a.Id == inventoryArtifact.Id) != 1 ||
            !session.Project.Artifacts.Contains(inventoryArtifact) ||
            session.Artifacts.Count(a => a.Artifact.Id == inventoryArtifact.Id) != 1)
            return Refuse(SourceFactsAvailability.Unsupported, "SourceInventory inspection is not a unique exact manifest member.");

        StudioSourceInventorySymbol[] symbols = session.SourceInventory.Symbols.Where(s =>
            s.Assembly == entry.Assembly && s.Symbol == entry.TypeSymbol).Take(2).ToArray();
        if (symbols.Length != 1)
            return Refuse(SourceFactsAvailability.Ambiguous, "Assembly/type identity is missing or ambiguous in the accepted inventory.");
        StudioSourceInventorySymbol symbol = symbols[0];

        StudioSourceInventoryMember? member = null;
        if (entry.IsMember)
        {
            StudioSourceInventoryMember[] members = (symbol.Members ?? []).Where(m => m.Id == entry.MemberId).Take(2).ToArray();
            if (members.Length != 1)
                return Refuse(SourceFactsAvailability.Ambiguous, "Overload ID is absent or repeated in the accepted inventory.");
            member = members[0];
        }
        bool pointKnown = entry.File is not null && entry.Line is > 0 && entry.Column is > 0;
        if (pointKnown)
        {
            int points = member is null
                ? symbol.Declarations.Count(d => d.File == entry.File &&
                    d.Line == entry.Line && d.Column == entry.Column)
                : member.Locations.Count(l => l.File == entry.File &&
                    l.Line == entry.Line && l.Column == entry.Column);
            if (points != 1) return Refuse(SourceFactsAvailability.Ambiguous,
                "Declared source location has no unique exact match.");
        }
        else if (member is not null && member.Locations.Count > 0)
            return Refuse(SourceFactsAvailability.Unsupported,
                "Member has published locations, but this selection lacks an exact source point.");

        // Show SHA only when original captured-file identity is unambiguous;
        // a decoded-text SHA or a publication-wide bridge digest is not a substitute.
        StudioCapturedSourceFile? sourceFile = null;
        if (entry.File is not null)
        {
            StudioCapturedSourceFile[] files = (session.SourceInventory.CapturedSourceFiles ?? []).Where(f =>
                string.Equals(f.Path, entry.File, StringComparison.OrdinalIgnoreCase))
                .Take(2).ToArray();
            if (files.Length > 1) return Refuse(SourceFactsAvailability.Ambiguous,
                "Original captured source path is ambiguous.");
            if (files.Length == 1)
            {
                sourceFile = files[0];
                if (sourceFile.Path != entry.File || !ValidSha(sourceFile.Sha256) ||
                    sourceFile.Sha256 != entry.FileSha256 &&
                    !string.Equals(sourceFile.Sha256, entry.FileSha256, StringComparison.OrdinalIgnoreCase))
                    return Refuse(SourceFactsAvailability.Unsupported,
                        "Selected source identity does not match the captured raw-file SHA.");
            }
        }

        // A valid member and coordinate cannot borrow another entry's key.
        // Reuse the bounded accepted-session index without requiring captured text
        // for source-only observations.
        if (SourceWorkspaceIndex.ForAcceptedSession(session).FindUniqueByKey(entry.Key) != entry)
            return Refuse(SourceFactsAvailability.Ambiguous,
                "Selection is not the unique exact indexed source entry.");

        List<SourceFact> result = new List<SourceFact>
        {
            new("Project ID", session.Project.ProjectId),
            new("UI revision (not producer evidence)", revision.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            new("Assembly", entry.Assembly),
            new("Type", entry.TypeSymbol),
            new("Published member ID", entry.MemberId ?? "Type inventory only"),
            new("Published kind", member?.Kind ?? symbol.Kind),
            new("Declared coordinate", pointKnown ? entry.File + ":" + entry.Line + ":" + entry.Column : "Unknown / no unique coordinate"),
            new("Producer-declared raw file SHA-256 (not evidence)", sourceFile?.Sha256 ?? "Not published for selection"),
            new("Observed blocked reason", member?.BlockingReason ?? symbol.BlockingReason ?? "No reason published"),
            new("Producer-reported HWIR stage (unqualified)", member?.ProducerStageStatus?.Hwir ??
                symbol.ProducerStageStatus?.Hwir ?? "Unknown"),
            new("Producer-reported RTL stage (unqualified)", member?.ProducerStageStatus?.Rtl ??
                symbol.ProducerStageStatus?.Rtl ?? "Unknown"),
            new("Producer-reported independent verification (not evidence)", member?.ProducerStageStatus?.IndependentVerification ??
                symbol.ProducerStageStatus?.IndependentVerification ?? "NotRun / not published"),
            new("Observed dependency count (producer)", member?.ObservedDependencyCount?.ToString() ?? "Unknown"),
            new("Semantic report SHA-256 (integrity only)", session.SourceInventory.SemanticReportSha256),
            new("Bridge commit (publication-wide only)", session.BridgeProvenance?.BaseCommit ?? "Not published"),
            new("HWIR member mapping", "S01-C-MEMBER-RELATION-UNPUBLISHED / Blocked")
        };

        IReadOnlyList<StudioObservedDependency> dependencies = [];
        bool partial = false;
        bool published = false;
        if (member is not null && session.SourceDependencies is not null)
        {
            string Key(string a, string t, string m) => a + "|" + t + "|" + m;
            string key = Key(entry.Assembly, entry.TypeSymbol, member.Id);
            int sameKey = session.SourceInventory.Symbols.SelectMany(s =>
                (s.Members ?? []).Select(m => Key(s.Assembly, s.Symbol, m.Id)))
                .Count(k => k == key);
            if (sameKey != 1)
                return Refuse(SourceFactsAvailability.Ambiguous,
                    "Published source-only dependency key is ambiguous; delimiter collision/duplicate overload.");
            if (session.SourceDependencies.TryGetValue(key, out IReadOnlyList<StudioObservedDependency>? observed))
            {
                published = true;
                dependencies = Array.AsReadOnly(observed.Take(MaxDependencies).ToArray());
                partial = observed.Count > MaxDependencies;
            }
        }
        result.Add(new("Observed dependency rows", published
            ? dependencies.Count.ToString() + (partial ? "+ / bounded first 32" : " / source-only")
            : "Not published for selection"));
        return new(SourceFactsAvailability.Available, "Source-only producer observations · Roslyn admission Unknown / no HWIR cross-probe",
            entry.Key, result.AsReadOnly(), dependencies, partial)
        {
            DependenciesPublished = published
        };
    }

    /// <summary>Copy factual producer observations, not decoded source or verified hardware.</summary>
    public string CopyText()
    {
        if (!CanCopy) return "";
        StringBuilder result = new StringBuilder(1024);
        result.AppendLine("CircuitWeave Studio — SOURCE-ONLY OBSERVATIONS / UNQUALIFIED");
        result.AppendLine("Roslyn member admission: Unknown (no accepted per-member contract).");
        foreach (SourceFact property in Properties)
            result.Append(property.Label).Append(": ").AppendLine(property.Value);
        foreach (StudioObservedDependency dependency in Dependencies)
            result.Append("Observed dependency: ")
                .Append(dependency.Kind).Append(" -> ")
                .Append(dependency.Assembly).Append(" / ")
                .Append(dependency.Target).Append(" @ ")
                .Append(dependency.File).Append(':')
                .Append(dependency.Line).Append(':')
                .AppendLine(dependency.Column.ToString(System.Globalization.CultureInfo.InvariantCulture));
        if (DependenciesPartial) result.AppendLine("PARTIAL: only first 32 observed dependencies copied.");
        result.AppendLine("No compiler execution, HWIR equivalence or independent verification asserted.");
        const int maxCopiedCharacters = 64_000;
        if (result.Length > maxCopiedCharacters)
            return result.ToString(0, maxCopiedCharacters) +
                "\nPARTIAL: clipboard facts exceeded 64,000 UTF-16 units; remainder omitted.\n";
        return result.ToString();
    }

    private static bool ValidSha(string? value) =>
        value is { Length: 64 } && value.All(char.IsAsciiHexDigit);
}
