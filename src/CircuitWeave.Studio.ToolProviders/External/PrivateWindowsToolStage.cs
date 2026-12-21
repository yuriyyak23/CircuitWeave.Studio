// SPDX-License-Identifier: GPL-3.0-only
using System.Security.AccessControl;
using System.Security.Principal;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>Creates Windows tool staging directories beneath the current user's protected LocalAppData tree.</summary>
internal static class PrivateWindowsToolStage
{
    [SupportedOSPlatform("windows")]
    private static FileSystemRights WriteRights => FileSystemRights.WriteData | FileSystemRights.AppendData |
        FileSystemRights.WriteAttributes | FileSystemRights.WriteExtendedAttributes | FileSystemRights.Delete |
        FileSystemRights.DeleteSubdirectoriesAndFiles | FileSystemRights.ChangePermissions |
        FileSystemRights.TakeOwnership | FileSystemRights.CreateDirectories | FileSystemRights.CreateFiles;

    [SupportedOSPlatform("windows")]
    public static DirectoryInfo Create(string prefix) => Create(prefix, compactPath: false);

    [SupportedOSPlatform("windows")]
    public static void RequireOutsideProject(string projectRoot)
    {
        string appData = Path.GetFullPath(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
        foreach (bool compact in new[] { true, false })
        {
            string stage = StagingRoot(appData, compact);
            if (SafeToolPaths.IsWithin(projectRoot, stage) || SafeToolPaths.IsWithin(stage, projectRoot) ||
                string.Equals(Path.TrimEndingDirectorySeparator(projectRoot), stage, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Choose a source tree disjoint from private capture and producer staging.");
        }
    }

    // Keep a no-delete handle across stage creation, execution and publication, including
    // gaps between runtime leases. Only the original owner may remove this directory.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string,
        Microsoft.Win32.SafeHandles.SafeFileHandle> OwnedRoots = new(StringComparer.Ordinal);

    [SupportedOSPlatform("windows")]
    internal static DirectoryInfo CreateOwned(string prefix, bool compactPath = false)
    {
        DirectoryInfo stage = CreateLeased(prefix, compactPath, out SafeFileHandle lease);
        if (OwnedRoots.TryAdd(stage.FullName, lease)) return stage;
        lease.Dispose();
        throw new IOException("Duplicate private tool stage ownership.");
    }

    // Never walk or delete a stage while a guest process could still be writing to it.
    internal static void AbandonOwned(string path)
    {
        if (OwnedRoots.TryRemove(path, out SafeFileHandle? handle)) handle.Dispose();
    }

    internal static async Task ReleaseStageAsync(string? stageRoot, bool processCleanupConfirmed,
        IReadOnlyList<PinnedRuntimeLease> leases)
    {
        Exception? failure = null;
        for (int i = leases.Count - 1; i >= 0; i--)
        {
            try { await leases[i].DisposeAsync().ConfigureAwait(false); }
            catch (Exception ex) { failure ??= ex; }
        }
        if (failure is not null || !processCleanupConfirmed)
        {
            if (stageRoot is not null) AbandonOwned(stageRoot);
            if (failure is not null)
                throw new WslCleanupUnconfirmedException("Runtime lease cleanup unconfirmed. Stage retained.", failure);
            return;
        }
        if (stageRoot is null) return;
        try { RemoveOwned(stageRoot); }
        catch (Exception ex)
        {
            throw new WslCleanupUnconfirmedException("WSL stage cleanup could not be confirmed.", ex);
        }
    }

    internal static void VerifyCatalogDirectory(string path)
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("RAM package staging requires Windows ACLs.");
        SafeToolPaths.CheckComponentsNoLinks(path, directory: true);
        using WindowsIdentity identity = WindowsIdentity.GetCurrent();
        VerifyNoUntrustedWriters(new DirectoryInfo(path),
            identity.User ?? throw new UnauthorizedAccessException("Missing user identity."),
            new(WellKnownSidType.LocalSystemSid, null), new(WellKnownSidType.BuiltinAdministratorsSid, null));
    }

    // The caller holds the verified parent. Never adopt an existing staging name.
    internal static SafeFileHandle CreateCatalogStage(SafeFileHandle parent, string path)
    {
        SafeFileHandle owner = PinnedRuntimeLease.CreateStageRoot(parent, path);
        try
        {
            VerifyCatalogDirectory(path);
            if (Directory.EnumerateFileSystemEntries(path).Any())
                throw new IOException("New catalog staging is not empty.");
            return owner;
        }
        catch
        {
            owner.Dispose();
            throw;
        }
    }

    internal static void RemoveOwned(string path)
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("Private tool staging requires Windows ACLs.");
        if (!OwnedRoots.TryRemove(path, out SafeFileHandle? lease))
            throw new UnauthorizedAccessException("No live private tool stage lease.");
        RemoveLeasedDirectory(path, lease);
    }

    internal static void RemoveFailedCatalogStage(string path, SafeFileHandle lease, Exception failure)
    {
        try { RemoveLeasedDirectory(path, lease); }
        catch (Exception cleanup) when (cleanup is not OutOfMemoryException)
        {
            throw new ToolCleanupUnconfirmedException("Catalog staging cleanup could not be confirmed.",
                new AggregateException(failure, cleanup));
        }
    }

    internal static void RemoveLeasedDirectory(string path, Microsoft.Win32.SafeHandles.SafeFileHandle lease)
    {
        if (lease.IsClosed || lease.IsInvalid)
            throw new UnauthorizedAccessException("Stage ownership is no longer established.");
        using (lease)
        {
            VerifyCatalogDirectory(path);
            using SafeFileHandle witness = PinnedRuntimeLease.ObserveCatalogMove(path);
            PinnedRuntimeLease.RequireCatalogDestination(lease, witness);
            RemoveStageContents(path);
            // All child traversal is complete before releasing the rename guard.
            lease.Dispose();
            PinnedRuntimeLease.DeleteEmptyStageRoot(path, witness);
        }
    }

    // The root lease remains live throughout. Pin each directory before descending
    // and each file before deletion. A late arrival is never swept by a second walk.
    private static void RemoveStageContents(string path)
    {
        // SDK closure (20k files + 20k directories), project and publication trees.
        const int maximumEntries = 65_536;
        List<SafeFileHandle> entries = new();
        Stack<DirectoryInfo> pending = new();
        pending.Push(new DirectoryInfo(path));
        try
        {
            while (pending.TryPop(out DirectoryInfo? parent))
            {
                foreach (FileSystemInfo entry in parent.EnumerateFileSystemInfos())
                {
                    if (entries.Count >= maximumEntries)
                        throw new IOException("Private staging cleanup inventory exceeds its bound.");
                    if ((entry.Attributes & FileAttributes.ReparsePoint) != 0)
                        throw new UnauthorizedAccessException("Reparse point in private tool stage.");
                    SafeFileHandle handle = PinnedRuntimeLease.HoldStageEntryForDeletion(
                        entry.FullName, entry is DirectoryInfo);
                    try { entries.Add(handle); }
                    catch { handle.Dispose(); throw; }
                    if (entry is DirectoryInfo child) pending.Push(child);
                }
            }

            // Parents precede all descendants in the inventory. Close each deleted
            // object before requesting disposition on its containing directory.
            while (entries.Count != 0)
            {
                SafeFileHandle handle = entries[^1];
                PinnedRuntimeLease.MarkStageEntryForDeletion(handle);
                handle.Dispose();
                entries.RemoveAt(entries.Count - 1);
            }
        }
        finally
        {
            for (int i = entries.Count - 1; i >= 0; --i) entries[i].Dispose();
        }
    }

    private static string StagingRoot(string localAppData, bool compactPath) => compactPath
        ? Path.Combine(localAppData, "cwstg")
        : Path.Combine(localAppData, "CircuitWeaveStudio", "private-stages");

    [SupportedOSPlatform("windows")]
    public static DirectoryInfo Create(string prefix, bool compactPath)
    {
        DirectoryInfo stage = CreateLeased(prefix, compactPath, out SafeFileHandle lease);
        lease.Dispose();
        return stage;
    }

    [SupportedOSPlatform("windows")]
    private static DirectoryInfo CreateLeased(string prefix, bool compactPath, out SafeFileHandle lease)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Private tool staging requires Windows ACLs.");
        if (string.IsNullOrWhiteSpace(prefix) || prefix.Length > 48 || prefix.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-'))
            throw new ArgumentException("Invalid private tool stage prefix.", nameof(prefix));

        SecurityIdentifier user = WindowsIdentity.GetCurrent().User ??
            throw new InvalidOperationException("Current Windows user SID is unavailable.");
        SecurityIdentifier system = new(WellKnownSidType.LocalSystemSid, null);
        SecurityIdentifier administrators = new(WellKnownSidType.BuiltinAdministratorsSid, null);
        string localAppData = Path.GetFullPath(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
        SafeToolPaths.CheckComponentsNoLinks(localAppData, directory: true);
        VerifyNoUntrustedWriters(new DirectoryInfo(localAppData), user, system, administrators);

        // Full .NET SDK closures contain deeply nested analyzer and localized-resource paths.
        // Keep project-capture staging below MAX_PATH while retaining the same private ACL checks.
        string root = StagingRoot(localAppData, compactPath);
        Directory.CreateDirectory(root);
        SafeToolPaths.CheckComponentsNoLinks(root, directory: true);

        DirectorySecurity rootAcl = new();
        rootAcl.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        rootAcl.SetOwner(user);
        InheritanceFlags inherit = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
        rootAcl.AddAccessRule(new FileSystemAccessRule(user, FileSystemRights.FullControl, inherit,
            PropagationFlags.None, AccessControlType.Allow));
        rootAcl.AddAccessRule(new FileSystemAccessRule(system, FileSystemRights.FullControl, inherit,
            PropagationFlags.None, AccessControlType.Allow));
        rootAcl.AddAccessRule(new FileSystemAccessRule(administrators, FileSystemRights.FullControl, inherit,
            PropagationFlags.None, AccessControlType.Allow));
        new DirectoryInfo(root).SetAccessControl(rootAcl);
        VerifyNoUntrustedWriters(new DirectoryInfo(root), user, system, administrators);

        string path = Path.Combine(root, prefix + Guid.NewGuid().ToString("N"));
        using SafeFileHandle parent = PinnedRuntimeLease.HoldStageRoot(root);
        DirectoryInfo stage = new(path);
        lease = CreateCatalogStage(parent, path);
        return stage;
    }

    [SupportedOSPlatform("windows")]
    private static void VerifyNoUntrustedWriters(DirectoryInfo directory, SecurityIdentifier user,
        SecurityIdentifier system, SecurityIdentifier administrators)
    {
        DirectorySecurity acl = directory.GetAccessControl(AccessControlSections.Access | AccessControlSections.Owner);
        SecurityIdentifier? owner = acl.GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier;
        if (owner != user && owner != system && owner != administrators)
            throw new UnauthorizedAccessException("Private tool stage has an unexpected owner.");
        foreach (FileSystemAccessRule rule in acl.GetAccessRules(includeExplicit: true, includeInherited: true,
                     targetType: typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>())
        {
            if (rule.AccessControlType != AccessControlType.Allow || (rule.FileSystemRights & WriteRights) == 0) continue;
            SecurityIdentifier sid = (SecurityIdentifier)rule.IdentityReference;
            if (sid != user && sid != system && sid != administrators)
                throw new UnauthorizedAccessException("Private tool stage grants write access to an untrusted principal: " + sid.Value);
        }
    }
}
