// External HDL parse/lint diagnostic import for slang/Verible; never auto-modifies source.
// Contract-only extension point: no viewer is launched and no proof is accepted.
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace CircuitWeave.Studio.RtlSource.External;

/// <summary>External diagnostic with exact source position and independent format marker.</summary>
public sealed record HdlExternalDiagnostic(string DiagnosticId, string Severity,
    string Message, HdlExternalLocation? Location, string ToolVersion)
{
    /// <summary>Optional inclusive-start / exclusive-end UTF-16 range, 1-based.</summary>
    public int? EndLine { get; init; }
    public int? EndColumn { get; init; }

    /// <summary>False when a server did not attach a document version to its observation.</summary>
    public bool DocumentVersionConfirmed { get; init; } = true;
}

/// <summary>Future read-only diagnostic source for pinned HDL snapshots and rulesets.</summary>
public interface IExternalHdlDiagnosticSource
{
    Task<IReadOnlyList<HdlExternalDiagnostic>> InspectAsync(
        HdlSourceSnapshot source, string RulesetDigest, CancellationToken cancellationToken);
}
