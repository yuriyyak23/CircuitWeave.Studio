// SPDX-License-Identifier: GPL-3.0-only
// Candidate-only, read-only projections of native SBY/EQY/MCY output. No verification authority.
using System.Security.Cryptography;
using System.Text;
using System.Globalization;
using System.Text.RegularExpressions;

namespace CircuitWeave.Studio.EvidenceExplorer.External;

/// <summary>Independent, caller-selected anchors; NEVER read from the native tool's PASS/status.</summary>
public sealed record FormalReportScope(
    string RtlDigest, string TargetDigest, string SourceDigest, string ManifestDigest,
    string ToolBinaryDigest, string ToolVersion, string PropertySetDigest,
    IReadOnlyList<string> PropertyIds,
    IReadOnlyList<string>? AssumptionIds = null,
    IReadOnlyList<string>? CoverageIds = null,
    IReadOnlyList<string>? MutationIds = null);

public enum FormalReportState { NotRun, Failed, Blocked, Unqualified }
public enum FormalItemKind { Property, Assumption, Coverage, Mutation }

public sealed record FormalItemObservation(string Id, FormalItemKind Kind, string RawStatus);
public sealed record FormalTextPage(string Text, int Offset, int? NextOffset, int TotalCharacters);
public sealed record FormalWitnessReference(string RelativePath, string Sha256, string PropertyId,
    ExternalWitnessSelection Selection);

/// <summary>No accepted/verified verdict can be represented by this result.</summary>
public sealed record FormalReportInspection(
    FormalReportState State, string ToolId, string RawVerdict, string ArtifactDigest,
    FormalReportScope Scope, IReadOnlyList<FormalItemObservation> Items,
    IReadOnlyList<FormalWitnessReference> Witnesses, IReadOnlyList<string> Diagnostics)
{
    public ExternalFormalReportObservation AsObservation() => new(
        ToolId, RawVerdict, State == FormalReportState.Failed && Witnesses.Count == 1
            ? Witnesses[0].Sha256 : null,
        null, Scope.PropertySetDigest, Diagnostics);
}

/// <summary>
/// Copies all bytes and computes a deterministic SHA-256 over sorted path + content-digest entries.
/// The caller must supply this snapshot from an already authorized immutable artifact reader.
/// No filesystem, process, shell, networking or dynamic paths are used.
/// </summary>
public sealed class NativeFormalSnapshot
{
    public const int MaxFiles = 128;
    public const int MaxFileBytes = 256 * 1024;
    public const int MaxTotalBytes = 2 * 1024 * 1024;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private readonly SortedDictionary<string, byte[]> files = new(StringComparer.Ordinal);
    public string Digest { get; }
    public IReadOnlyList<string> Paths => Array.AsReadOnly(files.Keys.ToArray());
    public int ByteLength(string path) => files.TryGetValue(path, out byte[]? bytes)
        ? bytes.Length : throw new InvalidDataException("File is not in the captured report.");

    /// <summary>Preview already captured text only; no path resolution, binary witness or process access.</summary>
    public string PreviewText(string path, int maximumCharacters = 16384)
    {
        FormalTextPage page = PreviewTextPage(path, 0, maximumCharacters);
        return page.Text + (page.NextOffset is not null ? "\n… [truncated]" : "");
    }

    /// <summary>Read one bounded segment of captured UTF-8 report text; offsets are UTF-16 boundaries.</summary>
    public FormalTextPage PreviewTextPage(string path, int offset, int maximumCharacters = 16384)
    {
        if (maximumCharacters is < 1 or > 16384) throw new ArgumentOutOfRangeException(nameof(maximumCharacters));
        if (path is null || !files.TryGetValue(path, out byte[]? data))
            throw new InvalidDataException("File is not in the captured report.");
        string name = Path.GetFileName(path);
        if (!(name.Equals("status", StringComparison.Ordinal) ||
              name.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ||
              name.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) ||
              name.EndsWith(".log", StringComparison.OrdinalIgnoreCase) ||
              name.EndsWith(".list", StringComparison.OrdinalIgnoreCase) ||
              name.EndsWith(".ids", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("Only selected report text files can be previewed.");
        string text;
        try { text = StrictUtf8.GetString(data); }
        catch (DecoderFallbackException ex) { throw new InvalidDataException("Report text is not valid UTF-8.", ex); }
        if (text.EnumerateRunes().Any(rune =>
            (Rune.GetUnicodeCategory(rune) is UnicodeCategory.Control or UnicodeCategory.Format or
                UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator) &&
            rune.Value is not ('\r' or '\n' or '\t')))
            throw new InvalidDataException("Report text contains unsupported control or bidirectional formatting characters.");
        if (offset < 0 || offset > text.Length || (offset < text.Length && char.IsLowSurrogate(text[offset])))
            throw new ArgumentOutOfRangeException(nameof(offset));
        int length = Math.Min(text.Length - offset, maximumCharacters);
        if (offset + length < text.Length && length > 0 && char.IsHighSurrogate(text[offset + length - 1])) length--;
        if (length == 0 && offset < text.Length) throw new ArgumentException("Page size cannot hold the next UTF-16 character.");
        int next = offset + length;
        return new(text.Substring(offset, length), offset, next < text.Length ? next : null, text.Length);
    }

    public NativeFormalSnapshot(IEnumerable<KeyValuePair<string, byte[]>> artifacts)
    {
        ArgumentNullException.ThrowIfNull(artifacts);
        int total = 0;
        // Case-fold collisions would resolve differently on Windows and case-sensitive hosts.
        HashSet<string> portablePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach ((string? path, byte[]? bytes) in artifacts)
        {
            if (!SafePath(path) || bytes is null || bytes.Length > MaxFileBytes ||
                files.Count >= MaxFiles || (long)total + bytes.Length > MaxTotalBytes ||
                !portablePaths.Add(path) ||
                !files.TryAdd(path, (byte[])bytes.Clone()))
                throw new ArgumentException("Unsafe, duplicate or oversized formal artifact snapshot.");
            total += bytes.Length;
        }

        StringBuilder manifest = new StringBuilder();
        foreach ((string? path, byte[]? bytes) in files)
            manifest.Append(path).Append('\0').Append(Sha(bytes)).Append('\n');
        Digest = Sha(Encoding.UTF8.GetBytes(manifest.ToString()));
    }

    internal bool TryText(string path, out string text)
    {
        text = "";
        if (!files.TryGetValue(path, out byte[]? data)) return false;
        text = StrictUtf8.GetString(data);
        return true;
    }

    internal bool TryDigest(string path, out string digest)
    {
        digest = "";
        if (!files.TryGetValue(path, out byte[]? data)) return false;
        digest = Sha(data);
        return true;
    }

    internal static string Sha(byte[] data) => Convert.ToHexStringLower(SHA256.HashData(data));
    internal static bool DigestValid(string? s) =>
        s is { Length: 64 } && s.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F');

    internal static bool SafePath(string? path) =>
        !string.IsNullOrEmpty(path) && path.Length <= 180 && path[0] != '/' &&
        path.Split('/').All(SafePathSegment);

    private static bool SafePathSegment(string part)
    {
        if (part.Length == 0 || part is "." or ".." || part.EndsWith('.') ||
            !part.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.'))
            return false;
        // Windows reserves device stems even when an extension is appended.
        string stem = part.Split('.')[0].ToUpperInvariant();
        if (stem is "CON" or "PRN" or "AUX" or "NUL") return false;
        return !(stem.Length == 4 && (stem.StartsWith("COM", StringComparison.Ordinal) ||
            stem.StartsWith("LPT", StringComparison.Ordinal)) && stem[3] is >= '1' and <= '9');
    }

    public static string DigestIds(IEnumerable<string> ids) =>
        Sha(Encoding.UTF8.GetBytes(string.Join("\n", ids.OrderBy(x => x, StringComparer.Ordinal))));
}

/// <summary>Strict bounded native-file interpretation. External content never grants trust.</summary>
public static class NativeFormalReportReader
{
    public const string Format = "native-v1";
    private static readonly Regex Assertion = new(
        @"Assert failed in [^:\r\n]+:[ \t]*(?<id>[A-Za-z0-9_.$:/\[\]-]+)[ \t]*(?=\r?$)",
        RegexOptions.CultureInvariant | RegexOptions.Multiline | RegexOptions.Compiled, TimeSpan.FromMilliseconds(100));
    private static readonly Regex SbySummaryAssertion = new(
        @"\bfailed assertion (?<id>[A-Za-z0-9_.$:/\[\]-]+) at [^\r\n]*[ \t]*(?=\r?$)",
        RegexOptions.CultureInvariant | RegexOptions.Multiline | RegexOptions.Compiled, TimeSpan.FromMilliseconds(100));
    private static readonly Regex Cover = new(
        @"Reached cover statement at (?<id>[A-Za-z0-9_.$:/\[\]-]+) in step",
        RegexOptions.CultureInvariant | RegexOptions.Compiled, TimeSpan.FromMilliseconds(100));
    private static readonly Regex SbyDone = new(
        @"\bDONE \((?<status>PASS|FAIL|UNKNOWN|TIMEOUT|ERROR), rc=[0-9]+\)[ \t]*(?=\r?$)",
        RegexOptions.CultureInvariant | RegexOptions.Multiline | RegexOptions.Compiled, TimeSpan.FromMilliseconds(100));
    private static readonly Regex SbyDoneMarker = new(
        @"\bDONE \(", RegexOptions.CultureInvariant | RegexOptions.Compiled, TimeSpan.FromMilliseconds(100));
    private static readonly Regex Trace = new(
        @"(?:counterexample trace:|Writing trace to VCD file:)\s*(?<path>[A-Za-z0-9_./\\-]+\.vcd)\b",
        RegexOptions.CultureInvariant | RegexOptions.Compiled, TimeSpan.FromMilliseconds(100));
    private static readonly Regex McQueue = new(
        "^Queued (?<n>[0-9]+) \"[^\"]+\" tests(?:, (?<running>[0-9]+) running)?\\.$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled, TimeSpan.FromMilliseconds(100));
    private static readonly Regex McCached = new(
        "^Database contains (?<n>[0-9]+) cached results\\.$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled, TimeSpan.FromMilliseconds(100));
    private static readonly Regex McCachedDetail = new(
        "^Database contains (?<n>[0-9]+) cached \"[^\"]+\" results for \"[^\"]+\"\\.$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled, TimeSpan.FromMilliseconds(100));
    private static readonly Regex McTagCount = new(
        "^Tagged (?<n>[0-9]+) mutations as \"(?<tag>[A-Za-z0-9_]+)\"\\.$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled, TimeSpan.FromMilliseconds(100));

    public static FormalReportInspection Inspect(
        ExternalFormalReportRequest request, NativeFormalSnapshot snapshot, FormalReportScope scope,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(scope);
        cancellationToken.ThrowIfCancellationRequested();
        // A caller-provided IReadOnlyList can be oversized. Bound before cloning it.
        if (scope.PropertyIds is { Count: > 512 } || scope.AssumptionIds is { Count: > 512 } ||
            scope.CoverageIds is { Count: > 512 } || scope.MutationIds is { Count: > 512 })
        {
            FormalReportScope rejectedScope = scope with
            {
                PropertyIds = Array.Empty<string>(),
                AssumptionIds = Array.Empty<string>(),
                CoverageIds = Array.Empty<string>(),
                MutationIds = Array.Empty<string>()
            };
            return new(FormalReportState.Blocked, request.ToolId, "NOT_RUN", snapshot.Digest,
                rejectedScope, Array.Empty<FormalItemObservation>(),
                Array.Empty<FormalWitnessReference>(), ["TooManySelectedIds"]);
        }
        // Freeze caller-owned ID arrays before comparing or exposing selected scope.
        scope = scope with
        {
            PropertyIds = Array.AsReadOnly((scope.PropertyIds ?? []).ToArray()),
            AssumptionIds = Array.AsReadOnly((scope.AssumptionIds ?? []).ToArray()),
            CoverageIds = Array.AsReadOnly((scope.CoverageIds ?? []).ToArray()),
            MutationIds = Array.AsReadOnly((scope.MutationIds ?? []).ToArray())
        };
        List<string> diagnostics = new List<string>();
        List<FormalItemObservation> items = new List<FormalItemObservation>();
        List<FormalWitnessReference> witnesses = new List<FormalWitnessReference>();

        if (request.ReportFormatVersion != Format ||
            request.ToolId is not ("sby" or "eqy" or "mcy"))
            diagnostics.Add("UnsupportedToolOrFormat");
        else if (snapshot.Paths.Count > 0 && !HasSupportedInputProfile(request.ToolId, snapshot.Paths))
            diagnostics.Add("UnsupportedNativeReportFileSet");
        foreach ((string? name, string? value) in new[] {
            ("Artifact", request.ArtifactDigest), ("RTL", scope.RtlDigest),
            ("Target", scope.TargetDigest), ("Source", scope.SourceDigest),
            ("Manifest", scope.ManifestDigest), ("Binary", scope.ToolBinaryDigest),
            ("PropertySet", scope.PropertySetDigest) })
            if (!NativeFormalSnapshot.DigestValid(value))
                diagnostics.Add("InvalidAnchor:" + name);
        if (string.IsNullOrWhiteSpace(scope.ToolVersion) || scope.ToolVersion.Length > 128 ||
            scope.ToolVersion.Any(c => c is < ' ' or > '~'))
            diagnostics.Add("MissingToolPin");
        if (!string.Equals(request.ArtifactDigest, snapshot.Digest, StringComparison.OrdinalIgnoreCase))
            diagnostics.Add("ArtifactDigestMismatch");
        if (!string.Equals(request.ExpectedRtlDigest, scope.RtlDigest, StringComparison.OrdinalIgnoreCase))
            diagnostics.Add("RtlDigestMismatch");
        if (!string.Equals(request.ExpectedPropertySetDigest, scope.PropertySetDigest,
            StringComparison.OrdinalIgnoreCase))
            diagnostics.Add("PropertySetDigestMismatch");

        HashSet<string> expectedProperties = ValidateIds(scope.PropertyIds, "Property", diagnostics, required: true);
        HashSet<string> expectedAssumptions = ValidateIds(scope.AssumptionIds, "Assumption", diagnostics);
        HashSet<string> expectedCoverage = ValidateIds(scope.CoverageIds, "Coverage", diagnostics);
        HashSet<string> expectedMutations = ValidateIds(scope.MutationIds, "Mutation", diagnostics,
            required: request.ToolId == "mcy");
        if (expectedProperties.Count > 0 &&
            !string.Equals(NativeFormalSnapshot.DigestIds(expectedProperties), scope.PropertySetDigest,
                StringComparison.OrdinalIgnoreCase))
            diagnostics.Add("PropertySetContentMismatch");

        string raw = "NOT_RUN";
        try
        {
            ValidateIndex(snapshot, "properties.ids", expectedProperties, "Property", diagnostics);
            ValidateIndex(snapshot, "assumptions.ids", expectedAssumptions, "Assumption", diagnostics);
            ValidateIndex(snapshot, "coverage.ids", expectedCoverage, "Coverage", diagnostics);
            if (snapshot.Paths.Contains("assumptions.ids", StringComparer.Ordinal))
                items.AddRange(expectedAssumptions.OrderBy(x => x, StringComparer.Ordinal)
                    .Select(x => new FormalItemObservation(x, FormalItemKind.Assumption, "DECLARED")));
            if (request.ToolId == "sby")
            {
                raw = ParseSby(snapshot, scope, expectedProperties, expectedCoverage, items, witnesses,
                    diagnostics, request.SbyRunDirectoryName);
                // Native status alone does not enumerate proved properties. These are
                // indexed declarations, not inferred results or verified coverage.
                if (snapshot.Paths.Contains("properties.ids", StringComparer.Ordinal))
                    foreach (string? id in expectedProperties.OrderBy(x => x, StringComparer.Ordinal))
                        if (!items.Any(x => x.Kind == FormalItemKind.Property && x.Id == id))
                            items.Add(new(id, FormalItemKind.Property, "DECLARED"));
                if (snapshot.Paths.Contains("coverage.ids", StringComparer.Ordinal))
                    foreach (string? id in expectedCoverage.OrderBy(x => x, StringComparer.Ordinal))
                        if (!items.Any(x => x.Kind == FormalItemKind.Coverage && x.Id == id))
                            items.Add(new(id, FormalItemKind.Coverage, "DECLARED"));
            }
            else if (request.ToolId == "eqy")
                raw = ParseEqy(snapshot, expectedProperties, items, diagnostics);
            else if (request.ToolId == "mcy")
                raw = ParseMcy(snapshot, expectedMutations, items, diagnostics);
        }
        catch (DecoderFallbackException) { diagnostics.Add("InvalidUtf8"); }
        catch (RegexMatchTimeoutException) { diagnostics.Add("RegexBudgetExceeded"); }

        return Build(request, snapshot, scope, diagnostics, items, witnesses, raw);
    }

    private static FormalReportInspection Build(ExternalFormalReportRequest request,
        NativeFormalSnapshot snapshot, FormalReportScope scope, List<string> diagnostics,
        List<FormalItemObservation> items, List<FormalWitnessReference> witnesses, string raw)
    {
        // This type cannot represent VerifiedEvidence. A native PASS is only UNQUALIFIED.
        FormalReportState state = diagnostics.Any(IsBlocking) ? FormalReportState.Blocked :
            raw == "NOT_RUN" ? FormalReportState.NotRun :
            raw == "FAIL" ? FormalReportState.Failed :
            raw is "PASS" or "CAMPAIGN" ? FormalReportState.Unqualified : FormalReportState.Blocked;
        if (raw is "PASS" or "FAIL" or "CAMPAIGN") diagnostics.Add("UntrustedNativeVerdict");
        else if (raw is "UNKNOWN" or "TIMEOUT" or "ERROR") diagnostics.Add("InconclusiveNativeVerdict");
        return new(state, request.ToolId, raw, snapshot.Digest, scope,
            Array.AsReadOnly(items.ToArray()), Array.AsReadOnly(witnesses.ToArray()),
            Array.AsReadOnly(diagnostics.Distinct(StringComparer.Ordinal).ToArray()));
    }

    private static bool IsBlocking(string code) =>
        code is not ("UntrustedNativeVerdict" or "UnobservedPropertyIndex" or "UnobservedAssumptionIndex"
                     or "UnobservedCoverageIndex" or "InconclusiveNativeVerdict");

    private static bool HasSupportedInputProfile(string tool, IReadOnlyList<string> paths) => tool switch
    {
        "sby" => paths.Any(path => path.Equals("status", StringComparison.Ordinal) ||
            path.Equals("logfile.txt", StringComparison.Ordinal) || path.EndsWith(".vcd", StringComparison.OrdinalIgnoreCase) ||
            path.Equals("properties.ids", StringComparison.Ordinal) || path.Equals("assumptions.ids", StringComparison.Ordinal)),
        "eqy" => paths.Any(path => path is "PASS" or "FAIL" or "PARTIAL" ||
            path.StartsWith("strategies/", StringComparison.Ordinal) || path is "properties.ids" or "assumptions.ids"),
        "mcy" => paths.Any(path => path is "mcy-status.txt" or "mcy-list.txt" or "mcy-coverage.txt" or
            "properties.ids" or "assumptions.ids"),
        _ => false
    };

    private static HashSet<string> ValidateIds(IReadOnlyList<string>? ids, string kind,
        List<string> issues, bool required = false)
    {
        HashSet<string> result = new HashSet<string>(StringComparer.Ordinal);
        if (ids is null || ids.Count == 0)
        {
            if (required) issues.Add("MissingExpected" + kind + "Ids");
            return result;
        }
        if (ids.Count > 512)
        {
            issues.Add("TooMany" + kind + "Ids");
            return result;
        }
        foreach (string id in ids)
            if (!ValidId(id) || !result.Add(id)) issues.Add("InvalidExpected" + kind + "Ids");
        return result;
    }

    private static bool ValidId(string? id) =>
        !string.IsNullOrEmpty(id) && id.Length <= 128 &&
        id.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.' or '$' or ':' or '/' or '[' or ']');

    private static void ValidateIndex(NativeFormalSnapshot snapshot, string path,
        HashSet<string> expected, string kind, List<string> issues)
    {
        if (!snapshot.TryText(path, out string? text))
        {
            issues.Add("Unobserved" + kind + "Index");
            return;
        }
        HashSet<string> found = new HashSet<string>(StringComparer.Ordinal);
        foreach (string line in Lines(text))
            if (!ValidId(line) || !found.Add(line)) issues.Add("Malformed" + kind + "Index");
        if (!found.SetEquals(expected)) issues.Add(kind + "SetMismatch");
    }

    private static IEnumerable<string> Lines(string text) =>
        text.Split('\n').Select(x => x.TrimEnd('\r')).Where(x => x.Length != 0);

    private static string Status(string text)
    {
        // SBY writes "<verdict> <elapsed-seconds> <process-seconds>"; older
        // reports may contain only the verdict. Do not accept arbitrary suffixes.
        string[] fields = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (fields.Length is not (1 or 3) ||
            fields[0] is not ("PASS" or "FAIL" or "UNKNOWN" or "TIMEOUT" or "ERROR"))
            return "INVALID";
        if (fields.Length == 3 && (!ulong.TryParse(fields[1], System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out _) ||
            !ulong.TryParse(fields[2], System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out _)))
            return "INVALID";
        return fields[0];
    }

    private static string ParseSby(NativeFormalSnapshot snapshot, FormalReportScope scope,
        HashSet<string> expectedProperties, HashSet<string> expectedCoverage,
        List<FormalItemObservation> items, List<FormalWitnessReference> witnesses, List<string> issues,
        string? runDirectoryName)
    {
        if (!snapshot.TryText("status", out string? status))
        {
            if (snapshot.Paths.Any(x => x == "logfile.txt" || x.EndsWith(".vcd", StringComparison.Ordinal)))
                issues.Add("PartialSbyCapture");
            return "NOT_RUN";
        }
        string raw = Status(status);
        if (raw == "INVALID") issues.Add("MalformedSbyStatus");
        if (!snapshot.TryText("logfile.txt", out string? log))
        {
            issues.Add("MissingSbyLog");
            return raw;
        }
        MatchCollection doneRecords = SbyDone.Matches(log);
        if (SbyDoneMarker.Matches(log).Count != doneRecords.Count) issues.Add("MalformedSbyDone");
        if (doneRecords.Count == 0) issues.Add("MissingSbyDone");
        else if (doneRecords.Count > 1) issues.Add("DuplicateSbyDone");
        foreach (Match done in doneRecords)
            if (!string.Equals(done.Groups["status"].Value, raw, StringComparison.Ordinal))
                issues.Add("SbyLogStatusMismatch");
        HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match? match in Assertion.Matches(log).Cast<Match>().Concat(SbySummaryAssertion.Matches(log).Cast<Match>()))
        {
            string id = match.Groups["id"].Value;
            if (!expectedProperties.Contains(id)) issues.Add("UnexpectedProperty");
            if (seen.Add("P:" + id)) items.Add(new(id, FormalItemKind.Property, "FAIL"));
        }
        foreach (Match match in Cover.Matches(log))
        {
            string id = match.Groups["id"].Value;
            if (!expectedCoverage.Contains(id)) issues.Add("UnexpectedCoverage");
            if (seen.Add("C:" + id)) items.Add(new(id, FormalItemKind.Coverage, "REACHED"));
        }
        if (raw == "PASS" && items.Any(x => x.Kind == FormalItemKind.Property && x.RawStatus == "FAIL"))
            issues.Add("InconsistentSbyPass");
        if (raw == "FAIL")
        {
            string[] failingIds = items.Where(x => x.Kind == FormalItemKind.Property && x.RawStatus == "FAIL")
                .Select(x => x.Id).Distinct(StringComparer.Ordinal).ToArray();
            if (failingIds.Length == 0) issues.Add("FailureWithoutProperty");
            if (failingIds.Length > 1) issues.Add("AmbiguousWitnessProperty");
            // A trace path alone does not prove which of several assertions failed.
            // Refuse a guessed property-to-witness mapping.
            string? property = failingIds.Length == 1 ? failingIds[0] : null;
            foreach (Match match in Trace.Matches(log))
            {
                string path = NormalizeSbyWitnessPath(match.Groups["path"].Value, runDirectoryName);
                if (!NativeFormalSnapshot.SafePath(path) || !snapshot.TryDigest(path, out string? digest))
                    continue;
                if (property is null || witnesses.Any(x => x.RelativePath == path)) continue;
                ExternalWitnessSelection selection = new ExternalWitnessSelection(snapshot.Digest, digest, property,
                    null, null, scope.SourceDigest);
                witnesses.Add(new(path, digest, property, selection));
            }
            if (witnesses.Count == 0) issues.Add("MissingWitness");
        }
        return raw;
    }

    private static string NormalizeSbyWitnessPath(string reportedPath, string? runDirectoryName)
    {
        string path = reportedPath.Replace('\\', '/');
        if (path.StartsWith("./", StringComparison.Ordinal)) path = path[2..];
        if (!string.IsNullOrEmpty(runDirectoryName) &&
            NativeFormalSnapshot.SafePath(runDirectoryName) &&
            !runDirectoryName.Contains('/') &&
            path.StartsWith(runDirectoryName + "/", StringComparison.Ordinal))
            path = path[(runDirectoryName.Length + 1)..];
        return path;
    }

    private static string ParseEqy(NativeFormalSnapshot snapshot,
        HashSet<string> expectedProperties, List<FormalItemObservation> items, List<string> issues)
    {
        bool pass = snapshot.Paths.Contains("PASS", StringComparer.Ordinal);
        bool fail = snapshot.Paths.Contains("FAIL", StringComparer.Ordinal);
        bool partial = snapshot.Paths.Contains("PARTIAL", StringComparer.Ordinal);
        if ((pass && fail) || (partial && (pass || fail)))
        { issues.Add("ConflictingEqyMarkers"); return "INVALID"; }
        if (!pass && !fail)
        {
            if (partial || snapshot.Paths.Any(x => x is "logfile.txt" or "partition.list" or "summary_targets.list" ||
                (x.StartsWith("strategies/", StringComparison.Ordinal) &&
                 x.EndsWith("/status", StringComparison.Ordinal))))
                issues.Add("PartialEqyCapture");
            return "NOT_RUN";
        }
        Dictionary<string, HashSet<string>> seen = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (string path in snapshot.Paths)
        {
            string[] components = path.Split('/');
            if (components.Length != 4 || components[0] != "strategies" || components[3] != "status") continue;
            string part = components[1];
            if (!ValidId(part) || !ValidId(components[2])) { issues.Add("MalformedEqyPartition"); continue; }
            if (!snapshot.TryText(path, out string? status)) continue;
            // Strategy status may carry the same two numeric timing fields as
            // SBY. Never ignore a suffix: "PASS\nFAIL" is not a PASS result.
            string raw = Status(status);
            if (raw == "INVALID")
            {
                issues.Add("MalformedEqyStrategyStatus");
                raw = "INVALID"; // never expose arbitrary native content as a status
            }
            if (!expectedProperties.Contains(part)) issues.Add("UnexpectedProperty");
            if (!seen.TryGetValue(part, out HashSet<string>? statuses))
                seen[part] = statuses = new HashSet<string>(StringComparer.Ordinal);
            statuses.Add(raw);
            items.Add(new(part, FormalItemKind.Property, raw));
        }
        if (!seen.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(expectedProperties))
            issues.Add("EqyPartitionSetMismatch");
        if (seen.Values.Any(x => x.Contains("UNKNOWN") || x.Contains("ERROR") || x.Contains("TIMEOUT")))
            issues.Add("InconclusiveEqyStrategy");
        if (seen.Values.Any(x => x.Contains("UNKNOWN") || x.Contains("ERROR") || x.Contains("TIMEOUT") || x.Contains("FAIL"))
            && pass) issues.Add("InconsistentEqyPass");
        if (fail && seen.Values.All(x => x.SetEquals(["PASS"])))
            issues.Add("InconsistentEqyFail");
        return pass ? "PASS" : "FAIL";
    }

    private static string ParseMcy(NativeFormalSnapshot snapshot, HashSet<string> expectedMutations,
        List<FormalItemObservation> items, List<string> issues)
    {
        bool hasStatus = snapshot.TryText("mcy-status.txt", out string? status);
        bool hasList = snapshot.TryText("mcy-list.txt", out string? listing);
        if (!hasStatus || !hasList)
        {
            if (hasStatus || hasList) issues.Add("PartialMcyCapture");
            return "NOT_RUN";
        }

        ulong? cachedCount = null;
        ulong detailedResultCount = 0;
        int detailedGroups = 0;
        Dictionary<string, ulong> reportedTagCounts = new Dictionary<string, ulong>(StringComparer.Ordinal);
        foreach (string line in Lines(status))
        {
            if (line.StartsWith("Database contains ", StringComparison.Ordinal))
            {
                Match total = McCached.Match(line);
                if (total.Success)
                {
                    if (!ulong.TryParse(total.Groups["n"].Value, out ulong count) ||
                        cachedCount.HasValue)
                        issues.Add("MalformedMcyStatistics");
                    else cachedCount = count;
                }
                else
                {
                    Match detail = McCachedDetail.Match(line);
                    if (!detail.Success ||
                        !ulong.TryParse(detail.Groups["n"].Value, out ulong detailCount) ||
                        ulong.MaxValue - detailedResultCount < detailCount)
                        issues.Add("MalformedMcyStatistics");
                    else
                    {
                        detailedResultCount += detailCount;
                        detailedGroups++;
                    }
                }
            }
            else if (line.StartsWith("Tagged ", StringComparison.Ordinal))
            {
                Match tagged = McTagCount.Match(line);
                if (!tagged.Success ||
                    !ulong.TryParse(tagged.Groups["n"].Value, out ulong count) ||
                    !reportedTagCounts.TryAdd(tagged.Groups["tag"].Value, count))
                    issues.Add("MalformedMcyStatistics");
            }
            else if (line.StartsWith("Queued ", StringComparison.Ordinal))
            {
                Match queued = McQueue.Match(line);
                if (!queued.Success ||
                    !ulong.TryParse(queued.Groups["n"].Value, out ulong n) ||
                    (queued.Groups["running"].Success &&
                     !ulong.TryParse(queued.Groups["running"].Value, out _)))
                {
                    issues.Add("MalformedMcyStatistics");
                }
                else
                {
                    ulong running = queued.Groups["running"].Success
                        ? ulong.Parse(queued.Groups["running"].Value,
                            System.Globalization.CultureInfo.InvariantCulture) : 0;
                    if (running > n) issues.Add("MalformedMcyStatistics");
                    if (n > 0 || running > 0) issues.Add("IncompleteMutationCampaign");
                }
            }
            // Any custom [report] stdout is not interpreted as trusted statistics.
        }
        if (!cachedCount.HasValue) issues.Add("MissingMcyStatistics");
        else if (detailedGroups > 0 && detailedResultCount != cachedCount.Value)
            issues.Add("McyResultCountMismatch");

        HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
        ulong coveredCount = 0, uncoveredCount = 0;
        foreach (string line in Lines(listing))
        {
            Match match = Regex.Match(line, @"^(?<id>[0-9]+):(?: (?<tags>.*))?$",
                RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
            if (!match.Success) { issues.Add("MalformedMcyList"); continue; }
            string id = match.Groups["id"].Value;
            if (!seen.Add(id)) { issues.Add("DuplicateMutation"); continue; }
            string[] tags = match.Groups["tags"].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            bool covered = tags.Contains("COVERED", StringComparer.Ordinal);
            bool uncovered = tags.Contains("UNCOVERED", StringComparer.Ordinal);
            if (!expectedMutations.Contains(id)) issues.Add("UnexpectedMutation");
            if (covered == uncovered ||
                tags.Any(x => x is not ("COVERED" or "UNCOVERED")))
                issues.Add("IncompleteMutationCampaign");
            if (covered && !uncovered) coveredCount++;
            if (uncovered && !covered) uncoveredCount++;
            items.Add(new(id, FormalItemKind.Mutation, covered == uncovered ? "UNKNOWN" :
                covered ? "COVERED" : "UNCOVERED"));
        }
        if (!seen.SetEquals(expectedMutations)) issues.Add("MutationSetMismatch");
        if (cachedCount.HasValue && cachedCount.Value < (ulong)expectedMutations.Count)
            issues.Add("InsufficientMcyResults");
        if ((coveredCount > 0 && (!reportedTagCounts.TryGetValue("COVERED", out ulong cc) || cc != coveredCount)) ||
            (uncoveredCount > 0 && (!reportedTagCounts.TryGetValue("UNCOVERED", out ulong uc) || uc != uncoveredCount)) ||
            (reportedTagCounts.TryGetValue("COVERED", out ulong rc) && rc != coveredCount) ||
            (reportedTagCounts.TryGetValue("UNCOVERED", out ulong ru) && ru != uncoveredCount))
            issues.Add("McyTagCountMismatch");
        return "CAMPAIGN";
    }
}

/// <summary>Adapter to existing contract with snapshot injection; cannot fetch disk or launch tools.</summary>
public sealed class BoundNativeFormalReportReader(
    NativeFormalSnapshot snapshot, FormalReportScope scope) : IExternalFormalReportReader
{
    public Task<ExternalFormalReportObservation> ReadAsync(
        ExternalFormalReportRequest request, CancellationToken cancellationToken)
    {
        FormalReportInspection result = NativeFormalReportReader.Inspect(request, snapshot, scope, cancellationToken);
        return Task.FromResult(result.AsObservation());
    }
}

/// <summary>Identity-only counterexample navigation for the existing waveform handoff.</summary>
public sealed class BoundFormalWitnessNavigator(FormalReportInspection inspection) : IExternalWitnessNavigator
{
    public Task<IReadOnlyList<ExternalWitnessSelection>> LocateAsync(
        string witnessArtifactDigest, string propertyId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        IReadOnlyList<ExternalWitnessSelection> selections =
            inspection.State == FormalReportState.Failed &&
            NativeFormalSnapshot.DigestValid(witnessArtifactDigest)
                ? Array.AsReadOnly(inspection.Witnesses
                    .Where(x => x.PropertyId == propertyId &&
                        string.Equals(x.Sha256, witnessArtifactDigest, StringComparison.OrdinalIgnoreCase))
                    .Select(x => x.Selection).ToArray())
                : Array.Empty<ExternalWitnessSelection>();
        return Task.FromResult(selections);
    }
}
