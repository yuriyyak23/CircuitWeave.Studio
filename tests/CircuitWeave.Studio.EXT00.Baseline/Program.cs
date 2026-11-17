// SPDX-License-Identifier: GPL-3.0-only
// Independent EXT00 negative tests: no EDA tool is ever invoked.
using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Studio.EXT00;

var assertions = 0;
void Check(bool ok, string message)
{
    if (!ok) throw new Exception("FAIL: " + message);
    assertions++;
    Console.WriteLine("CHECK: " + message);
}
void Reject(Action action, string message)
{
    try { action(); }
    catch (Exception e) when (e is InvalidDataException or JsonException or IOException or InvalidOperationException or FormatException)
    {
        Check(true, message);
        return;
    }
    throw new Exception("FAIL: " + message);
}

var unconfigured = NativeToolInventory.Inspect();
Check(unconfigured.Tools.Count >= 10, "known tools are explicitly enumerated");
Check(unconfigured.Tools.All(t => t.Availability == "SKIPPED" && t.Invocation == "NOT RUN"),
    "unconfigured host has no false PASS or implicit PATH discovery");
Check(!unconfigured.HasBlockers, "lack of optional tools does not fail required .NET gate");
Check(NativeToolInventory.RenderMarkdown(unconfigured).Contains("NOT RUN"),
    "human report distinguishes passive inventory from execution");

var root = Path.Combine(Path.GetTempPath(), "cw-ext00-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
try
{
    var os = OperatingSystem.IsWindows() ? "windows" : OperatingSystem.IsLinux() ? "linux" : "unsupported";
    var arch = RuntimeInformation.OSArchitecture == Architecture.Arm64 ? "arm64" : "x64";
    var process = Environment.ProcessPath;
    if ((os is "windows" or "linux") && process is not null &&
        RuntimeInformation.OSArchitecture is (Architecture.X64 or Architecture.Arm64))
    {
        var binary = Path.Combine(root, os == "windows" ? "pinned.exe" : "pinned");
        File.Copy(process, binary);
        if (OperatingSystem.IsLinux()) File.SetUnixFileMode(binary, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        var digest = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(binary)));
        string PinFile(string toolPath, string hash, string toolOs, string? id = null,
            string version = "test-fixture-not-EDA")
        {
            var path = Path.Combine(root, Guid.NewGuid().ToString("N") + ".json");
            var json = JsonSerializer.Serialize(new
            {
                schemaVersion = 1,
                tools = new[]
                {
                    new { id = id ?? "dot", os = toolOs, architecture = arch,
                        absolutePath = toolPath, sha256 = hash, version }
                }
            });
            File.WriteAllText(path, json);
            return path;
        }
        var good = NativeToolInventory.Inspect(PinFile(binary, digest, os));
        Check(good.Tools.Single(t => t.Id == "dot").Availability == "PIN_MATCH" &&
              good.Tools.Single(t => t.Id == "dot").Invocation == "NOT RUN",
              "native fixture pin matches bytes without executing a CLI");
        Check(!good.HasBlockers, "correct binary identity passes passive preflight");

        // A matching digest is not enough if the native machine is not this host's architecture.
        // The copied fixture is NEVER executed.
        var wrongMachine = Path.Combine(root, os == "windows" ? "wrong-machine.exe" : "wrong-machine");
        var wrongBytes = File.ReadAllBytes(binary);
        if (os == "windows")
        {
            var peOffset = BinaryPrimitives.ReadInt32LittleEndian(wrongBytes.AsSpan(0x3c, 4));
            Check(peOffset >= 64 && peOffset + 6 <= wrongBytes.Length, "fixture has bounded PE machine offset");
            var other = arch == "x64" ? (ushort)0xaa64 : (ushort)0x8664;
            BinaryPrimitives.WriteUInt16LittleEndian(wrongBytes.AsSpan(peOffset + 4, 2), other);
        }
        else
        {
            Check(wrongBytes.Length >= 64 && wrongBytes[0] == 0x7f && wrongBytes[1] == 'E',
                "fixture has ELF header");
            var other = arch == "x64" ? (ushort)0xb7 : (ushort)0x3e;
            BinaryPrimitives.WriteUInt16LittleEndian(wrongBytes.AsSpan(18, 2), other);
        }
        File.WriteAllBytes(wrongMachine, wrongBytes);
        if (OperatingSystem.IsLinux()) File.SetUnixFileMode(wrongMachine, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        var wrongMachineDigest = Convert.ToHexString(SHA256.HashData(wrongBytes));
        var wrongMachineReport = NativeToolInventory.Inspect(PinFile(wrongMachine, wrongMachineDigest, os));
        Check(wrongMachineReport.HasBlockers &&
            wrongMachineReport.Tools.Single(t => t.Id == "dot").Availability == "BLOCKED",
            "wrong native machine is BLOCKED despite a matching recalculated SHA-256");

        var badDigest = NativeToolInventory.Inspect(PinFile(binary, new string('0', 64), os));
        Check(badDigest.HasBlockers && badDigest.Tools.Single(t => t.Id == "dot").Availability == "BLOCKED",
            "wrong SHA-256 is a hard blocker");

        var missing = NativeToolInventory.Inspect(PinFile(Path.Combine(root, "absent"), digest, os));
        Check(missing.HasBlockers && missing.Tools.Single(t => t.Id == "dot").Availability == "BLOCKED",
            "missing configured executable blocks (not SKIPPED)");

        var script = Path.Combine(root, os == "windows" ? "spoof.exe" : "spoof");
        File.WriteAllText(script, "#!/bin/sh\necho forged\n");
        if (OperatingSystem.IsLinux()) File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        var scriptDigest = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(script)));
        Check(NativeToolInventory.Inspect(PinFile(script, scriptDigest, os)).HasBlockers,
            "hash-matching script cannot impersonate a native executable");

        // A valid SHA over corrupt PE/ELF metadata still must never produce PIN_MATCH.
        var image = File.ReadAllBytes(binary);
        if (OperatingSystem.IsLinux())
        {
            Array.Clear(image, 24, 8); // ELF64 e_entry becomes zero.
        }
        else
        {
            var peOffset = BinaryPrimitives.ReadInt32LittleEndian(image.AsSpan(0x3c, 4));
            Array.Clear(image, peOffset + 24 + 16, 4); // PE32+ AddressOfEntryPoint
        }
        var invalidImage = Path.Combine(root, os == "windows" ? "missing-entry.exe" : "missing-entry");
        File.WriteAllBytes(invalidImage, image);
        if (OperatingSystem.IsLinux())
            File.SetUnixFileMode(invalidImage, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        var invalidImageSha = Convert.ToHexString(SHA256.HashData(image));
        Check(NativeToolInventory.Inspect(PinFile(invalidImage, invalidImageSha, os)).HasBlockers,
            "matching digest is insufficient for an image without an entry point");

        var emptyBinary = Path.Combine(root, "zero-length");
        File.WriteAllBytes(emptyBinary, []);
        Check(NativeToolInventory.Inspect(PinFile(emptyBinary, digest, os)).HasBlockers,
            "empty candidate is blocked before opening for a native hash");

        var emptyManifest = Path.Combine(root, "empty-manifest.json");
        File.WriteAllBytes(emptyManifest, []);
        Reject(() => NativeToolInventory.Inspect(emptyManifest),
            "empty manifest is refused before attempting to open a device or FIFO");

        if (os == "linux")
        {
            Check(NativeToolInventory.Inspect(PinFile("/dev/null", digest, os)).HasBlockers,
                "device path refused without blocking for executable input");
            Reject(() => NativeToolInventory.Inspect("/dev/null"),
                "device path refused without blocking for manifest input");
        }
        Reject(() => NativeToolInventory.Inspect(PinFile(binary, digest, os, version: "  ")),
            "whitespace-only declared version refused");
        Reject(() => NativeToolInventory.Inspect(PinFile(binary, digest, os, version: "r1  test")),
            "version with embedded whitespace refused");

        var otherOs = os == "windows" ? "linux" : "windows";
        Check(NativeToolInventory.Inspect(PinFile(binary, digest, otherOs))
                .Tools.Single(t => t.Id == "dot").Availability == "SKIPPED",
            "other OS pin cannot be silently used on this host");
        Reject(() => NativeToolInventory.Inspect(PinFile("relative.exe", digest, os)),
            "relative or PATH executable refused");
        var alias = Path.Combine(root, "..", Path.GetFileName(root), Path.GetFileName(binary));
        Reject(() => NativeToolInventory.Inspect(PinFile(alias, digest, os)),
            "noncanonical absolute pin path refused");
        Reject(() => NativeToolInventory.Inspect(PinFile(binary, "not-a-sha", os)),
            "invalid pin digest refused");
        Reject(() => NativeToolInventory.Inspect(PinFile(binary, digest, os, "project-supplied")),
            "project-provided unknown tool identity refused");
        Reject(() => NativeToolInventory.Inspect(Path.Combine(root, "missing-manifest.json")),
            "explicit but missing host manifest is a blocker");
        var duplicate = Path.Combine(root, "duplicate.json");
        File.WriteAllText(duplicate, """{"schemaVersion":1,"schemaVersion":1,"tools":[]}""");
        Reject(() => NativeToolInventory.Inspect(duplicate), "duplicate manifest property rejected");
        var unknown = Path.Combine(root, "unknown.json");
        File.WriteAllText(unknown, """{"schemaVersion":1,"tools":[],"autorun":true}""");
        Reject(() => NativeToolInventory.Inspect(unknown), "unknown autorun property rejected");
        var badType = Path.Combine(root, "wrong-type.json");
        File.WriteAllText(badType, """{"schemaVersion":"one","tools":[]}""");
        Reject(() => NativeToolInventory.Inspect(badType), "wrong manifest JSON type refused");
        var duplicateTool = Path.Combine(root, "duplicate-tool.json");
        var pinJson = File.ReadAllText(PinFile(binary, digest, os));
        using (var parsed = JsonDocument.Parse(pinJson))
        {
            var entry = parsed.RootElement.GetProperty("tools")[0].GetRawText();
            File.WriteAllText(duplicateTool, "{\"schemaVersion\":1,\"tools\":[" + entry + "," + entry + "]}");
        }
        Reject(() => NativeToolInventory.Inspect(duplicateTool), "duplicate tool identity refused");

        var oversizedManifest = Path.Combine(root, "oversized-manifest.json");
        File.WriteAllText(oversizedManifest, new string(' ', 65537));
        Reject(() => NativeToolInventory.Inspect(oversizedManifest), "over-limit host pin manifest refused");

        var validManifest = PinFile(binary, digest, os);
        var linkedManifest = Path.Combine(root, "linked-manifest.json");
        try
        {
            File.CreateSymbolicLink(linkedManifest, validManifest);
            Reject(() => NativeToolInventory.Inspect(linkedManifest),
                "linked host pin manifest refused before preflight");
        }
        catch (Exception e) when (e is UnauthorizedAccessException or IOException or PlatformNotSupportedException)
        {
            Console.WriteLine("SKIPPED: manifest symlink creation unavailable; no positive claim.");
        }

        var link = Path.Combine(root, "linked" + (os == "windows" ? ".exe" : ""));
        try
        {
            File.CreateSymbolicLink(link, binary);
            Check(NativeToolInventory.Inspect(PinFile(link, digest, os)).HasBlockers,
                "symlinked native tool refused");
        }
        catch (Exception e) when (e is UnauthorizedAccessException or IOException or PlatformNotSupportedException)
        {
            Console.WriteLine("SKIPPED: symbolic-link creation forbidden by runner; no positive claim.");
        }
    }
    else
        throw new PlatformNotSupportedException("Required native negative tests cannot execute on this host.");
}
finally
{
    Directory.Delete(root, recursive: true);
}
Console.WriteLine($"EXT00 completed {assertions} policy assertions; EDA invocations NOT RUN; GUI smoke NOT RUN.");
