using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;
using System.ComponentModel;
using System.Security.AccessControl;
using System.Text;
using CircuitWeave.Studio.ToolProviders;
using CircuitWeave.Studio.ToolProviders.External;

[SupportedOSPlatform("windows")]
internal static class StageMutationAppContainerProbe
{
    public static async Task RunAsync(string fixturePath)
    {
        if (!OperatingSystem.IsWindows() || System.Runtime.InteropServices.RuntimeInformation.OSArchitecture !=
                System.Runtime.InteropServices.Architecture.X64)
            throw new PlatformNotSupportedException("This probe requires Windows x64 AppContainer.");
        string fixture = Path.GetFullPath(fixturePath);
        if (!File.Exists(fixture) || !string.Equals(Path.GetFileName(fixture), "job-handle-probe.exe",
                StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Pass the locally built job-handle-probe.exe fixture.");

        DirectoryInfo root = Directory.CreateTempSubdirectory("cw-stage-race-");
        string stagePath = Path.Combine(root.FullName, "cw-slang-stage");
        string installPath = Path.Combine(root.FullName, "cw-slang-bin");
        Directory.CreateDirectory(stagePath);
        Directory.CreateDirectory(installPath);
        string stagedFile = Path.Combine(stagePath, "source.sv");
        string executable = Path.Combine(installPath, "job-handle-probe.exe");
        const string before = "module before_host_change; endmodule\n";
        const string after = "module after_host_change; endmodule\n";
        string profile = "CircuitWeave.EXT01.StageRace." + Guid.NewGuid().ToString("N");
        IntPtr sid = IntPtr.Zero;
        bool created = false;
        try
        {
            File.Copy(fixture, executable);
            await File.WriteAllTextAsync(stagedFile, before);
            // Positive control: the same actor can change the selected bytes before ACL setup.
            await File.WriteAllTextAsync(stagedFile, before + "// host writer positive control\n");
            if (!(await File.ReadAllTextAsync(stagedFile)).Contains("host writer positive control", StringComparison.Ordinal))
                throw new InvalidDataException("Host writer positive control failed.");
            await File.WriteAllTextAsync(stagedFile, before);

            int hr = WindowsSlangAppContainerRunner.Native.CreateAppContainerProfile(profile, profile,
                "Test-only mutable stage probe", IntPtr.Zero, 0, out sid);
            if (hr != 0) Marshal.ThrowExceptionForHR(hr);
            created = true;
            SecurityIdentifier containerSid = new SecurityIdentifier(sid);
            WindowsSlangAppContainerRunner.RestrictTree(installPath, containerSid);
            WindowsSlangAppContainerRunner.RestrictTree(stagePath, containerSid);

            // This is the production RestrictTree policy: host user FullControl and
            // AppContainer ReadAndExecute. The outside writer is intentionally same-user.
            await File.WriteAllTextAsync(stagedFile, after);
            if (await File.ReadAllTextAsync(stagedFile) != after)
                throw new InvalidDataException("Same-user stage write after ACL restriction was not visible.");

            string hash = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(executable)));
            string ReadFileArgument(string path) => "--read-file \"" + path + "\"";
            ToolLaunchSpec launch = new ToolLaunchSpec(executable, stagePath, [], new Dictionary<string, string>(),
                4096, hash, 0);
            using CancellationTokenSource deadline = new(TimeSpan.FromSeconds(15));
            ToolProcessResult observed = await WindowsSlangAppContainerRunner.RunOneShotAsync(executable,
                ReadFileArgument(stagedFile), launch, sid, deadline.Token);
            if (observed.ExitCode != 0 || observed.OutputTruncated || observed.StderrText.Length != 0 ||
                !string.Equals(observed.StdoutText, after, StringComparison.Ordinal))
                throw new InvalidDataException("AppContainer did not read the post-ACL host mutation: exit=" +
                    observed.ExitCode + ", stdout=" + observed.StdoutText + ", stderr=" + observed.StderrText);
            Console.WriteLine("NEGATIVE: same-user writer changed stage bytes after production AppContainer ACL setup; " +
                "the confined reader observed the replacement. This is not an EDA invocation.");

            string injectedFile = Path.Combine(stagePath, "injected-after-acl.sv");
            const string injected = "module injected_after_acl; endmodule\n";
            await File.WriteAllTextAsync(injectedFile, injected);
            ToolProcessResult added = await WindowsSlangAppContainerRunner.RunOneShotAsync(executable,
                ReadFileArgument(injectedFile), launch, sid, deadline.Token);
            if (added.ExitCode != 0 || added.OutputTruncated || added.StderrText.Length != 0 ||
                !string.Equals(added.StdoutText, injected, StringComparison.Ordinal))
                throw new InvalidDataException("AppContainer could not read same-user file added after ACL setup: " + added.StderrText);
            Console.WriteLine("NEGATIVE: same-user writer added a new stage file after ACL setup; the confined reader opened it.");

            using (SafeFileHandle directoryGuard = OpenDirectoryReadShare(stagePath))
            {
                string directoryGuardFile = Path.Combine(stagePath, "directory-handle-test.sv");
                bool creationDenied = false;
                try { await File.WriteAllTextAsync(directoryGuardFile, injected); }
                catch (Exception ex) when (ex is UnauthorizedAccessException or IOException) { creationDenied = true; }
                if (!creationDenied) File.Delete(directoryGuardFile);
                Console.WriteLine(creationDenied
                    ? "CANDIDATE: directory read-share handle denied a new entry."
                    : "CANDIDATE NEGATIVE: directory read-share handle did not deny a new entry.");
            }

            // Candidate mitigation experiment: a parent read handle that allows
            // only other readers should deny a newly opened same-user write handle
            // while still allowing the AppContainer reader.
            {
                await using FileStream readGuard = new FileStream(stagedFile, FileMode.Open, FileAccess.Read,
                    FileShare.Read, 4096, FileOptions.Asynchronous | FileOptions.SequentialScan);
                bool writerDenied = false;
                try { await File.WriteAllTextAsync(stagedFile, before); }
                catch (IOException) { writerDenied = true; }
                if (!writerDenied || await File.ReadAllTextAsync(stagedFile) != after)
                    throw new InvalidDataException("Read-share guard did not deny the same-user writer.");
                ToolProcessResult guarded = await WindowsSlangAppContainerRunner.RunOneShotAsync(executable,
                    ReadFileArgument(stagedFile), launch, sid, deadline.Token);
                if (guarded.ExitCode != 0 || guarded.OutputTruncated || guarded.StderrText.Length != 0 ||
                    !string.Equals(guarded.StdoutText, after, StringComparison.Ordinal))
                    throw new InvalidDataException("Read-share guard blocked the confined reader: " + guarded.StderrText);
                Console.WriteLine("CANDIDATE: held FileShare.Read handle denied a new host write and allowed the AppContainer read.");
            }

            using (FileStream preopenedWriter = new FileStream(stagedFile, FileMode.Open, FileAccess.Write,
                       FileShare.Read, 4096, FileOptions.Asynchronous | FileOptions.SequentialScan))
            {
                bool sealFailedClosed = false;
                try
                {
                    using FileStream lateGuard = new FileStream(stagedFile, FileMode.Open, FileAccess.Read,
                        FileShare.Read, 4096, FileOptions.Asynchronous | FileOptions.SequentialScan);
                }
                catch (IOException) { sealFailedClosed = true; }
                if (!sealFailedClosed)
                    throw new InvalidDataException("Read-share seal unexpectedly succeeded after a writer handle was opened.");
            }
            Console.WriteLine("CANDIDATE NEGATIVE: seal acquisition failed closed when a writer handle pre-existed.");

            SecurityIdentifier userSid = WindowsIdentity.GetCurrent().User ??
                throw new InvalidOperationException("Current user SID unavailable.");

            string stalePinRoot = Path.Combine(root.FullName, "cw-stage-stale-pin");
            Directory.CreateDirectory(stalePinRoot);
            string stalePinFile = Path.Combine(stalePinRoot, "source.sv");
            await File.WriteAllTextAsync(stalePinFile, "module stale; endmodule\n");
            bool stalePinRefused = false;
            try
            {
                await using WindowsAppContainerReadOnlyTreeLease unexpectedStaleLease =
                    await WindowsAppContainerReadOnlyTreeLease.AcquireAsync(stalePinRoot,
                        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                        { ["source.sv"] = new string('0', 64) }, [""], containerSid, deadline.Token);
            }
            catch (InvalidDataException ex) when (ex.Message.Contains("changed while", StringComparison.Ordinal))
            { stalePinRefused = true; }
            if (!stalePinRefused)
                throw new InvalidDataException("The sealed tree accepted a stale source SHA-256 pin.");
            Console.WriteLine("CANDIDATE: stale source SHA-256 was rejected before lease acquisition.");

            string extraEntryRoot = Path.Combine(root.FullName, "cw-stage-extra-entry");
            Directory.CreateDirectory(extraEntryRoot);
            await File.WriteAllTextAsync(Path.Combine(extraEntryRoot, "source.sv"), "module source; endmodule\n");
            await File.WriteAllTextAsync(Path.Combine(extraEntryRoot, "unexpected.sv"), "module unexpected; endmodule\n");
            bool extraEntryRefused = false;
            try
            {
                await using WindowsAppContainerReadOnlyTreeLease unexpectedEntryLease =
                    await WindowsAppContainerReadOnlyTreeLease.AcquireAsync(extraEntryRoot,
                        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                        { ["source.sv"] = Convert.ToHexString(SHA256.HashData(
                            await File.ReadAllBytesAsync(Path.Combine(extraEntryRoot, "source.sv")))) },
                        [""], containerSid, deadline.Token);
            }
            catch (InvalidDataException ex) when (ex.Message.Contains("differs from its expected", StringComparison.Ordinal))
            { extraEntryRefused = true; }
            if (!extraEntryRefused)
                throw new InvalidDataException("The sealed tree accepted an undeclared stage file.");
            Console.WriteLine("CANDIDATE: undeclared stage file was rejected by exact manifest comparison.");

            string raceRoot = Path.Combine(root.FullName, "cw-stage-race-window");
            string raceA = Path.Combine(raceRoot, "a");
            string raceB = Path.Combine(raceRoot, "b");
            Directory.CreateDirectory(raceA);
            Directory.CreateDirectory(raceB);
            string raceFileA = Path.Combine(raceA, "pin.sv");
            string raceFileB = Path.Combine(raceB, "pin.sv");
            const string raceTextA = "module path_a; endmodule\n";
            const string raceTextB = "module path_b; endmodule\n";
            await File.WriteAllTextAsync(raceFileA, raceTextA);
            await File.WriteAllTextAsync(raceFileB, raceTextB);
            Dictionary<string, string> racePins = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["a/pin.sv"] = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(raceFileA))),
                ["b/pin.sv"] = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(raceFileB)))
            };
            bool swapped = false;
            bool swapDenied = false;
            bool raceRefused = false;
            try
            {
                await using WindowsAppContainerReadOnlyTreeLease unexpectedLease =
                    await WindowsAppContainerReadOnlyTreeLease.AcquireWithTestBarrierAsync(raceRoot, racePins,
                        ["", "a", "b"], containerSid, null, () =>
                        {
                            string temporary = Path.Combine(raceRoot, "swap");
                            Directory.Move(raceA, temporary);
                            Directory.Move(raceB, raceA);
                            Directory.Move(temporary, raceB);
                            swapped = true;
                            // The helper must detect a completed path substitution even if an ACL policy changes.
                        }, deadline.Token);
            }
            catch (InvalidDataException) { raceRefused = true; }
            catch (UnauthorizedAccessException) { swapDenied = true; }
            catch (IOException ex) when (!swapped && (ex.HResult & 0xFFFF) is 5 or 32)
            { swapDenied = true; }
            if (!swapped && !swapDenied || swapped && !raceRefused)
                throw new InvalidDataException("Same-user subdirectory swap in the file-hash/directory-lock gap was neither denied nor detected.");
            Console.WriteLine(swapped
                ? "CANDIDATE: completed same-user subdirectory swap after hashing was rejected by post-lock SHA revalidation."
                : "CANDIDATE: same-user subdirectory replacement was denied by ACLs before directory handles were acquired.");

            // Positive control: on this NTFS volume the external sentinel is reachable through a hardlink.
            string hardlinkRoot = Path.Combine(root.FullName, "cw-stage-hardlink-race");
            Directory.CreateDirectory(hardlinkRoot);
            string sentinelPath = Path.Combine(root.FullName, "outside-acl-sentinel.txt");
            string stagedPath = Path.Combine(hardlinkRoot, "source.sv");
            await File.WriteAllTextAsync(sentinelPath, "module sentinel; endmodule\n");
            await File.WriteAllTextAsync(stagedPath, "module staged; endmodule\n");
            var sentinelBeforeAcl = new FileInfo(sentinelPath).GetAccessControl(AccessControlSections.Access)
                .GetSecurityDescriptorSddlForm(AccessControlSections.Access);
            var sentinelBytes = await File.ReadAllBytesAsync(sentinelPath);
            var hardlinkPin = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            { ["source.sv"] = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(stagedPath))) };
            bool hardlinkCreated = false;
            bool hardlinkLeaseRefused = false;
            try
            {
                await using WindowsAppContainerReadOnlyTreeLease unexpectedHardlinkLease =
                    await WindowsAppContainerReadOnlyTreeLease.AcquireWithTestBarrierAsync(hardlinkRoot, hardlinkPin,
                        [""], containerSid, () =>
                        {
                            File.Delete(stagedPath);
                            File.CreateHardLink(stagedPath, sentinelPath);
                            hardlinkCreated = true;
                        }, null, deadline.Token);
            }
            catch (InvalidDataException) { hardlinkLeaseRefused = true; }
            catch (IOException) when (!hardlinkCreated) { /* volume/filesystem cannot create hardlinks */ }
            if (hardlinkCreated)
            {
                string sentinelAfterAcl = new FileInfo(sentinelPath).GetAccessControl(AccessControlSections.Access)
                    .GetSecurityDescriptorSddlForm(AccessControlSections.Access);
                byte[] sentinelBytesAfter = await File.ReadAllBytesAsync(sentinelPath);
                bool sentinelBytesPreserved = CryptographicOperations.FixedTimeEquals(sentinelBytes, sentinelBytesAfter);
                if (!hardlinkLeaseRefused || sentinelBeforeAcl != sentinelAfterAcl || !sentinelBytesPreserved)
                    throw new InvalidDataException($"Hardlink race was unsafe: refused={hardlinkLeaseRefused}, ACL changed={sentinelBeforeAcl != sentinelAfterAcl}, bytes preserved={sentinelBytesPreserved}.");
                Console.WriteLine("PASS: hardlink race refused and external sentinel ACL/bytes preserved.");
            }
            else Console.WriteLine("SKIP: hardlink creation unsupported; no race safety claim.");

            string directoryTypeRaceRoot = Path.Combine(root.FullName, "cw-stage-directory-type-race");
            string replaceableDirectory = Path.Combine(directoryTypeRaceRoot, "d");
            string directoryTypeSentinel = Path.Combine(root.FullName, "outside-directory-type-sentinel.txt");
            string directoryTypePositiveAlias = Path.Combine(root.FullName, "hardlink-positive-control.txt");
            Directory.CreateDirectory(replaceableDirectory);
            await File.WriteAllTextAsync(directoryTypeSentinel, "outside directory-type sentinel\n");
            File.CreateHardLink(directoryTypePositiveAlias, directoryTypeSentinel);
            if (await File.ReadAllTextAsync(directoryTypePositiveAlias) != await File.ReadAllTextAsync(directoryTypeSentinel))
                throw new InvalidDataException("Hardlink positive control could not read the outside sentinel.");
            File.Delete(directoryTypePositiveAlias);
            string directoryTypeAclBefore = new FileInfo(directoryTypeSentinel)
                .GetAccessControl(AccessControlSections.Access)
                .GetSecurityDescriptorSddlForm(AccessControlSections.Access);
            byte[] directoryTypeBytesBefore = await File.ReadAllBytesAsync(directoryTypeSentinel);
            bool directoryTypeAliasCreated = false;
            bool wrongDirectoryHandleRefused = false;
            bool directoryTypeAclApplicationStarted = false;
            try
            {
                await using WindowsAppContainerReadOnlyTreeLease unexpectedDirectoryTypeLease =
                    await WindowsAppContainerReadOnlyTreeLease.AcquireWithTestBarrierAsync(directoryTypeRaceRoot,
                        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase), ["", "d"], containerSid,
                        () =>
                        {
                            Directory.Delete(replaceableDirectory);
                            File.CreateHardLink(replaceableDirectory, directoryTypeSentinel);
                            directoryTypeAliasCreated = true;
                        }, null, deadline.Token,
                        beforeAclApplication: () => directoryTypeAclApplicationStarted = true);
            }
            catch (InvalidDataException ex) when (ex.Message.Contains("wrong filesystem object type", StringComparison.Ordinal))
            { wrongDirectoryHandleRefused = true; }
            finally
            {
                if (File.Exists(replaceableDirectory)) File.Delete(replaceableDirectory);
            }
            string directoryTypeAclAfter = new FileInfo(directoryTypeSentinel)
                .GetAccessControl(AccessControlSections.Access)
                .GetSecurityDescriptorSddlForm(AccessControlSections.Access);
            byte[] directoryTypeBytesAfter = await File.ReadAllBytesAsync(directoryTypeSentinel);
            if (!directoryTypeAliasCreated || !wrongDirectoryHandleRefused || directoryTypeAclApplicationStarted ||
                directoryTypeAclBefore != directoryTypeAclAfter ||
                !CryptographicOperations.FixedTimeEquals(directoryTypeBytesBefore, directoryTypeBytesAfter))
                throw new InvalidDataException("Directory-to-file hardlink substitution was not refused without changing the external sentinel.");
            Console.WriteLine("PASS: directory-to-file hardlink substitution hit the handle-type guard before ACL application; outside sentinel DACL/bytes unchanged.");

            string postPinRoot = Path.Combine(root.FullName, "cw-stage-post-pin-hardlink-race");
            Directory.CreateDirectory(postPinRoot);
            string postPinStaged = Path.Combine(postPinRoot, "source.sv");
            string postPinAlias = Path.Combine(root.FullName, "outside-post-pin-hardlink.sv");
            await File.WriteAllTextAsync(postPinStaged, "module post_pin; endmodule\n");
            Dictionary<string, string> postPinHashes = new(StringComparer.OrdinalIgnoreCase)
            {
                ["source.sv"] = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(postPinStaged)))
            };
            string postPinAclBefore = new FileInfo(postPinStaged).GetAccessControl(AccessControlSections.Access)
                .GetSecurityDescriptorSddlForm(AccessControlSections.Access);
            bool postPinLinkCreated = false;
            bool postPinLeaseRefused = false;
            try
            {
                await using WindowsAppContainerReadOnlyTreeLease unexpectedPostPinLease =
                    await WindowsAppContainerReadOnlyTreeLease.AcquireWithTestBarrierAsync(postPinRoot,
                        postPinHashes, [""], containerSid, null, () =>
                        {
                            File.CreateHardLink(postPinAlias, postPinStaged);
                            postPinLinkCreated = true;
                        }, deadline.Token);
            }
            catch (InvalidDataException) { postPinLeaseRefused = true; }
            catch (IOException) when (!postPinLinkCreated) { /* volume/filesystem cannot create hardlinks */ }
            if (postPinLinkCreated)
            {
                string postPinAclAfter = new FileInfo(postPinAlias).GetAccessControl(AccessControlSections.Access)
                    .GetSecurityDescriptorSddlForm(AccessControlSections.Access);
                if (!postPinLeaseRefused || postPinAclBefore != postPinAclAfter)
                    throw new InvalidDataException($"Post-pin hardlink race was unsafe: refused={postPinLeaseRefused}, ACL changed={postPinAclBefore != postPinAclAfter}.");
                Console.WriteLine("PASS: post-pin hardlink race refused before ACL change; outside alias ACL preserved.");
            }
            else Console.WriteLine("SKIP: post-pin hardlink creation unsupported; no race safety claim.");

            string aclRaceRoot = Path.Combine(root.FullName, "cw-stage-handle-acl-race");
            Directory.CreateDirectory(aclRaceRoot);
            string aclRaceStage = Path.Combine(aclRaceRoot, "source.sv");
            string aclRaceSentinel = Path.Combine(root.FullName, "outside-handle-acl-sentinel.sv");
            const string aclRaceStageText = "module handle_acl_stage; endmodule\n";
            const string aclRaceSentinelText = "module handle_acl_sentinel; endmodule\n";
            await File.WriteAllTextAsync(aclRaceStage, aclRaceStageText);
            await File.WriteAllTextAsync(aclRaceSentinel, aclRaceSentinelText);
            string aclRaceSentinelDaclBefore = new FileInfo(aclRaceSentinel)
                .GetAccessControl(AccessControlSections.Access)
                .GetSecurityDescriptorSddlForm(AccessControlSections.Access);
            byte[] aclRaceSentinelBytesBefore = await File.ReadAllBytesAsync(aclRaceSentinel);
            Dictionary<string, string> aclRacePins = new(StringComparer.OrdinalIgnoreCase)
            {
                ["source.sv"] = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(aclRaceStage)))
            };
            bool aclRaceAliasDenied = false;
            bool aclRaceAliasCreated = false;
            await using (WindowsAppContainerReadOnlyTreeLease handleBoundLease =
                         await WindowsAppContainerReadOnlyTreeLease.AcquireWithTestBarrierAsync(aclRaceRoot,
                             aclRacePins, [""], containerSid, null, null, deadline.Token,
                             beforeAclApplication: () =>
                             {
                                 try
                                 {
                                     File.Delete(aclRaceStage);
                                     File.CreateHardLink(aclRaceStage, aclRaceSentinel);
                                     aclRaceAliasCreated = true;
                                 }
                                 catch (UnauthorizedAccessException) { aclRaceAliasDenied = true; }
                                 catch (IOException) { aclRaceAliasDenied = true; }
                             }))
            {
                if (await File.ReadAllTextAsync(aclRaceStage) != aclRaceStageText)
                    throw new InvalidDataException("Handle-bound ACL positive lease changed pinned stage bytes.");
            }
            string aclRaceSentinelDaclAfter = new FileInfo(aclRaceSentinel)
                .GetAccessControl(AccessControlSections.Access)
                .GetSecurityDescriptorSddlForm(AccessControlSections.Access);
            byte[] aclRaceSentinelBytesAfter = await File.ReadAllBytesAsync(aclRaceSentinel);
            if (!aclRaceAliasDenied || aclRaceAliasCreated || aclRaceSentinelDaclBefore != aclRaceSentinelDaclAfter ||
                !CryptographicOperations.FixedTimeEquals(aclRaceSentinelBytesBefore, aclRaceSentinelBytesAfter))
                throw new InvalidDataException("Pre-ACL hardlink substitution was not denied or changed the external sentinel.");
            Console.WriteLine("PASS: pre-ACL hardlink replacement was denied after handle pins; legitimate lease succeeded and external sentinel DACL/bytes stayed unchanged.");

            string reparseTarget = Path.Combine(root.FullName, "outside-reparse-target");
            string reparseStage = Path.Combine(root.FullName, "cw-stage-reparse-race");
            string reparseMovedStage = reparseStage + "-original";
            string reparsePositiveControl = Path.Combine(root.FullName, "reparse-positive-control");
            Directory.CreateDirectory(reparseTarget);
            Directory.CreateDirectory(reparseStage);
            const string reparseTargetText = "module reparse_sentinel; endmodule\n";
            await File.WriteAllTextAsync(Path.Combine(reparseTarget, "source.sv"), reparseTargetText);
            await File.WriteAllTextAsync(Path.Combine(reparseStage, "source.sv"), reparseTargetText);
            bool reparsePositiveControlPassed = false;
            try
            {
                CreateJunction(reparsePositiveControl, reparseTarget);
                reparsePositiveControlPassed =
                    await File.ReadAllTextAsync(Path.Combine(reparsePositiveControl, "source.sv")) == reparseTargetText;
            }
            catch (Exception ex) when (ex is Win32Exception or UnauthorizedAccessException or IOException)
            {
                Console.WriteLine("SKIP: directory reparse race because this account/filesystem could not create the positive-control junction.");
            }
            finally
            {
                if (Directory.Exists(reparsePositiveControl))
                {
                    DeleteJunction(reparsePositiveControl);
                    Directory.Delete(reparsePositiveControl);
                }
            }
            if (reparsePositiveControlPassed)
            {
                string reparseTargetFile = Path.Combine(reparseTarget, "source.sv");
                string reparseTargetFileDaclBefore = new FileInfo(reparseTargetFile)
                    .GetAccessControl(AccessControlSections.Access)
                    .GetSecurityDescriptorSddlForm(AccessControlSections.Access);
                string reparseTargetDirectoryDaclBefore = new DirectoryInfo(reparseTarget)
                    .GetAccessControl(AccessControlSections.Access)
                    .GetSecurityDescriptorSddlForm(AccessControlSections.Access);
                byte[] reparseTargetBytesBefore = await File.ReadAllBytesAsync(reparseTargetFile);
                Dictionary<string, string> reparsePins = new(StringComparer.OrdinalIgnoreCase)
                {
                    ["source.sv"] = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(
                        Path.Combine(reparseStage, "source.sv"))))
                };
                bool reparseSwapComplete = false;
                bool reparseRejected = false;
                try
                {
                    await using WindowsAppContainerReadOnlyTreeLease unexpectedReparseLease =
                        await WindowsAppContainerReadOnlyTreeLease.AcquireWithTestBarrierAsync(reparseStage,
                            reparsePins, [""], containerSid,
                            () =>
                            {
                                Directory.Move(reparseStage, reparseMovedStage);
                                CreateJunction(reparseStage, reparseTarget);
                                reparseSwapComplete = true;
                            }, null, deadline.Token);
                }
                catch (InvalidDataException ex) when (reparseSwapComplete &&
                    ex.Message.Contains("Reparse-point", StringComparison.Ordinal))
                { reparseRejected = true; }
                finally
                {
                    if (reparseSwapComplete) DeleteJunction(reparseStage);
                    if (Directory.Exists(reparseStage)) Directory.Delete(reparseStage);
                    if (Directory.Exists(reparseMovedStage)) Directory.Move(reparseMovedStage, reparseStage);
                }
                string reparseTargetFileDaclAfter = new FileInfo(reparseTargetFile)
                    .GetAccessControl(AccessControlSections.Access)
                    .GetSecurityDescriptorSddlForm(AccessControlSections.Access);
                string reparseTargetDirectoryDaclAfter = new DirectoryInfo(reparseTarget)
                    .GetAccessControl(AccessControlSections.Access)
                    .GetSecurityDescriptorSddlForm(AccessControlSections.Access);
                byte[] reparseTargetBytesAfter = await File.ReadAllBytesAsync(reparseTargetFile);
                if (!reparseSwapComplete || !reparseRejected ||
                    reparseTargetFileDaclBefore != reparseTargetFileDaclAfter ||
                    reparseTargetDirectoryDaclBefore != reparseTargetDirectoryDaclAfter ||
                    !CryptographicOperations.FixedTimeEquals(reparseTargetBytesBefore, reparseTargetBytesAfter))
                    throw new InvalidDataException("Reparse-point root substitution was not refused before changing external target ACL/bytes.");
                Console.WriteLine("PASS: positive-control directory junction substitution after path validation was rejected at the pinned root handle; target DACL/bytes stayed unchanged.");
            }

            string cancellationRoot = Path.Combine(root.FullName, "cw-stage-cancel-before-acl");
            Directory.CreateDirectory(cancellationRoot);
            string cancellationFile = Path.Combine(cancellationRoot, "source.sv");
            const string cancellationText = "module cancel_before_acl; endmodule\n";
            await File.WriteAllTextAsync(cancellationFile, cancellationText);
            Dictionary<string, string> cancellationPins = new(StringComparer.OrdinalIgnoreCase)
            {
                ["source.sv"] = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(cancellationFile)))
            };
            string cancellationDaclBefore = new FileInfo(cancellationFile)
                .GetAccessControl(AccessControlSections.Access)
                .GetSecurityDescriptorSddlForm(AccessControlSections.Access);
            bool cancellationBarrierReached = false;
            bool cancellationRefused = false;
            using (CancellationTokenSource cancelledAtAcl = new())
            {
                try
                {
                    await using WindowsAppContainerReadOnlyTreeLease unexpectedCancelledLease =
                        await WindowsAppContainerReadOnlyTreeLease.AcquireWithTestBarrierAsync(cancellationRoot,
                            cancellationPins, [""], containerSid, null, null, cancelledAtAcl.Token,
                            beforeAclApplication: () =>
                            {
                                cancellationBarrierReached = true;
                                cancelledAtAcl.Cancel();
                            });
                }
                catch (OperationCanceledException) { cancellationRefused = true; }
            }
            string cancellationDaclAfter = new FileInfo(cancellationFile)
                .GetAccessControl(AccessControlSections.Access)
                .GetSecurityDescriptorSddlForm(AccessControlSections.Access);
            if (!cancellationBarrierReached || !cancellationRefused || cancellationDaclBefore != cancellationDaclAfter ||
                await File.ReadAllTextAsync(cancellationFile) != cancellationText)
                throw new InvalidDataException("Cancellation at the pre-ACL barrier was not fail-closed or changed the pinned file.");
            Console.WriteLine("PASS: cancellation at the pre-ACL barrier aborted the lease and preserved pinned file DACL/bytes.");

            string partialCancellationRoot = Path.Combine(root.FullName, "cw-stage-cancel-after-file-acl");
            Directory.CreateDirectory(partialCancellationRoot);
            string partialCancellationFile = Path.Combine(partialCancellationRoot, "source.sv");
            const string partialCancellationText = "module cancel_after_file_acl; endmodule\n";
            await File.WriteAllTextAsync(partialCancellationFile, partialCancellationText);
            Dictionary<string, string> partialCancellationPins = new(StringComparer.OrdinalIgnoreCase)
            {
                ["source.sv"] = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(partialCancellationFile)))
            };
            string partialDaclBefore = new FileInfo(partialCancellationFile)
                .GetAccessControl(AccessControlSections.Access)
                .GetSecurityDescriptorSddlForm(AccessControlSections.Access);
            bool partialAclApplied = false;
            bool partialCancellationRefused = false;
            using (CancellationTokenSource cancelledAfterFileAcl = new())
            {
                try
                {
                    await using WindowsAppContainerReadOnlyTreeLease unexpectedPartialLease =
                        await WindowsAppContainerReadOnlyTreeLease.AcquireWithTestBarrierAsync(partialCancellationRoot,
                            partialCancellationPins, [""], containerSid, null, null, cancelledAfterFileAcl.Token,
                            afterFileAclApplied: relative =>
                            {
                                if (!string.Equals(relative, "source.sv", StringComparison.OrdinalIgnoreCase))
                                    throw new InvalidDataException("Unexpected file reached the partial-ACL cancellation barrier.");
                                partialAclApplied = true;
                                cancelledAfterFileAcl.Cancel();
                            });
                }
                catch (OperationCanceledException) { partialCancellationRefused = true; }
            }
            string partialDaclAfter = new FileInfo(partialCancellationFile)
                .GetAccessControl(AccessControlSections.Access)
                .GetSecurityDescriptorSddlForm(AccessControlSections.Access);
            bool partialBytesReadable = await File.ReadAllTextAsync(partialCancellationFile) == partialCancellationText;
            if (!partialAclApplied || !partialCancellationRefused || partialDaclBefore == partialDaclAfter || !partialBytesReadable)
                throw new InvalidDataException("Cancellation after a partial DACL update was not observed or changed pinned bytes.");
            Directory.Delete(partialCancellationRoot, recursive: true);
            if (Directory.Exists(partialCancellationRoot))
                throw new IOException("Host could not remove the temporary tree after partial ACL cancellation.");
            Console.WriteLine("PASS: cancellation after the first file DACL update was refused; pinned bytes stayed readable and host removed the partial-ACL temp tree.");

            string sameLeafRoot = Path.Combine(root.FullName, "cw-stage-same-leaf-race");
            Directory.CreateDirectory(sameLeafRoot);
            string pinnedLeaf = Path.Combine(sameLeafRoot, "source.sv");
            string replacementLeaf = Path.Combine(root.FullName, "cw-stage-same-leaf-replacement.sv");
            const string pinnedLeafText = "module pinned_leaf; endmodule\n";
            await File.WriteAllTextAsync(pinnedLeaf, pinnedLeafText);
            await File.WriteAllTextAsync(replacementLeaf, "module substituted_leaf; endmodule\n");
            Dictionary<string, string> sameLeafPin = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["source.sv"] = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(pinnedLeaf)))
            };
            bool sameLeafSwapCompleted = false;
            bool sameLeafSwapDenied = false;
            bool sameLeafLeaseRefused = false;
            string sameLeafObservedAfterSwap = "callback-not-run";
            try
            {
                await using WindowsAppContainerReadOnlyTreeLease unexpectedLease =
                    await WindowsAppContainerReadOnlyTreeLease.AcquireWithTestBarrierAsync(sameLeafRoot, sameLeafPin,
                        [""], containerSid, null, () =>
                        {
                            try
                            {
                                File.Replace(replacementLeaf, pinnedLeaf, null);
                                sameLeafSwapCompleted = true;
                                sameLeafObservedAfterSwap = File.ReadAllText(pinnedLeaf);
                            }
                            catch (UnauthorizedAccessException) { sameLeafSwapDenied = true; }
                            catch (IOException) { sameLeafSwapDenied = true; }
                        }, deadline.Token);
            }
            catch (InvalidDataException) { sameLeafLeaseRefused = true; }
            if (!sameLeafSwapCompleted && !sameLeafSwapDenied || sameLeafSwapCompleted && !sameLeafLeaseRefused)
                throw new InvalidDataException("Same-leaf file replacement in the hash/lock gap was neither denied nor detected. " +
                    $"completed={sameLeafSwapCompleted}, denied={sameLeafSwapDenied}, refused={sameLeafLeaseRefused}, " +
                    $"observed={sameLeafObservedAfterSwap}");
            Console.WriteLine(sameLeafSwapCompleted
                ? "CANDIDATE: completed same-leaf replacement after hashing was rejected by post-lock SHA revalidation."
                : "CANDIDATE: same-leaf replacement was denied while file pins were held.");

            string midDirectoryRoot = Path.Combine(root.FullName, "cw-stage-mid-directory-lock");
            string midDirectoryA = Path.Combine(midDirectoryRoot, "a");
            string midDirectoryB = Path.Combine(midDirectoryRoot, "b");
            Directory.CreateDirectory(midDirectoryA);
            Directory.CreateDirectory(midDirectoryB);
            string midDirectoryFileA = Path.Combine(midDirectoryA, "a.sv");
            string midDirectoryFileB = Path.Combine(midDirectoryB, "b.sv");
            await File.WriteAllTextAsync(midDirectoryFileA, "module directory_a; endmodule\n");
            await File.WriteAllTextAsync(midDirectoryFileB, "module directory_b; endmodule\n");
            Dictionary<string, string> midDirectoryPins = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["a/a.sv"] = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(midDirectoryFileA))),
                ["b/b.sv"] = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(midDirectoryFileB)))
            };
            string injectedAfterFirstDirectoryLock = Path.Combine(midDirectoryB, "injected.sv");
            bool firstDirectoryBarrierReached = false;
            bool midDirectoryMutationDenied = false;
            bool midDirectoryMutationCompleted = false;
            bool midDirectoryLeaseRefused = false;
            try
            {
                await using WindowsAppContainerReadOnlyTreeLease unexpectedLease =
                    await WindowsAppContainerReadOnlyTreeLease.AcquireWithTestBarrierAsync(midDirectoryRoot,
                        midDirectoryPins, ["", "a", "b"], containerSid, null, null, deadline.Token,
                        afterDirectoryPinAcquired: (relative, index) =>
                        {
                            if (relative.Length != 0 || index != 1) return;
                            firstDirectoryBarrierReached = true;
                            try
                            {
                                File.WriteAllText(injectedAfterFirstDirectoryLock, "module injected; endmodule\n");
                                midDirectoryMutationCompleted = true;
                            }
                            catch (UnauthorizedAccessException) { midDirectoryMutationDenied = true; }
                            catch (IOException) { midDirectoryMutationDenied = true; }
                        });
            }
            catch (InvalidDataException) { midDirectoryLeaseRefused = true; }
            if (!firstDirectoryBarrierReached ||
                !midDirectoryMutationDenied && !midDirectoryMutationCompleted ||
                midDirectoryMutationCompleted && !midDirectoryLeaseRefused)
                throw new InvalidDataException("A tree mutation during sequential directory locking was neither denied nor detected.");
            Console.WriteLine(midDirectoryMutationCompleted
                ? "CANDIDATE: new entry during sequential directory locking was rejected by post-lock tree validation."
                : "CANDIDATE: new entry in the not-yet-locked directory was denied by ACLs.");

            string sizeRoot = Path.Combine(root.FullName, "cw-stage-size-race");
            Directory.CreateDirectory(sizeRoot);
            string sizeA = Path.Combine(sizeRoot, "a.sv");
            string sizeB = Path.Combine(sizeRoot, "b.sv");
            byte[] initialBytes = new byte[7 * 1024 * 1024];
            await File.WriteAllBytesAsync(sizeA, initialBytes);
            await File.WriteAllBytesAsync(sizeB, initialBytes);
            string initialDigest = Convert.ToHexString(SHA256.HashData(initialBytes));
            bool aggregateLimitRejected = false;
            try
            {
                await using WindowsAppContainerReadOnlyTreeLease unexpectedSizeLease =
                    await WindowsAppContainerReadOnlyTreeLease.AcquireWithTestBarrierAsync(sizeRoot,
                        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                        { ["a.sv"] = initialDigest, ["b.sv"] = initialDigest }, [""], containerSid,
                        () =>
                        {
                            using FileStream growth = new FileStream(sizeB, FileMode.Open, FileAccess.Write,
                                FileShare.ReadWrite | FileShare.Delete);
                            growth.SetLength(10 * 1024 * 1024);
                        }, null, deadline.Token);
            }
            catch (InvalidDataException ex) when (ex.Message.Contains("aggregate size limit", StringComparison.Ordinal))
            { aggregateLimitRejected = true; }
            if (!aggregateLimitRejected)
                throw new InvalidDataException("Post-enumeration file growth exceeded the tree bound without early rejection.");
            Console.WriteLine("CANDIDATE: aggregate byte limit was rechecked while acquiring file pins after a synchronized growth.");

            string[] expectedFiles = Directory.EnumerateFiles(stagePath, "*", SearchOption.AllDirectories)
                .Concat(Directory.EnumerateFiles(installPath, "*", SearchOption.AllDirectories)).ToArray();
            string[] stageDirectories = ["", .. Directory.EnumerateDirectories(stagePath, "*", SearchOption.AllDirectories)
                .Select(path => Path.GetRelativePath(stagePath, path).Replace('\\', '/'))];
            string[] installDirectories = ["", .. Directory.EnumerateDirectories(installPath, "*", SearchOption.AllDirectories)
                .Select(path => Path.GetRelativePath(installPath, path).Replace('\\', '/'))];
            Dictionary<string, byte[]> beforeSealHashes = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            foreach (string file in expectedFiles)
            {
                await using FileStream captured = new FileStream(file, FileMode.Open, FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete, 4096, FileOptions.Asynchronous | FileOptions.SequentialScan);
                beforeSealHashes.Add(file, await SHA256.HashDataAsync(captured, deadline.Token));
            }
            Dictionary<string, string> stagePins = expectedFiles.Where(path => SafeToolPaths.IsWithin(stagePath, path))
                .ToDictionary(path => Path.GetRelativePath(stagePath, path).Replace('\\', '/'),
                    path => Convert.ToHexString(beforeSealHashes[path]), StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> installPins = expectedFiles.Where(path => SafeToolPaths.IsWithin(installPath, path))
                .ToDictionary(path => Path.GetRelativePath(installPath, path).Replace('\\', '/'),
                    path => Convert.ToHexString(beforeSealHashes[path]), StringComparer.OrdinalIgnoreCase);
            await using (WindowsAppContainerReadOnlyTreeLease stageSeal =
                         await WindowsAppContainerReadOnlyTreeLease.AcquireAsync(stagePath, stagePins,
                             stageDirectories, containerSid, deadline.Token))
            await using (WindowsAppContainerReadOnlyTreeLease installSeal =
                         await WindowsAppContainerReadOnlyTreeLease.AcquireAsync(installPath, installPins,
                             installDirectories, containerSid, deadline.Token))
            {
                bool writeDenied = false;
                try { await File.WriteAllTextAsync(stagedFile, before); }
                catch (Exception ex) when (ex is UnauthorizedAccessException or IOException) { writeDenied = true; }
                bool createDenied = false;
                try { await File.WriteAllTextAsync(Path.Combine(stagePath, "sealed-new.sv"), injected); }
                catch (Exception ex) when (ex is UnauthorizedAccessException or IOException) { createDenied = true; }
                bool deleteDenied = false;
                try { File.Delete(stagedFile); }
                catch (Exception ex) when (ex is UnauthorizedAccessException or IOException) { deleteDenied = true; }
                bool aclChangeDenied = false;
                try
                {
                    FileInfo info = new FileInfo(stagedFile);
                    FileSecurity security = info.GetAccessControl();
                    security.AddAccessRule(new FileSystemAccessRule(userSid, FileSystemRights.WriteData,
                        AccessControlType.Allow));
                    info.SetAccessControl(security);
                }
                catch (Exception ex) when (ex is UnauthorizedAccessException or IOException) { aclChangeDenied = true; }
                bool renameDenied = false;
                string movedRoot = stagePath + "-renamed";
                try { Directory.Move(stagePath, movedRoot); }
                catch (Exception ex) when (ex is UnauthorizedAccessException or IOException) { renameDenied = true; }
                if (!renameDenied)
                {
                    Directory.Move(movedRoot, stagePath);
                    throw new InvalidDataException("Directory share guard did not prevent stage rename.");
                }
                if (!writeDenied || !createDenied || !deleteDenied || !aclChangeDenied ||
                    await File.ReadAllTextAsync(stagedFile) != after)
                    throw new InvalidDataException("Read-only tree seal did not deny host mutation: write=" + writeDenied +
                        " create=" + createDenied + " delete=" + deleteDenied + " acl=" + aclChangeDenied);

                ToolProcessResult sealedRead = await WindowsSlangAppContainerRunner.RunOneShotAsync(executable,
                    ReadFileArgument(stagedFile), launch, sid, deadline.Token);
                if (sealedRead.ExitCode != 0 || sealedRead.OutputTruncated || sealedRead.StderrText.Length != 0 ||
                    !string.Equals(sealedRead.StdoutText, after, StringComparison.Ordinal))
                    throw new InvalidDataException("AppContainer read failed through read-only tree seal: " + sealedRead.StderrText);
                Console.WriteLine("CANDIDATE: read-only tree ACL plus held file/directory handles denied writes, new entries, DACL changes, and rename; AppContainer read succeeded.");
            }

        }
        finally
        {
            try
            {
                if (sid != IntPtr.Zero) WindowsSlangAppContainerRunner.Native.FreeSid(sid);
                if (created)
                {
                    int deleteHr = WindowsSlangAppContainerRunner.Native.DeleteAppContainerProfile(profile);
                    if (deleteHr != 0) Marshal.ThrowExceptionForHR(deleteHr);
                }
            }
            finally { root.Delete(recursive: true); }
        }
    }

    private static SafeFileHandle OpenDirectoryReadShare(string path)
    {
        SafeFileHandle handle = CreateFileW(path, 0x00000001 | 0x00000080, 0x00000001,
            IntPtr.Zero, 3, 0x02000000, IntPtr.Zero);
        if (handle.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error(),
            "Could not open stage directory with a read-share guard.");
        return handle;
    }

    private static void CreateJunction(string linkPath, string targetPath)
    {
        Directory.CreateDirectory(linkPath);
        try
        {
            using SafeFileHandle handle = OpenJunctionHandle(linkPath, 0x40000000);
            string substituteName = @"\??\" + Path.GetFullPath(targetPath);
            string printName = Path.GetFullPath(targetPath);
            byte[] substituteBytes = Encoding.Unicode.GetBytes(substituteName);
            byte[] printBytes = Encoding.Unicode.GetBytes(printName);
            byte[] pathBuffer = new byte[checked(substituteBytes.Length + sizeof(char) + printBytes.Length + sizeof(char))];
            Buffer.BlockCopy(substituteBytes, 0, pathBuffer, 0, substituteBytes.Length);
            Buffer.BlockCopy(printBytes, 0, pathBuffer, substituteBytes.Length + sizeof(char), printBytes.Length);
            ushort dataLength = checked((ushort)(8 + pathBuffer.Length));
            byte[] buffer = new byte[8 + dataLength];
            BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(0, 4), 0xA0000003); // IO_REPARSE_TAG_MOUNT_POINT
            BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(4, 2), dataLength);
            BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(8, 2), 0);
            BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(10, 2), checked((ushort)substituteBytes.Length));
            BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(12, 2), checked((ushort)(substituteBytes.Length + sizeof(char))));
            BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(14, 2), checked((ushort)printBytes.Length));
            Buffer.BlockCopy(pathBuffer, 0, buffer, 16, pathBuffer.Length);
            if (!DeviceIoControl(handle, 0x000900A4, buffer, (uint)buffer.Length, IntPtr.Zero, 0,
                    out _, IntPtr.Zero))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not create the test directory junction.");
        }
        catch
        {
            try { Directory.Delete(linkPath); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            throw;
        }
    }

    private static void DeleteJunction(string linkPath)
    {
        using SafeFileHandle handle = OpenJunctionHandle(linkPath, 0x40000000);
        byte[] buffer = new byte[8];
        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(0, 4), 0xA0000003); // IO_REPARSE_TAG_MOUNT_POINT
        if (!DeviceIoControl(handle, 0x000900AC, buffer, (uint)buffer.Length, IntPtr.Zero, 0,
                out _, IntPtr.Zero))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not remove the test directory junction.");
    }

    private static SafeFileHandle OpenJunctionHandle(string path, uint desiredAccess)
    {
        SafeFileHandle handle = CreateFileW(path, desiredAccess, 0x00000001 | 0x00000002 | 0x00000004,
            IntPtr.Zero, 3, 0x02000000 | 0x00200000, IntPtr.Zero);
        if (handle.IsInvalid)
        {
            int error = Marshal.GetLastWin32Error();
            handle.Dispose();
            throw new Win32Exception(error, "Could not open the test directory junction handle.");
        }
        return handle;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeviceIoControl(SafeFileHandle device, uint controlCode, byte[] input,
        uint inputLength, IntPtr output, uint outputLength, out uint bytesReturned, IntPtr overlapped);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "CreateFileW")]
    private static extern SafeFileHandle CreateFileW(string fileName, uint desiredAccess, uint shareMode,
        IntPtr securityAttributes, uint creationDisposition, uint flagsAndAttributes, IntPtr templateFile);

}

