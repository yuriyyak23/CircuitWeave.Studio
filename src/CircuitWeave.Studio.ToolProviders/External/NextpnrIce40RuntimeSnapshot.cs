// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.ObjectModel;
using System.Security.Cryptography;
using System.Text;

namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>
/// Passive runtime inventory for the locked Windows x64 nextpnr-ice40 bundle:
/// static PE imports, the bounded Qt plugin tree and its discovered local imports.
/// It is not OS loader qualification and authorizes no action.
/// </summary>
public sealed class NextpnrIce40RuntimeSnapshot
{
    public const long MaximumTotalBytes = 768L * 1024 * 1024;
    public const int MaximumFileCount = 64;

    private static readonly string[] RuntimeDlls =
    [
        "iconv.dll", "icudata76.dll", "icui18n76.dll", "icuuc76.dll",
        "libboost_program_options-mt-x64.dll", "libboost_thread-mt-x64.dll",
        "libbz2-1.dll", "libcrypto-3-x64.dll", "libexpat-1.dll", "libfontconfig-1.dll", "libfreetype-6.dll",
        "libgcc_s_seh-1.dll", "libglib-2.0-0.dll", "libharfbuzz-0.dll", "libintl-8.dll",
        "libjpeg-62.dll", "libpcre2-16-0.dll", "libpcre2-8-0.dll", "libpng16-16.dll",
        "libpq.dll", "libpython3.11.dll", "libsqlite3-0.dll", "libssl-3-x64.dll",
        "libstdc++-6.dll", "libwinpthread-1.dll", "Qt6Core.dll", "Qt6Gui.dll",
        "Qt6Network.dll", "Qt6OpenGL.dll", "Qt6OpenGLWidgets.dll", "Qt6Sql.dll",
        "Qt6Widgets.dll", "zlib1.dll"
    ];

    private static readonly string[] QtPluginFiles =
    [
        "generic/qtuiotouchplugin.dll",
        "imageformats/qgif.dll", "imageformats/qico.dll", "imageformats/qjpeg.dll",
        "networkinformation/qnetworklistmanager.dll",
        "platforms/qdirect2d.dll", "platforms/qminimal.dll", "platforms/qoffscreen.dll",
        "platforms/qwindows.dll",
        "sqldrivers/qsqlite.dll", "sqldrivers/qsqlodbc.dll", "sqldrivers/qsqlpsql.dll",
        "styles/qmodernwindowsstyle.dll",
        "tls/qcertonlybackend.dll", "tls/qopensslbackend.dll", "tls/qschannelbackend.dll"
    ];

    private static readonly string[] QtPluginDirectories =
    [ "generic", "imageformats", "networkinformation", "platforms", "sqldrivers", "styles", "tls" ];

    private const int MaximumPluginTreeEntries = 128;

    public static IReadOnlyList<string> RequiredFileKeys { get; } = Array.AsReadOnly(
        new[] { "bin/nextpnr-ice40.exe" }
            .Concat(RuntimeDlls.Select(name => "lib/" + name))
            .Concat(QtPluginFiles.Select(name => "lib/qt6/plugins/" + name)).ToArray());

    private NextpnrIce40RuntimeSnapshot(string suiteRoot,
        SortedDictionary<string, string> fileSha256, NextpnrPythonRuntimeSnapshot python)
    {
        SuiteRoot = suiteRoot;
        FileSha256 = new ReadOnlyDictionary<string, string>(fileSha256);
        Python = python;
        IdentitySha256 = ComputeIdentity(fileSha256, python.IdentitySha256, python.FileCount, python.TotalBytes);
    }

    public string SuiteRoot { get; }
    public IReadOnlyDictionary<string, string> FileSha256 { get; }
    public string IdentitySha256 { get; }
    public NextpnrPythonRuntimeSnapshot Python { get; }

    public static async Task<NextpnrIce40RuntimeSnapshot> CaptureAsync(string executablePath,
        CancellationToken token = default)
    {
        string executable = SafeToolPaths.RequireCanonicalAbsolute(executablePath);
        if (!Path.GetFileName(executable).Equals("nextpnr-ice40.exe", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("nextpnr runtime inventory requires the pinned nextpnr-ice40.exe.");
        string bin = Path.GetDirectoryName(executable)!;
        string suiteRoot = SafeToolPaths.RequireCanonicalAbsolute(Directory.GetParent(bin)?.FullName ??
            throw new InvalidDataException("nextpnr-ice40 must be below its package bin directory."));
        string library = Path.Combine(suiteRoot, "lib");
        string pluginRoot = Path.Combine(library, "qt6", "plugins");
        SafeToolPaths.CheckComponentsNoLinks(executable, directory: false);
        SafeToolPaths.CheckComponentsNoLinks(library, directory: true);
        SafeToolPaths.CheckComponentsNoLinks(pluginRoot, directory: true);

        SortedDictionary<string, string> hashes = new(StringComparer.Ordinal)
        {
            ["bin/nextpnr-ice40.exe"] = await HashBoundedAsync(executable, token)
        };
        long total = new FileInfo(executable).Length;
        foreach (string name in RuntimeDlls)
        {
            token.ThrowIfCancellationRequested();
            string path = Path.Combine(library, name);
            SafeToolPaths.CheckComponentsNoLinks(path, directory: false);
            await using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read,
                64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
            long length = stream.Length;
            total = checked(total + length);
            if (length is < 1 or > MaximumTotalBytes || total > MaximumTotalBytes)
                throw new InvalidDataException("nextpnr runtime exceeds its per-file or aggregate size bound.");
            byte[] digest = await SHA256.HashDataAsync(stream, token);
            if (stream.Length != length)
                throw new InvalidDataException("STALE: nextpnr runtime changed while reading.");
            hashes.Add("lib/" + name, Convert.ToHexString(digest));
        }

        HashSet<string> expectedPluginKeys = QtPluginFiles.ToHashSet(StringComparer.Ordinal);
        HashSet<string> observedPluginKeys = new(StringComparer.Ordinal);
        HashSet<string> expectedPluginDirectories = QtPluginDirectories.ToHashSet(StringComparer.Ordinal);
        HashSet<string> observedPluginDirectories = new(StringComparer.Ordinal);
        Stack<string> directories = new();
        directories.Push(pluginRoot);
        int entries = 0;
        while (directories.Count > 0)
        {
            token.ThrowIfCancellationRequested();
            string directory = directories.Pop();
            SafeToolPaths.CheckComponentsNoLinks(directory, directory: true);
            foreach (string childDirectory in Directory.EnumerateDirectories(directory))
            {
                if (++entries > MaximumPluginTreeEntries)
                    throw new InvalidDataException("nextpnr Qt plugin tree exceeds its entry bound.");
                SafeToolPaths.CheckComponentsNoLinks(childDirectory, directory: true);
                string relativeDirectory = Path.GetRelativePath(pluginRoot, childDirectory).Replace('\\', '/');
                if (!expectedPluginDirectories.Contains(relativeDirectory) ||
                    !observedPluginDirectories.Add(relativeDirectory))
                    throw new InvalidDataException("nextpnr Qt plugin tree contains an unexpected directory.");
                directories.Push(childDirectory);
            }
            foreach (string file in Directory.EnumerateFiles(directory))
            {
                if (++entries > MaximumPluginTreeEntries)
                    throw new InvalidDataException("nextpnr Qt plugin tree exceeds its entry bound.");
                SafeToolPaths.CheckComponentsNoLinks(file, directory: false);
                string relative = Path.GetRelativePath(pluginRoot, file).Replace('\\', '/');
                if (!expectedPluginKeys.Contains(relative) || !observedPluginKeys.Add(relative))
                    throw new InvalidDataException("nextpnr Qt plugin tree contains an unexpected or aliased file.");
            }
        }
        if (!observedPluginKeys.SetEquals(expectedPluginKeys) ||
            !observedPluginDirectories.SetEquals(expectedPluginDirectories))
            throw new InvalidDataException("nextpnr Qt plugin tree is incomplete or stale.");

        foreach (string name in QtPluginFiles)
        {
            token.ThrowIfCancellationRequested();
            string path = Path.Combine(pluginRoot, name.Replace('/', Path.DirectorySeparatorChar));
            await using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read,
                64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
            long length = stream.Length;
            total = checked(total + length);
            if (length is < 1 or > MaximumTotalBytes || total > MaximumTotalBytes)
                throw new InvalidDataException("nextpnr runtime exceeds its per-file or aggregate size bound.");
            byte[] digest = await SHA256.HashDataAsync(stream, token);
            if (stream.Length != length)
                throw new InvalidDataException("STALE: nextpnr Qt plugin changed while reading.");
            hashes.Add("lib/qt6/plugins/" + name, Convert.ToHexString(digest));
        }
        SafeToolPaths.CheckComponentsNoLinks(library, directory: true);
        NextpnrPythonRuntimeSnapshot python = await NextpnrPythonRuntimeSnapshot.CaptureAsync(executable, token);
        total = checked(total + python.TotalBytes);
        if (total > MaximumTotalBytes)
            throw new InvalidDataException("nextpnr runtime including embedded Python exceeds its aggregate size bound.");
        return new NextpnrIce40RuntimeSnapshot(suiteRoot, hashes, python);
    }

    private static async Task<string> HashBoundedAsync(string path, CancellationToken token)
    {
        await using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        if (stream.Length is < 1 or > MaximumTotalBytes)
            throw new InvalidDataException("nextpnr executable exceeds its runtime size bound.");
        long length = stream.Length;
        byte[] digest = await SHA256.HashDataAsync(stream, token);
        if (stream.Length != length) throw new InvalidDataException("STALE: nextpnr executable changed while reading.");
        return Convert.ToHexString(digest);
    }

    public static string ComputeIdentity(IReadOnlyDictionary<string, string> hashes)
    {
        ArgumentNullException.ThrowIfNull(hashes);
        if (hashes.Count != RequiredFileKeys.Count ||
            !hashes.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(RequiredFileKeys))
            throw new InvalidDataException("nextpnr runtime identity requires the exact bounded DLL and Qt plugin inventory.");
        foreach (KeyValuePair<string, string> entry in hashes)
            if (entry.Value is not { Length: 64 } || entry.Value.Any(c => !Uri.IsHexDigit(c)))
                throw new InvalidDataException("nextpnr runtime contains an invalid SHA-256 pin.");
        string canonical = string.Join('\n', hashes.OrderBy(x => x.Key, StringComparer.Ordinal)
            .Select(x => x.Key + ":" + x.Value.ToUpperInvariant())) + "\n";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }

    public static string ComputeIdentity(IReadOnlyDictionary<string, string> hashes,
        string pythonIdentitySha256, int pythonFileCount, long pythonTotalBytes)
    {
        if (pythonIdentitySha256 is not { Length: 64 } || pythonIdentitySha256.Any(c => !Uri.IsHexDigit(c)) ||
            pythonFileCount is < 1 or > NextpnrPythonRuntimeSnapshot.MaximumFileCount ||
            pythonTotalBytes is < 1 or > NextpnrPythonRuntimeSnapshot.MaximumTotalBytes)
            throw new InvalidDataException("nextpnr runtime identity has invalid embedded Python metadata.");
        string canonical = ComputeIdentity(hashes) + "\npython3.11/tree:" +
            pythonFileCount.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" +
            pythonTotalBytes.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" + pythonIdentitySha256.ToUpperInvariant() + "\n";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }

    public bool Matches(NextpnrIce40RuntimeProfile profile)
    {
        if (profile is null || !SafeToolPaths.Equal(SuiteRoot, profile.SuiteRoot) ||
            FileSha256.Count != profile.FileSha256.Count)
            return false;

        try
        {
            string declaredIdentity = ComputeIdentity(profile.FileSha256,
                profile.PythonTreeIdentitySha256, profile.PythonFileCount, profile.PythonTotalBytes);
            if (!string.Equals(declaredIdentity, profile.IdentitySha256, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(IdentitySha256, declaredIdentity, StringComparison.OrdinalIgnoreCase) ||
                !Python.Matches(profile))
                return false;

            foreach (KeyValuePair<string, string> captured in FileSha256)
            {
                if (!profile.FileSha256.TryGetValue(captured.Key, out string? declaredPin) ||
                    !CryptographicOperations.FixedTimeEquals(Convert.FromHexString(captured.Value),
                        Convert.FromHexString(declaredPin)))
                    return false;
            }
            return true;
        }
        catch (InvalidDataException)
        {
            // Profile records are public and may be constructed outside the strict JSON reader.
            return false;
        }
    }
}
