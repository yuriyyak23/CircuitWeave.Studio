// SPDX-License-Identifier: GPL-3.0-only
using System.Security.AccessControl;
using System.Security.Principal;
using System.Runtime.Versioning;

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

    private static string StagingRoot(string localAppData, bool compactPath) => compactPath
        ? Path.Combine(localAppData, "cwstg")
        : Path.Combine(localAppData, "CircuitWeaveStudio", "private-stages");

    [SupportedOSPlatform("windows")]
    public static DirectoryInfo Create(string prefix, bool compactPath)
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
        if (Directory.Exists(path)) throw new IOException("Private Windows tool stage name collision.");
        Directory.CreateDirectory(path);
        SafeToolPaths.CheckComponentsNoLinks(path, directory: true);
        VerifyNoUntrustedWriters(new DirectoryInfo(path), user, system, administrators);
        return new DirectoryInfo(path);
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
