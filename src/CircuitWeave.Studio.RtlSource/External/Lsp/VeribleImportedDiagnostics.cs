using System.Text;
using System.Text.RegularExpressions;
using CircuitWeave.Studio.RtlSource.External;

namespace CircuitWeave.Studio.RtlSource.External.Lsp;

/// <summary>Bytes previously captured by the approved, pinned Verible tool policy; never a launch request.</summary>
public sealed record VeribleCapturedReport(string DiagnosticText, string ToolVersion,
    string ExecutableSha256, string RulesetSha256, int ExitCode, bool Truncated)
{
    /// <summary>Exact source snapshot at capture time; mandatory replay protection.</summary>
    public string? SnapshotDigest { get; init; }
}

/// <summary>
/// Strict, fail-closed import of Verible's documented FILE:LINE:COL diagnostics.
/// Verible is single-file unpreprocessed lint; this is not slang semantic analysis.
/// </summary>
public sealed class VeribleImportedDiagnostics : IExternalHdlDiagnosticSource
{
    private static readonly Regex Finding = new(
        @"\A(?<path>[^:\r\n]{1,512}):(?<line>[0-9]{1,8}):(?<col>[0-9]{1,8})(?:-(?<end>[0-9]{1,8}))?: (?<message>[^\r\n]{1,2048})\z",
        RegexOptions.CultureInvariant);
    private static readonly Regex Rule = new(
        @"\[([A-Za-z0-9_-]{1,128})\]\z", RegexOptions.CultureInvariant);
    private readonly PinnedHdlWorkspace _workspace;
    private readonly IHdlCurrentSourceProbe _probe;
    private readonly VeribleCapturedReport _report;

    public VeribleImportedDiagnostics(PinnedHdlWorkspace workspace,
        IHdlCurrentSourceProbe probe, VeribleCapturedReport report)
    {
        _workspace = workspace ?? throw new ArgumentNullException(nameof(workspace));
        _probe = probe ?? throw new ArgumentNullException(nameof(probe));
        _report = report ?? throw new ArgumentNullException(nameof(report));
        if (!string.Equals(report.SnapshotDigest, workspace.Source.SnapshotDigest,
                StringComparison.Ordinal) ||
            !PinnedHdlWorkspace.IsDigest(report.ExecutableSha256) ||
            !PinnedHdlWorkspace.IsDigest(report.RulesetSha256) ||
            string.IsNullOrWhiteSpace(report.ToolVersion) || report.ToolVersion.Length > 128 ||
            report.Truncated || report.ExitCode is not (0 or 1) ||
            report.DiagnosticText is null ||
            Encoding.UTF8.GetByteCount(report.DiagnosticText) > 256 * 1024)
            throw new InvalidDataException("Missing pin, truncated, invalid or oversized Verible receipt.");
    }

    public async Task<IReadOnlyList<HdlExternalDiagnostic>> InspectAsync(HdlSourceSnapshot source,
        string RulesetDigest, CancellationToken cancellationToken)
    {
        _workspace.CheckIdentity(source);
        if (!string.Equals(RulesetDigest, _report.RulesetSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Unapproved Verible ruleset digest.");
        await _workspace.RequireCurrentAsync(_probe, cancellationToken);
        List<HdlExternalDiagnostic> results = new List<HdlExternalDiagnostic>();
        foreach (string line in _report.DiagnosticText.Split('\n'))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (line.Length == 0) continue;
            Match match = Finding.Match(line.TrimEnd('\r'));
            if (!match.Success || results.Count >= 500 ||
                !int.TryParse(match.Groups["line"].Value, out int row) ||
                !int.TryParse(match.Groups["col"].Value, out int col))
                throw new InvalidDataException("Malformed or too many Verible diagnostic lines.");
            HdlPinnedFile file = _workspace.FromPath(match.Groups["path"].Value);
            string[] lines = file.Utf8Text.Split('\n');
            if (row < 1 || row > lines.Length || col < 1)
                throw new InvalidDataException("Verible position outside pinned source.");
            string text = lines[row - 1].TrimEnd('\r');
            int column = Utf16Column(text, col);
            if (match.Groups["end"].Success)
            {
                int end = int.Parse(match.Groups["end"].Value, System.Globalization.CultureInfo.InvariantCulture);
                if (end < col)
                    throw new InvalidDataException("Reversed Verible range.");
                _ = Utf16Column(text, end);
            }
            HdlExternalLocation position = _workspace.Map(file.FileUri, row - 1, column);
            string message = match.Groups["message"].Value;
            Match rule = Rule.Match(message);
            results.Add(new HdlExternalDiagnostic(rule.Success ? rule.Groups[1].Value : "syntax",
                message.Contains("syntax error", StringComparison.OrdinalIgnoreCase) ?
                    "Error" : "Warning",
                message, position, _report.ToolVersion));
        }
        await _workspace.RequireCurrentAsync(_probe, cancellationToken);
        // A clean list is NOT a pass, and a tool exit code never verifies RTL.
        return Array.AsReadOnly(results.ToArray());
    }

    private static int Utf16Column(string text, int column)
    {
        int offset = 0;
        foreach (Rune rune in text.EnumerateRunes())
        {
            if (--column == 0) return offset;
            offset += rune.Utf16SequenceLength;
        }
        if (column == 1) return offset; // EOF diagnostics may point after the last character.
        throw new InvalidDataException("Verible column outside pinned source.");
    }
}
