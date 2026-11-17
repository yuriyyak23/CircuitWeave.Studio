// SPDX-License-Identifier: GPL-3.0-only
// EXT13: bounded, read-only physical-report projection. No file IO or tool execution.
using System.Globalization;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace CircuitWeave.Studio.Presentation.External.Physical;

public enum PhysicalTool { OpenSta, OpenRoad, NextPnr }

/// <summary>Host-owned, immutable selection of a target/snapshot and trusted tool pins.</summary>
public sealed record PhysicalCurrentTarget(
    PhysicalTool Tool, string TargetId, string SnapshotSha256, string ConstraintsSha256,
    string ToolVersion, string ToolExecutableSha256,
    string SelectedReportSha256, long SelectedReportBytes,
    DateTimeOffset SelectedReportProducedUtc,
    string? LibertySha256 = null, string? DeviceSha256 = null,
    string? TechnologySha256 = null);

/// <summary>Report-side identity. All fields are assertions, not verification evidence.</summary>
public sealed record PhysicalReportIdentity(
    PhysicalTool Tool, string Format, string TargetId, string SnapshotSha256,
    string ConstraintsSha256, string ToolVersion, string ToolExecutableSha256,
    string ReportSha256, long ReportBytes, DateTimeOffset ProducedUtc,
    string? LibertySha256 = null, string? DeviceSha256 = null,
    string? TechnologySha256 = null);

/// <summary>A value displayed only with its exact target, version, and report digest.</summary>
public sealed record PhysicalMetric(
    string Name, double Value, string Unit, string TargetId, string ToolVersion,
    PhysicalTool Tool, string ReportSha256);

/// <summary>No proof/ASIC sign-off semantics; Body is plain text, never HTML/SVG.</summary>
public sealed class PhysicalReportView
{
    // Only the validating projector can construct a view; caller-supplied metadata
    // alone must not mint a validated report object for downstream GUI handoff.
    internal PhysicalReportView(PhysicalReportIdentity identity, string body,
        IReadOnlyList<PhysicalMetric> metrics, string notice)
    {
        Identity = identity;
        Body = body;
        Metrics = metrics;
        Notice = notice;
    }

    public PhysicalReportIdentity Identity { get; }
    public string Body { get; }
    public IReadOnlyList<PhysicalMetric> Metrics { get; }
    public string Notice { get; }
    public bool IsVerifiedEvidence => false;
}

public static class PhysicalReportProjection
{
    public const int MaximumReportBytes = 256 * 1024;
    private static readonly Regex Identifier = new(
        @"\A[A-Za-z0-9][A-Za-z0-9._+-]{0,127}\z", RegexOptions.CultureInvariant);
    private static readonly Regex Number = new(
        @"[+-]?(?:[0-9]+(?:\.[0-9]*)?|\.[0-9]+)(?:[eE][+-]?[0-9]+)?",
        RegexOptions.CultureInvariant);
    private static readonly Regex OpenRoadArea = new(
        @"\ADesign area (?<area>[0-9]+(?:\.[0-9]+)?) um\^2 (?<util>[0-9]+(?:\.[0-9]+)?)% utilization\.\z",
        RegexOptions.CultureInvariant);

    public static PhysicalReportView Read(ReadOnlyMemory<byte> reportBytes,
        PhysicalReportIdentity identity, PhysicalCurrentTarget current)
    {
        ArgumentNullException.ThrowIfNull(identity);
        ArgumentNullException.ThrowIfNull(current);
        Require(identity.TargetId is not null && current.TargetId is not null &&
                Identifier.IsMatch(identity.TargetId) && Identifier.IsMatch(current.TargetId),
            "Invalid target identity");
        Require(identity.ToolVersion is not null && current.ToolVersion is not null &&
                Identifier.IsMatch(identity.ToolVersion) && Identifier.IsMatch(current.ToolVersion),
            "Missing or invalid tool version");
        Require(IsSha(identity.ReportSha256) && IsSha(identity.SnapshotSha256) &&
                IsSha(identity.ConstraintsSha256) && IsSha(identity.ToolExecutableSha256) &&
                IsSha(current.SnapshotSha256) && IsSha(current.ConstraintsSha256) &&
                IsSha(current.ToolExecutableSha256) && IsSha(current.SelectedReportSha256),
            "Missing SHA-256 pin");
        // The host's independently selected report identity must also be pinned.
        // A digest supplied alongside attacker-controlled bytes is NOT enough:
        // otherwise an attacker could rewrite a report and simply recompute its hash.
        Require(identity.Tool == current.Tool && Enum.IsDefined(current.Tool) &&
                identity.TargetId == current.TargetId &&
                identity.ToolVersion == current.ToolVersion &&
                Same(identity.ToolExecutableSha256, current.ToolExecutableSha256) &&
                Same(identity.SnapshotSha256, current.SnapshotSha256) &&
                Same(identity.ConstraintsSha256, current.ConstraintsSha256) &&
                Same(identity.ReportSha256, current.SelectedReportSha256) &&
                identity.ReportBytes == current.SelectedReportBytes,
            "Stale/mismatched target, snapshot, tool, constraints or selected report");
        Require(identity.ProducedUtc != default && identity.ProducedUtc.Offset == TimeSpan.Zero &&
                current.SelectedReportProducedUtc != default &&
                current.SelectedReportProducedUtc.Offset == TimeSpan.Zero &&
                identity.ProducedUtc == current.SelectedReportProducedUtc,
            "Missing or mismatched selected report UTC timestamp");
        string? format = identity.Tool switch
        {
            PhysicalTool.OpenSta => "opensta/wns-tns-text/v1",
            PhysicalTool.OpenRoad => "openroad/placement-text/v1",
            PhysicalTool.NextPnr => "nextpnr/fpga-text/v1",
            _ => null
        };
        Require(format is not null && identity.Format == format, "Unsupported physical report format");
        // Require both the report and the currently selected target's technology constraints.
        switch (identity.Tool)
        {
            case PhysicalTool.OpenSta:
                RequirePinnedPair(identity.LibertySha256, current.LibertySha256, "Liberty");
                break;
            case PhysicalTool.OpenRoad:
                RequirePinnedPair(identity.LibertySha256, current.LibertySha256, "Liberty");
                RequirePinnedPair(identity.TechnologySha256, current.TechnologySha256, "physical technology");
                break;
            case PhysicalTool.NextPnr:
                RequirePinnedPair(identity.DeviceSha256, current.DeviceSha256, "FPGA device");
                break;
        }
        Require(reportBytes.Length is > 0 and <= MaximumReportBytes &&
                identity.ReportBytes == reportBytes.Length,
            "Empty, oversized or mismatched report length");
        // Take one defensive copy before hashing and parsing: caller-owned ReadOnlyMemory
        // may wrap a mutable array. Never check one byte sequence and show another.
        byte[] bytes = reportBytes.ToArray();
        byte[] actual = SHA256.HashData(bytes);
        Require(CryptographicOperations.FixedTimeEquals(actual,
            Convert.FromHexString(identity.ReportSha256)), "Report bytes do not match SHA-256");
        // Plain ASCII deliberately excludes escape sequences, bidi controls and embedded HTML rendering.
        // Text is only placed into a native read-only text control by the host.
        for (int index = 0; index < bytes.Length; index++)
        {
            byte b = bytes[index];
            Require(b is 9 or 10 or 13 || b is >= 32 and <= 126,
                "Unsafe report text encoding");
            Require(b != 13 || index + 1 < bytes.Length && bytes[index + 1] == 10,
                "Carriage return must be followed by line feed");
        }
        string body = Encoding.ASCII.GetString(bytes);
        Require(body.Split('\n').Length <= 4096 &&
                body.Split('\n').All(x => x.Length <= 4096), "Unbounded report lines");

        List<PhysicalMetric> metrics = new List<PhysicalMetric>();
        void Add(string label, double value, string unit)
        {
            Require(double.IsFinite(value), "Non-finite physical metric");
            metrics.Add(new(label, value, unit, current.TargetId, current.ToolVersion,
                identity.Tool, identity.ReportSha256.ToUpperInvariant()));
        }

        if (identity.Tool == PhysicalTool.OpenSta)
        {
            // Only the literal output of pinned report_wns + report_tns is decoded.
            // Do not guess units: OpenSTA time units depend on the liberty/SDC configuration.
            // Permit a single optional terminal LF/CRLF, not arbitrary blank
            // lines or log trailers that could disguise a truncated report.
            string normalized = body.EndsWith("\r\n", StringComparison.Ordinal)
                ? body[..^2]
                : body.EndsWith("\n", StringComparison.Ordinal) ? body[..^1] : body;
            string[] lines = normalized.Split('\n');
            Require(lines.Length == 2, "Unsupported OpenSTA timing report layout");
            double[] values = new double[2];
            for (int i = 0; i < 2; i++)
            {
                string label = i == 0 ? "wns" : "tns";
                Match match = Regex.Match(lines[i].TrimEnd('\r'),
                    @"\A" + label + @"[ \t]+(" + Number + @")\z",
                    RegexOptions.CultureInvariant);
                Require(match.Success &&
                        double.TryParse(match.Groups[1].Value, NumberStyles.Float,
                            CultureInfo.InvariantCulture, out values[i]) &&
                        double.IsFinite(values[i]), "Unsupported OpenSTA value");
            }
            Add("wns", values[0], "tool-configured time unit");
            Add("tns", values[1], "tool-configured time unit");
        }
        else if (identity.Tool == PhysicalTool.OpenRoad)
        {
            // Optional conservative extraction from report_design_area; other logs stay text only.
            bool foundAreaLine = false;
            foreach (string line in body.Split('\n'))
            {
                Match match = OpenRoadArea.Match(line.TrimEnd('\r'));
                if (!match.Success) continue;
                // Multiple area summaries in one capture might describe
                // different design stages. Refuse rather than silently choosing
                // an arbitrary first value and labeling it current target PPA.
                Require(!foundAreaLine, "Ambiguous repeated OpenROAD design area");
                foundAreaLine = true;
                if (double.TryParse(match.Groups["area"].Value, NumberStyles.Float,
                        CultureInfo.InvariantCulture, out double area) &&
                    double.TryParse(match.Groups["util"].Value, NumberStyles.Float,
                        CultureInfo.InvariantCulture, out double util) &&
                    double.IsFinite(area) && double.IsFinite(util) && util is >= 0 and <= 100)
                {
                    Add("design-area", area, "um^2");
                    Add("utilization", util, "%");
                }
            }
        }
        // nextpnr logs vary by target/device. Show text and pinned identity, not inferred PPA.
        return new(identity, body, Array.AsReadOnly(metrics.ToArray()),
            "READ ONLY / UNQUALIFIED — matching local bytes and tool pins do not establish timing closure, physical sign-off or verified RTL.");
    }

    private static bool IsSha(string? x) => x is { Length: 64 } && x.All(Uri.IsHexDigit);
    private static bool Same(string a, string b) =>
        string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    private static void RequirePinnedPair(string? report, string? current, string name)
    {
        Require(IsSha(report) && IsSha(current) && Same(report!, current!),
            "Missing or stale " + name + " constraints");
    }
    private static void Require([DoesNotReturnIf(false)] bool condition, string error)
    {
        if (!condition) throw new InvalidDataException("Blocked: " + error);
    }
}
