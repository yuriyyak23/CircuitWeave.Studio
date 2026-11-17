// Read-only SBY/EQY/MCY report decoding with untrusted raw statuses.
// Contract-only extension point: no viewer is launched and no proof is accepted.
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace CircuitWeave.Studio.EvidenceExplorer.External;

/// <summary>Names a typed external formal artifact without asserting success.</summary>
public sealed record ExternalFormalReportRequest(string ArtifactDigest, string ToolId,
    string ReportFormatVersion, string? ExpectedRtlDigest, string? ExpectedPropertySetDigest)
{
    /// <summary>Observed selected report directory name, used only to normalize SBY's relative witness prefix.</summary>
    public string? SbyRunDirectoryName { get; init; }
}

/// <summary>Observed formal result; raw verdict is not a trusted verified-status enum.</summary>
public sealed record ExternalFormalReportObservation(string ToolId, string RawVerdict,
    string? WitnessDigest, string? AssumptionsDigest, string? PropertySetDigest,
    IReadOnlyList<string> DiagnosticCodes);

/// <summary>Future typed read-only SBY/EQY/MCY report parser; never grants VerifiedEvidence.</summary>
public interface IExternalFormalReportReader
{
    Task<ExternalFormalReportObservation> ReadAsync(ExternalFormalReportRequest request,
        CancellationToken cancellationToken);
}
