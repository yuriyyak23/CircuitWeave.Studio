using System.Security.Cryptography;

namespace CircuitWeave.Studio.ToolProviders.External;

public enum PythonEdaPackageSetState
{
    NotDeclared,
    NotDeveloperOnly,
    DeclarationMismatch,
    DeclaredPackagesMatchObserved,
    DeclaredPackagesMissing,
    DeclaredPackageVersionMismatch
}

public sealed record PythonEdaPackageRequirement(string Name, string ExpectedVersion,
    string? ObservedVersion, bool Matches);

/// <summary>
/// Read-only comparison of the untrusted python-eda installation declaration with an
/// explicitly captured Python/venv snapshot. It never imports or executes Python packages.
/// </summary>
public sealed record PythonEdaPackageInspection(PythonEdaPackageSetState State,
    IReadOnlyList<PythonEdaPackageRequirement> Requirements, string RuntimeSnapshotSha256)
{
    /// <summary>Python EDA metadata is not a registered executable or launch capability.</summary>
    public bool GrantsLaunchCapability => false;
}

public static class PythonEdaPackageInspector
{
    public static async Task<PythonEdaPackageInspection> InspectAsync(
        InstalledToolDeclaration? declaration, PythonRuntimeSnapshot snapshot,
        CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (declaration is null)
            return Result(PythonEdaPackageSetState.NotDeclared, [], snapshot);
        if (!string.Equals(declaration.Id, "python-eda", StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(declaration.Kind, "venv", StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(declaration.Status, "installed-dev-only", StringComparison.OrdinalIgnoreCase))
            return Result(PythonEdaPackageSetState.NotDeveloperOnly, [], snapshot);

        string declaredVenv, executable;
        try
        {
            declaredVenv = SafeToolPaths.RequireCanonicalAbsolute(declaration.DeclaredPath);
            executable = SafeToolPaths.RequireCanonicalAbsolute(declaration.DeclaredExecutable);
            if (!SafeToolPaths.Equal(declaredVenv, snapshot.VenvDirectory) ||
                !SafeToolPaths.IsWithin(snapshot.VenvDirectory, executable))
                return Result(PythonEdaPackageSetState.DeclarationMismatch, [], snapshot);
            SafeToolPaths.CheckComponentsNoLinks(executable, directory: false);
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or
            System.Security.SecurityException or NotSupportedException)
        {
            return Result(PythonEdaPackageSetState.DeclarationMismatch, [], snapshot);
        }

        string executableKey = "venv/" + Path.GetRelativePath(snapshot.VenvDirectory, executable).Replace('\\', '/');
        string? capturedExecutableSha = snapshot.FileSha256
            .Where(x => string.Equals(x.Key, executableKey,
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            .Select(x => x.Value).SingleOrDefault();
        if (capturedExecutableSha is null ||
            declaration.ExecutableSha256.Length != 64 || !declaration.ExecutableSha256.All(Uri.IsHexDigit) ||
            !CryptographicOperations.FixedTimeEquals(Convert.FromHexString(capturedExecutableSha),
                Convert.FromHexString(declaration.ExecutableSha256)))
            return Result(PythonEdaPackageSetState.DeclarationMismatch, [], snapshot);

        if (!TryParseRequirements(declaration.Requirements, out List<(string Name, string Version)>? requirements))
            return Result(PythonEdaPackageSetState.DeclarationMismatch, [], snapshot);

        await snapshot.RequireCurrentAsync(token).ConfigureAwait(false);
        IReadOnlyList<PythonPackageObservation> packages = await PythonPackageInventory.ReadAsync(snapshot, token)
            .ConfigureAwait(false);
        Dictionary<string, PythonPackageObservation> observed = new(StringComparer.Ordinal);
        foreach (PythonPackageObservation package in packages)
        {
            token.ThrowIfCancellationRequested();
            string normalized = NormalizeName(package.Name);
            if (!observed.TryAdd(normalized, package))
                throw new InvalidDataException("Duplicate normalized Python package name.");
        }
        await snapshot.RequireCurrentAsync(token).ConfigureAwait(false);

        List<PythonEdaPackageRequirement> comparisons = new(requirements.Count);
        foreach ((string Name, string Version) requirement in requirements)
        {
            token.ThrowIfCancellationRequested();
            observed.TryGetValue(NormalizeName(requirement.Name), out PythonPackageObservation? package);
            comparisons.Add(new(requirement.Name, requirement.Version, package?.Version,
                package is not null && string.Equals(package.Version, requirement.Version, StringComparison.Ordinal)));
        }
        PythonEdaPackageSetState state = comparisons.Any(x => x.ObservedVersion is null)
            ? PythonEdaPackageSetState.DeclaredPackagesMissing
            : comparisons.Any(x => !x.Matches)
                ? PythonEdaPackageSetState.DeclaredPackageVersionMismatch
                : PythonEdaPackageSetState.DeclaredPackagesMatchObserved;
        return Result(state, comparisons.AsReadOnly(), snapshot);
    }

    private static PythonEdaPackageInspection Result(PythonEdaPackageSetState state,
        IReadOnlyList<PythonEdaPackageRequirement> requirements, PythonRuntimeSnapshot snapshot) =>
        new(state, requirements, snapshot.IdentitySha256);

    private static bool TryParseRequirements(string text,
        out List<(string Name, string Version)> requirements)
    {
        requirements = [];
        if (string.IsNullOrWhiteSpace(text) || text.Length > 4096) return false;
        HashSet<string> names = new(StringComparer.Ordinal);
        foreach (string item in text.Split(',', StringSplitOptions.TrimEntries))
        {
            int separator = item.IndexOf("==", StringComparison.Ordinal);
            if (separator <= 0 || separator != item.LastIndexOf("==", StringComparison.Ordinal) ||
                separator + 2 >= item.Length) return false;
            string name = item[..separator], version = item[(separator + 2)..];
            if (name.Length > 128 || version.Length > 128 ||
                !name.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-') ||
                !version.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-' or '+' or '!') ||
                !names.Add(NormalizeName(name))) return false;
            requirements.Add((name, version));
            if (requirements.Count > 64) return false;
        }
        return requirements.Count > 0;
    }

    private static string NormalizeName(string name) => new(name
        .Where(c => c is not ('.' or '_' or '-'))
        .Select(char.ToLowerInvariant).ToArray());
}
