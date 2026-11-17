// Typed read-only slang-server/LSP navigation requests with explicit pinned snapshot and source positions.
// Contract-only extension point: no viewer is launched and no proof is accepted.
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace CircuitWeave.Studio.RtlSource.External;

/// <summary>Exact source context for HDL language services; positions refer to a pinned snapshot.</summary>
public sealed record HdlSourceSnapshot(string SnapshotDigest, string SourceSetDigest,
    string TopModule, IReadOnlyList<string> SourceFiles, IReadOnlyList<string> IncludeDirectories,
    IReadOnlyDictionary<string, string> Defines);

/// <summary>Source location returned by an external parser, not a trusted mapping.</summary>
public sealed record HdlExternalLocation(string FileId, int Line, int Column,
    string? SymbolId, string SnapshotDigest)
{
    /// <summary>Exact pinned editor document version; absent versions are refused by EXT01.</summary>
    public int? DocumentVersion { get; init; }
}

/// <summary>Future read-only slang-server language service; no editing or executable source evaluation.</summary>
public interface IExternalHdlLanguageService
{
    Task<IReadOnlyList<HdlExternalLocation>> FindDefinitionsAsync(
        HdlSourceSnapshot source, HdlExternalLocation from, CancellationToken cancellationToken);
    Task<IReadOnlyList<HdlExternalLocation>> FindReferencesAsync(
        HdlSourceSnapshot source, HdlExternalLocation from, CancellationToken cancellationToken);
}
