using System.Collections.Immutable;

namespace CircuitWeave.Studio.Integration.External.IpViews;

/// <summary>Plain-text native-UI row model: never HTML, command, URI or action descriptors.</summary>
public sealed record IpReadOnlyRow(string CoreId, string Section, string Label,
    string Value, string TrustLabel);

/// <summary>
/// Turns one validated immutable candidate into a deterministic, non-interactive
/// catalog/register table for a future native WinUI presenter. No UI-owned state.
/// </summary>
public static class IpCatalogReadOnlyRows
{
    public static ImmutableArray<IpReadOnlyRow> Build(IpCatalogCandidateSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (snapshot.SchemaVersion != IpCatalogCandidateReader.FixtureSchema ||
            snapshot.TrustLabel != "FIXTURE CANDIDATE / UNQUALIFIED / NOT RUN" ||
            snapshot.Cores.IsDefaultOrEmpty || snapshot.Cores.Length > 256)
            throw new InvalidDataException("Unrecognized or oversized fixture projection.");
        ImmutableArray<IpReadOnlyRow>.Builder rows = ImmutableArray.CreateBuilder<IpReadOnlyRow>();
        foreach (IpCoreView? core in snapshot.Cores)
        {
            if (core is null || core.Qualification is not ("Unqualified" or "Blocked"))
                throw new InvalidDataException("A candidate-only row cannot display qualification.");
            void Add(string section, string label, string value) =>
                rows.Add(new(core.CoreId, section, label, value,
                    "FIXTURE CANDIDATE · " + core.Qualification + " · NOT RUN"));
            Add("Identity", "Producer / kind", core.Producer + " / " + core.Kind);
            Add("Identity", "Pinned revision", core.LockedRevision);
            Add("License", "SPDX (declared, not audited)", core.SpdxIdentifier);
            Add("License", "NOTICE reference (not opened)", core.NoticePath);
            foreach (IpDependencyView dep in core.Dependencies)
                Add("Dependency", dep.CoreId,
                    "revision=" + dep.LockedRevision + "; contentSHA256=" + dep.ContentDigest);
            foreach (IpFileView file in core.Files)
                Add("Fileset", file.Path,
                    "role=" + file.Role + "; SHA256=" + file.Sha256);
            foreach (IpParameterView parameter in core.Parameters)
                Add("Parameter", parameter.Name, parameter.Value);
            if (core.Bus is { } bus)
            {
                Add("Bus", "Protocol", bus.Protocol);
                Add("Bus", "Memory range", Range(bus.MemoryBase, bus.MemorySize));
                Add("Bus", "Latency cycles (declared)", bus.LatencyCycles.ToString());
                Add("Bus", "Clock", bus.Clock);
                Add("Bus", "Reset", bus.Reset + " (" + bus.ResetPolarity + ")");
            }
            if (core.Csr is { } csr)
            {
                Add("CSR", "Register window", Range(csr.BaseAddress, csr.SizeBytes));
                foreach (IpRegisterView reg in csr.Registers)
                    Add("Register", reg.Name,
                        "offset=0x" + reg.OffsetBytes.ToString("X") +
                        "; bits=" + reg.WidthBits +
                        "; access=" + reg.Access +
                        "; reset=0x" + reg.ResetValue.ToString("X"));
            }
        }
        return rows.ToImmutable();
    }

    private static string Range(ulong baseAddress, ulong length) =>
        "base=0x" + baseAddress.ToString("X") + "; bytes=0x" + length.ToString("X");
}
