using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CircuitWeave.Studio.BindingsExplorer;
using CircuitWeave.Studio.Contracts;

// Source fixture copied byte-for-byte from CircuitWeave commit
// 4119439cbab0836d0452a81becd530c663b81887:
// samples/HybridCPU/bindings.v0.2.json.
// Lock below is synthetic *format* coverage, NOT an admitted Roslyn/source closure.
static void Check(bool condition, string message)
{
    if (!condition) throw new Exception("FAIL: " + message);
}

static void Refuses(Action action, string code)
{
    try { action(); }
    catch (BindingsInspectorException ex)
    {
        Check(ex.Code == code, $"Expected {code}, got {ex.Code}: {ex.Message}");
        return;
    }
    throw new Exception($"FAIL: expected refusal {code}");
}

static string Change(string json, Action<JsonObject> change)
{
    var node = JsonNode.Parse(json)?.AsObject()
               ?? throw new Exception("Invalid test fixture.");
    change(node);
    return node.ToJsonString();
}

static JsonArray Items(JsonObject node) => node["bindings"]!.AsArray();
static JsonObject First(JsonObject node) => Items(node)[0]!.AsObject();
static string Hex(char c) => new(c, 64);
static string Digest(string text) =>
    Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();

// This supplies structurally valid v0.1 fields but absolutely no independent admission.
// Only values derivable from v0.2 are compared by the production inspector.
static string SyntheticLock(BindingsManifestDocument manifest) =>
    JsonSerializer.Serialize(new
    {
        schemaVersion = BindingsManifestInspector.LockVersion,
        manifestDigest = manifest.ManifestDigest,
        sourceClosureDigest = Hex('c'),
        toolchainDigest = manifest.ToolchainDigest,
        targetDigest = Hex('d'),
        bindings = manifest.Entries.Select(entry => new
        {
            bindingId = entry.BindingId,
            sourceSymbolDigest = entry.Source.SymbolDigest ?? Hex('a'),
            semanticContractDigest = Hex('b'),
            implementationDigest = entry.ImplementationDigest,
            status = entry.DeclaredManifestStatus
        }).ToArray()
    });

var fixture = File.ReadAllText(
    Path.Combine(AppContext.BaseDirectory, "Fixtures", "producer-bindings.v0.2.json"),
    Encoding.UTF8);
var manifest = BindingsManifestInspector.ParseManifest(fixture);
Check(manifest.Entries.Count == 3, "pinned producer sample has three entries");
Check(manifest.GeneratorTargetFramework == "net11.0" &&
      manifest.SdkPin == "11.0.100-rc.2.26504.105", "producer toolchain");
Check(manifest.Entries.SequenceEqual(manifest.Entries.OrderBy(x => x.BindingId, StringComparer.Ordinal)),
    "deterministic ordinal sorted bindings");
Check(BindingsManifestInspector.ParseManifest(manifest.CanonicalJson).CanonicalJson ==
      manifest.CanonicalJson, "producer v0.2 canonical replay");
Check(BindingsManifestInspector.ParseManifest(manifest.CanonicalJson).ManifestDigest ==
      manifest.ManifestDigest, "manifest canonical SHA-256 replay");
Check(manifest.Entries.Single(x => x.BindingId == "hybridcpu.scalar.addword.v1")
    .Source.Location.Repository == "https://github.com/yuriyyak23/HybridCPU-v2",
    "preserve declared source ownership");

// Two distinct overloaded signatures; names alone are never the identity.
string overloaded = Change(fixture, node =>
{
    var original = First(node);
    var second = original.DeepClone().AsObject();
    second["bindingId"] = "hybridcpu.scalar.addword.overload.v1";
    second["source"]!["parameterTypes"] =
        JsonSerializer.SerializeToNode(new[] { "System.UInt32", "System.UInt64" });
    second["hardware"]!["moduleName"] = "scalar_addw_u32";
    second["hardware"]!["semanticId"] = "scalar.addw.overload.u32.v1";
    Items(node).Insert(0, second);
});
var withOverloads = BindingsManifestInspector.ParseManifest(overloaded);
var overloads = withOverloads.Entries.Where(e =>
    e.Source.Member == "AddWord").ToArray();
Check(overloads.Length == 2, "two overloads imported");
Check(overloads[0].Source.ExactSymbol != overloads[1].Source.ExactSymbol,
    "exact signature distinguishes overloaded symbols");
Check(overloads.All(x => x.Source.Location.Commit ==
    "6946ccab9d888f7dae0a4d8e18480f436138acd9"), "source commit preserved");
var reversed = Change(overloaded, node =>
{
    var reverse = Items(node).Reverse().Select(item => item!.DeepClone()).ToArray();
    node["bindings"] = new JsonArray(reverse);
});
Check(BindingsManifestInspector.ParseManifest(reversed).CanonicalJson ==
      withOverloads.CanonicalJson, "input order does not change canonical manifest");
Check(BindingsManifestInspector.ParseManifest(reversed).ManifestDigest ==
      withOverloads.ManifestDigest, "input order does not change manifest digest");

// The real producer *authoring-only* fixture has no admitted assembly/body pins.
// The old inspector incorrectly reported an arbitrary synthetic source-symbol
// lock hash as "ManifestMatched" for this unpinned file.
var unpinned = BindingsManifestInspector.Inspect(overloaded, SyntheticLock(withOverloads));
Check(unpinned.Availability == BindingsInspectionAvailability.Degraded &&
      unpinned.Bindings.All(x => x.LockMatch == BindingLockMatch.Uncheckable) &&
      unpinned.Diagnostics.Any(x => x.Contains("UNCHECKABLE LOCK SOURCE")),
    "unpinned source metadata never reports a matched lock");

// Explicit synthetic pins allow exercising the format's comparison behavior,
// NOT demonstrating real source body resolution or independent verification.
string pinned = Change(overloaded, node =>
{
    char[] sourceChars = ['a', 'b', 'c', 'd'];
    char[] symbolChars = ['1', '2', '3', '4'];
    int i = 0;
    foreach (var item in Items(node))
    {
        var source = item!["source"]!.AsObject();
        source["assembly"] = "Synthetic.NonExecutable";
        source["sourceDigest"] = Hex(sourceChars[i]);
        source["symbolDigest"] = Hex(symbolChars[i]);
        i++;
    }
});
var withPins = BindingsManifestInspector.ParseManifest(pinned);

var lockJson = SyntheticLock(withPins);
var parsedLock = BindingsManifestInspector.ParseLock(lockJson);
Check(parsedLock.Bindings.Count == withPins.Entries.Count,
    "producer v0.1 lock shape accepted");
Check(BindingsManifestInspector.ParseLock(JsonNode.Parse(lockJson)!.ToJsonString())
    .ManifestDigest == parsedLock.ManifestDigest, "v0.1 lock JSON replay");
var inspection = BindingsManifestInspector.Inspect(pinned, lockJson);
Check(inspection.LockDocument is not null &&
      inspection.LockDocument.Bindings.Keys.Order(StringComparer.Ordinal)
          .SequenceEqual(parsedLock.Bindings.Keys.Order(StringComparer.Ordinal)),
    "S02 typed comparison receives the same strictly parsed lock IDs, including orphan entries");
Check(BindingsManifestInspector.Inspect(pinned, null).LockDocument is null,
    "S02 missing lock never creates a synthetic lock document");

Check(inspection.Availability == BindingsInspectionAvailability.Available &&
      inspection.Bindings.All(x => x.LockMatch == BindingLockMatch.ManifestMatched),
    "manifest/lock authored identity matches");
Check(inspection.Trust == StudioDocumentTrust.StructuralOnly &&
      inspection.Verification == StudioEvidenceStatus.NotRun &&
      inspection.Qualification == "UNQUALIFIED" &&
      inspection.Acceptance == "NOT ATTESTED", "no accidental proof promotion");
Check(inspection.Bindings.All(x =>
    x.AttributeIntent.Contains("NOT AVAILABLE") &&
    x.ResolverOwner.Contains("NOT RESOLVED")), "unpublished attributes/owner not invented");
Check(inspection.ManifestContentSha256 == Digest(pinned) &&
      inspection.LockContentSha256 == Digest(lockJson),
    "in-memory JSON input SHA-256 exposed, not a proof digest");
Check(inspection.TargetDigest == Hex('d') && inspection.SourceClosureDigest == Hex('c'),
    "target/closure digests displayed without asserting recomputation");

var missing = BindingsManifestInspector.Inspect(pinned, null);
Check(missing.Availability == BindingsInspectionAvailability.Degraded &&
      missing.Bindings.All(x => x.LockMatch == BindingLockMatch.Missing),
    "manifest-only degraded view");
var missingEntryLock = Change(lockJson, node => Items(node).RemoveAt(0));
var partial = BindingsManifestInspector.Inspect(pinned, missingEntryLock);
Check(partial.Availability == BindingsInspectionAvailability.Degraded &&
      partial.Bindings.Count(x => x.LockMatch == BindingLockMatch.Missing) == 1 &&
      partial.Diagnostics.Any(x => x.Contains("MISSING LOCK ENTRY")),
    "missing lock entries are visible");
var stale = BindingsManifestInspector.Inspect(pinned,
    Change(lockJson, node => node["manifestDigest"] = Hex('e')));
Check(stale.Availability == BindingsInspectionAvailability.Degraded &&
      stale.Bindings.All(x => x.LockMatch == BindingLockMatch.Stale) &&
      stale.Diagnostics.Any(x => x.Contains("STALE LOCK")),
    "stale manifest vs lock detected");
var staleImplementation = BindingsManifestInspector.Inspect(pinned,
    Change(lockJson, node => First(node)["implementationDigest"] = Hex('f')));
Check(staleImplementation.Availability == BindingsInspectionAvailability.Degraded &&
      staleImplementation.Bindings.Count(x => x.LockMatch == BindingLockMatch.Stale) == 1,
    "implementation drift detected");
var staleSource = BindingsManifestInspector.Inspect(pinned,
    Change(lockJson, node => First(node)["sourceSymbolDigest"] = Hex('f')));
Check(staleSource.Availability == BindingsInspectionAvailability.Degraded &&
      staleSource.Bindings.Count(x => x.LockMatch == BindingLockMatch.Stale) == 1,
    "declared source-symbol digest drift detected");
var orphan = BindingsManifestInspector.Inspect(pinned,
    Change(lockJson, node =>
    {
        var extra = First(node).DeepClone().AsObject();
        extra["bindingId"] = "extra.unaccounted.lock";
        Items(node).Add(extra);
    }));
Check(orphan.Availability == BindingsInspectionAvailability.Degraded &&
      orphan.Diagnostics.Any(x => x.Contains("ORPHAN LOCK")), "orphan lock visible");

// Lowercase 'verified' is a *producer-authored* value, not evidence verification.
// Uppercase 'Verified' is not part of the schema and must be rejected.
var forged = Change(pinned, node =>
{
    First(node)["status"] = "verified";
    First(node)["evidence"] = JsonSerializer.SerializeToNode(new[]
    {
        new { evidenceId = "untrusted", digest = Hex('e'), level = "proof" }
    });
});
var forgedInspection = BindingsManifestInspector.Inspect(forged,
    SyntheticLock(BindingsManifestInspector.ParseManifest(forged)));
Check(forgedInspection.Bindings.Any(x => x.DeclaredManifestStatus == "verified") &&
      forgedInspection.Trust != StudioDocumentTrust.VerifiedEvidence &&
      forgedInspection.Verification == StudioEvidenceStatus.NotRun &&
      forgedInspection.Bindings.All(x => x.Qualification == "UNQUALIFIED"),
    "forged verified evidence remains UNQUALIFIED");
Refuses(() => BindingsManifestInspector.ParseManifest(
    Change(pinned, node => First(node)["status"] = "Verified")),
    BindingsInspectorCodes.InvalidData);

// Strictness: versioned schemas, duplicate binding IDs, ambiguous owner and digests.
Refuses(() => BindingsManifestInspector.ParseManifest(
    Change(fixture, node => node["schemaVersion"] = "hwbindings/v99")),
    BindingsInspectorCodes.InvalidSchema);
Refuses(() => BindingsManifestInspector.ParseLock(
    Change(lockJson, node => node["schemaVersion"] = "hwbindings.lock/v0.2")),
    BindingsInspectorCodes.InvalidSchema);
Refuses(() => BindingsManifestInspector.ParseManifest(
    Change(fixture, node => Items(node).Add(First(node).DeepClone()))),
    BindingsInspectorCodes.DuplicateBinding);
// Producer allows multiple binding IDs to nominate the same exact owned
// symbol (e.g. different target policies). Do not invent a uniqueness rule.
var sameOwner = Change(fixture, node =>
{
    var duplicateSelector = First(node).DeepClone().AsObject();
    duplicateSelector["bindingId"] = "same-owner-different-binding-id";
    duplicateSelector["hardware"]!["moduleName"] = "same_source_different_target";
    Items(node).Add(duplicateSelector);
});
Check(BindingsManifestInspector.ParseManifest(sameOwner).Entries.Count == 4,
    "multiple binding IDs may nominate the same source owner");

// The same selector *with conflicting owner/pins* must still fail closed.
Refuses(() => BindingsManifestInspector.ParseManifest(
    Change(pinned, node =>
    {
        var conflict = First(node).DeepClone().AsObject();
        conflict["bindingId"] = "conflicting-source-pin";
        conflict["source"]!["symbolDigest"] = Hex('f');
        Items(node).Add(conflict);
    })), BindingsInspectorCodes.ConflictingSourceOwner);

// Producer HardwareManifestCodec rejects duplicate evidenceId inside one entry.
Refuses(() => BindingsManifestInspector.ParseManifest(
    Change(fixture, node =>
    {
        First(node)["evidence"] = JsonSerializer.SerializeToNode(new[]
        {
            new { evidenceId = "duplicate", digest = Hex('e'), level = "local" },
            new { evidenceId = "duplicate", digest = Hex('f'), level = "local" }
        });
    })), BindingsInspectorCodes.InvalidData);

Refuses(() => BindingsManifestInspector.ParseLock(
    Change(lockJson, node => Items(node).Add(First(node).DeepClone()))),
    BindingsInspectorCodes.DuplicateBinding);
Refuses(() => BindingsManifestInspector.ParseManifest(
    Change(fixture, node =>
    {
        var conflict = First(node).DeepClone().AsObject();
        conflict["bindingId"] = "conflicting-owner";
        conflict["source"]!["path"] = "another/repository/owner.cs";
        Items(node).Add(conflict);
    })), BindingsInspectorCodes.ConflictingSourceOwner);
Refuses(() => BindingsManifestInspector.ParseManifest(
    Change(fixture, node => First(node)["source"]!["symbolDigest"] = "not-a-digest")),
    BindingsInspectorCodes.InvalidDigest);
Refuses(() => BindingsManifestInspector.ParseLock(
    Change(lockJson, node => node["targetDigest"] = "bad")),
    BindingsInspectorCodes.InvalidDigest);
Refuses(() => BindingsManifestInspector.ParseManifest(
    Change(fixture, node => First(node)["source"]!["path"] = "../escape.cs")),
    BindingsInspectorCodes.InvalidPath);
Refuses(() => BindingsManifestInspector.ParseManifest(
    Change(fixture, node => First(node)["source"]!["path"] = "/tmp/absolute.cs")),
    BindingsInspectorCodes.InvalidPath);
Refuses(() => BindingsManifestInspector.ParseManifest(
    Change(fixture, node => node["otherField"] = "forbidden")),
    BindingsInspectorCodes.InvalidSchema);
Refuses(() => BindingsManifestInspector.ParseManifest(
    fixture.Replace("\"schemaVersion\":", "\"schemaVersion\":\"hwbindings/v0.2\",\"schemaVersion\":",
        StringComparison.Ordinal)), BindingsInspectorCodes.InvalidData);
Refuses(() => BindingsManifestInspector.ParseManifest(
    new string(' ', BindingsManifestInspector.MaxJsonBytes + 1)),
    BindingsInspectorCodes.TooLarge);

using (var cancelled = new CancellationTokenSource())
{
    cancelled.Cancel();
    try { _ = BindingsManifestInspector.Inspect(fixture, null, cancelled.Token); }
    catch (OperationCanceledException) { goto CancellationPassed; }
    throw new Exception("FAIL: cancellation not honored");
CancellationPassed:;
}

// Bounded project artifact path + content-integrity checks; no assembly load.
var root = Directory.CreateTempSubdirectory("s05-bindings-");
try
{
    var manifestBytes = Encoding.UTF8.GetBytes(pinned);
    var lockBytes = Encoding.UTF8.GetBytes(lockJson);
    File.WriteAllBytes(Path.Combine(root.FullName, "bindings.json"), manifestBytes);
    File.WriteAllBytes(Path.Combine(root.FullName, "bindings.lock.json"), lockBytes);
    var manifestRef = new StudioArtifactReference("bindings",
        StudioArtifactKind.HardwareBindings, "bindings.json",
        Digest(pinned), manifestBytes.LongLength, "application/json");
    var lockRef = new StudioArtifactReference("binding-lock",
        StudioArtifactKind.ToolchainLock, "bindings.lock.json",
        Digest(lockJson), lockBytes.LongLength, "application/json");
    var project = new StudioProjectManifest(StudioContractVersions.Project, "s05-fixture",
        "S05 synthetic lock - NOT QUALIFIED", [lockRef, manifestRef]);
    var reader = new BindingsWorkspaceReader();
    var opened = reader.OpenAsync(root.FullName, project).GetAwaiter().GetResult();
    Check(opened.Availability == BindingsInspectionAvailability.Available &&
          opened.ManifestArtifactHashChecked && opened.LockArtifactHashChecked &&
          opened.ManifestContentSha256 == Digest(pinned) &&
          opened.LockContentSha256 == Digest(lockJson) &&
          opened.Bindings.Count == withPins.Entries.Count,
        "workspace kind=hardwareBindings + locked file hashes");

    // Producer File.ReadAllText accepts UTF-8 BOM. Hash raw bytes including
    // BOM, but parse the same canonical v0.2 payload without the preamble.
    var bomBytes = new byte[manifestBytes.Length + 3];
    bomBytes[0] = 0xEF;
    bomBytes[1] = 0xBB;
    bomBytes[2] = 0xBF;
    manifestBytes.AsSpan().CopyTo(bomBytes.AsSpan(3));
    File.WriteAllBytes(Path.Combine(root.FullName, "bindings-bom.json"), bomBytes);
    var bomReference = manifestRef with
    {
        RelativePath = "bindings-bom.json",
        Sha256 = Convert.ToHexString(SHA256.HashData(bomBytes)).ToLowerInvariant(),
        ByteLength = bomBytes.LongLength
    };
    var bomResult = reader.OpenAsync(root.FullName,
        project with { Artifacts = [bomReference, lockRef] })
        .GetAwaiter().GetResult();
    Check(bomResult.Availability == BindingsInspectionAvailability.Available &&
          bomResult.ManifestDigest == withPins.ManifestDigest &&
          bomResult.ManifestContentSha256 == bomReference.Sha256 &&
          bomResult.ManifestContentSha256 != Digest(pinned) &&
          bomResult.ManifestArtifactHashChecked,
        "UTF-8 BOM accepted; raw bytes hashed separately from canonical JSON");

    var bomLockBytes = new byte[lockBytes.Length + 3];
    bomLockBytes[0] = 0xEF;
    bomLockBytes[1] = 0xBB;
    bomLockBytes[2] = 0xBF;
    lockBytes.AsSpan().CopyTo(bomLockBytes.AsSpan(3));
    File.WriteAllBytes(Path.Combine(root.FullName, "bindings-bom.lock.json"), bomLockBytes);
    var bomLockReference = lockRef with
    {
        RelativePath = "bindings-bom.lock.json",
        Sha256 = Convert.ToHexString(SHA256.HashData(bomLockBytes)).ToLowerInvariant(),
        ByteLength = bomLockBytes.LongLength
    };
    var lockBomResult = reader.OpenAsync(root.FullName,
        project with { Artifacts = [manifestRef, bomLockReference] })
        .GetAwaiter().GetResult();
    Check(lockBomResult.Availability == BindingsInspectionAvailability.Available &&
          lockBomResult.LockContentSha256 == bomLockReference.Sha256 &&
          lockBomResult.LockContentSha256 != Digest(lockJson),
        "lock content SHA-256 is the actual BOM-prefixed artifact bytes");

    File.WriteAllBytes(Path.Combine(root.FullName, "invalid-utf8.json"),
        [0xFF, 0xFE, 0x41]);
    Refuses(() => reader.OpenAsync(root.FullName,
        project with
        {
            Artifacts = [manifestRef with
            {
                RelativePath = "invalid-utf8.json", Sha256 = null, ByteLength = null
            }]
        }).GetAwaiter().GetResult(), BindingsInspectorCodes.InvalidData);

    // A producer can publish both manifest and lock under hardwareBindings.
    // This is unambiguous only when their separate artifact IDs are selected.
    var bothKinds = project with
    {
        Artifacts = [manifestRef, lockRef with { Kind = StudioArtifactKind.HardwareBindings }]
    };
    var explicitBoth = reader.OpenAsync(root.FullName, bothKinds,
        bindingArtifactId: "bindings", lockArtifactId: "binding-lock")
        .GetAwaiter().GetResult();
    Check(explicitBoth.Availability == BindingsInspectionAvailability.Available &&
          explicitBoth.LockArtifactHashChecked, "explicit manifest/lock IDs with same kind");
    Refuses(() => reader.OpenAsync(root.FullName, bothKinds)
        .GetAwaiter().GetResult(), BindingsInspectorCodes.InvalidArtifact);

    var none = reader.OpenAsync(root.FullName, project with
    {
        Artifacts = []
    }).GetAwaiter().GetResult();
    Check(none.Availability == BindingsInspectionAvailability.Empty &&
          none.Trust == StudioDocumentTrust.Untrusted &&
          none.Verification == StudioEvidenceStatus.NotRun,
        "no producer artifact => empty NOT RUN");

    Refuses(() => reader.OpenAsync(root.FullName, project with
    {
        Artifacts = [manifestRef with { RelativePath = "../bindings.json" }]
    }).GetAwaiter().GetResult(), BindingsInspectorCodes.InvalidPath);
    Refuses(() => reader.OpenAsync(root.FullName, project with
    {
        Artifacts = [manifestRef with { RelativePath = "/etc/passwd" }]
    }).GetAwaiter().GetResult(), BindingsInspectorCodes.InvalidPath);
    Refuses(() => reader.OpenAsync(root.FullName, project with
    {
        Artifacts = [manifestRef with { Sha256 = Hex('f') }]
    }).GetAwaiter().GetResult(), BindingsInspectorCodes.InvalidDigest);
    Refuses(() => reader.OpenAsync(root.FullName, project with
    {
        Artifacts = [manifestRef with { ByteLength = manifestBytes.LongLength + 1 }]
    }).GetAwaiter().GetResult(), BindingsInspectorCodes.InvalidDigest);
    Refuses(() => reader.OpenAsync(root.FullName, project with
    {
        SchemaVersion = "cwstudio.project/v99"
    }).GetAwaiter().GetResult(), BindingsInspectorCodes.InvalidSchema);
    Refuses(() => reader.OpenAsync(root.FullName, project with
    {
        Artifacts = [manifestRef, manifestRef]
    }).GetAwaiter().GetResult(), BindingsInspectorCodes.DuplicateBinding);

    File.WriteAllText(Path.Combine(root.FullName, "oversized.json"),
        new string('z', BindingsManifestInspector.MaxJsonBytes + 1));
    Refuses(() => reader.OpenAsync(root.FullName, project with
    {
        Artifacts = [manifestRef with
        {
            RelativePath = "oversized.json", Sha256 = null, ByteLength = null
        }]
    }).GetAwaiter().GetResult(), BindingsInspectorCodes.TooLarge);

    // GitHub Windows runners may not have symlink privilege; exercise on Unix.
    if (!OperatingSystem.IsWindows())
    {
        var outside = Path.Combine(Path.GetTempPath(), "s05-outside-" + Guid.NewGuid() + ".json");
        File.WriteAllText(outside, pinned);
        try
        {
            File.CreateSymbolicLink(Path.Combine(root.FullName, "linked.json"), outside);
            Refuses(() => reader.OpenAsync(root.FullName, project with
            {
                Artifacts = [manifestRef with
                {
                    RelativePath = "linked.json", Sha256 = null, ByteLength = null
                }]
            }).GetAwaiter().GetResult(), BindingsInspectorCodes.InvalidPath);
        }
        finally { File.Delete(outside); }

        // A symlink in the parent chain must also be forbidden, not just the
        // workspace leaf and the artifact's own descendants.
        var realParent = Path.Combine(root.FullName, "real-parent");
        var realChild = Path.Combine(realParent, "child");
        Directory.CreateDirectory(realChild);
        File.WriteAllText(Path.Combine(realChild, "bindings.json"), pinned);
        var linkedParent = Path.Combine(root.FullName, "linked-parent");
        Directory.CreateSymbolicLink(linkedParent, realParent);
        try
        {
            Refuses(() => reader.OpenAsync(Path.Combine(linkedParent, "child"),
                project with
                {
                    Artifacts = [manifestRef with { Sha256 = null, ByteLength = null }]
                }).GetAwaiter().GetResult(), BindingsInspectorCodes.InvalidPath);
        }
        finally { Directory.Delete(linkedParent); }
    }
    using var cancelledWorkspace = new CancellationTokenSource();
    cancelledWorkspace.Cancel();
    try
    {
        _ = reader.OpenAsync(root.FullName, project, cancellationToken:
            cancelledWorkspace.Token).GetAwaiter().GetResult();
        throw new Exception("FAIL: reader ignored cancellation");
    }
    catch (OperationCanceledException) { }
}
finally { root.Delete(recursive: true); }

await PeakRdlDumpSmoke.RunAsync(args.Length == 2 && args[0] == "--peakrdl-dump" ? args[1] : null);
await SystemRdlSourceSmoke.RunAsync();
await FuseSocCoreSmoke.RunAsync(args.Length == 3 && args[0] == "--fusesoc-cores" ? args[1..] : []);
await BenderManifestSmoke.RunAsync(args.Length == 3 && args[0] == "--bender-manifests" ? args[1..] : []);
await EdalizeConfigSmoke.RunAsync();
if (args.Length == 3 && args[0] == "--peakrdl-arrays")
    await PeakRdlDumpSmoke.RunArraysAsync(args[1], args[2]);
if (args.Length == 1)
{
    var reader = new IpBindingExampleInspection();
    var example = await reader.LoadAsync(args[0]);
    Check(example.SemanticId == "portable.fifo.v1" && example.Provider == "fusesoc" &&
          example.Version == "NOT_PINNED" && example.SourceDigest == "NOT_QUALIFIED" && example.PortCount == 0,
        "real producer example values were not preserved");
    var temporary = Path.Combine(Path.GetTempPath(), "cw-ipbinding-" + Guid.NewGuid().ToString("N") + ".json");
    try
    {
        File.Copy(args[0], temporary);
        var captured = await reader.LoadAsync(temporary);
        Check(await reader.IsCurrentAsync(captured), "fresh binding unexpectedly stale");
        Check(!await reader.IsCurrentAsync(captured with { Sha256 = "short" }) &&
              !await reader.IsCurrentAsync(captured with { Sha256 = new string('G', 64) }),
            "malformed captured IP binding digest is rejected before file recheck");
        using (var monitored = await CircuitWeave.Studio.Schematic.External.YosysObservationMonitor.StartAsync(
            Path.GetDirectoryName(temporary)!, new[] { Path.GetFileName(temporary) }, async ct =>
            {
                if (!await reader.IsCurrentAsync(captured, ct)) throw new InvalidDataException("STALE");
            }))
        {
            await File.AppendAllTextAsync(temporary, " ");
            var status = await monitored.Completion.WaitAsync(TimeSpan.FromSeconds(5));
            Check(status.Kind == CircuitWeave.Studio.Schematic.External.YosysObservationCompletionKind.Stale,
                "binding file change did not invalidate the observation");
        }
        await File.WriteAllTextAsync(temporary, await File.ReadAllTextAsync(args[0]));
        captured = await reader.LoadAsync(temporary);

        var sourceJson = await File.ReadAllTextAsync(temporary);
        await File.WriteAllTextAsync(temporary, sourceJson.Replace("\"ports\": []",
            "\"ports\": [{\"name\":\"clk\",\"direction\":\"input\",\"width\":1},{\"name\":\"data\",\"direction\":\"output\",\"width\":64,\"signed\":true,\"interface\":\"m_axis\",\"protocol\":\"axis\"}]"));
        var withPorts = await reader.LoadAsync(temporary);
        Check(withPorts.PortCount == 2 && withPorts.PortDeclarations.Count == 2 && withPorts.Ports.Count == 2 &&
            withPorts.Ports[0] == new IpBindingPortDeclaration("clk", "input", 1, false, null, null) &&
            withPorts.Ports[1] == new IpBindingPortDeclaration("data", "output", 64, true, "m_axis", "axis"),
            "typed port direction/width/sign/interface/protocol declarations loaded without qualification");
        foreach (var invalidPorts in new[]
        {
            "[{\"name\":\"clk\",\"direction\":\"input\",\"width\":1},{\"name\":\"CLK\",\"direction\":\"output\",\"width\":1}]",
            "[{\"name\":\"data\",\"direction\":\"output\",\"width\":0}]",
            "[{\"name\":\"data\",\"direction\":\"sideways\",\"width\":8}]",
            "[{\"name\":\"data\",\"direction\":\"output\",\"width\":8,\"command\":\"run\"}]"
        })
        {
            await File.WriteAllTextAsync(temporary, sourceJson.Replace("\"ports\": []", "\"ports\": " + invalidPorts, StringComparison.Ordinal));
            try { await reader.LoadAsync(temporary); throw new Exception("FAIL: invalid typed IP port accepted: " + invalidPorts); }
            catch (InvalidDataException) { }
        }
        foreach (var marker in new[] { "\u202e", "\u2028", "\u2029", "\u00ad", "\u200b" })
        {
            var deceptivePort = sourceJson.Replace("\"ports\": []",
                "\"ports\": [{\"name\":\"clk" + marker + "\",\"width\":1}]", StringComparison.Ordinal);
            await File.WriteAllTextAsync(temporary, deceptivePort);
            try { await reader.LoadAsync(temporary); throw new Exception("FAIL: unsafe Unicode port accepted: " + marker); }
            catch (InvalidDataException) { }
        }
        await File.WriteAllTextAsync(temporary, sourceJson);

        await File.AppendAllTextAsync(temporary, " ");
        Check(!await reader.IsCurrentAsync(captured), "changed binding accepted");
        await File.WriteAllTextAsync(temporary, "{\"semanticId\":\"a\",\"semanticId\":\"b\"}");
        try { await reader.LoadAsync(temporary); throw new Exception("FAIL: duplicate property accepted"); }
        catch (InvalidDataException) { }
        using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
        try { await reader.LoadAsync(temporary, cancelled.Token); throw new Exception("FAIL: cancellation ignored"); }
        catch (OperationCanceledException) { }
    }
    finally { File.Delete(temporary); }
    Console.WriteLine("PASS producer IP-binding example, stale file, duplicate field and cancellation; UNQUALIFIED");
}
Console.WriteLine("S05 bindings manifest/lock smoke PASS (fixture + synthetic lock; UNQUALIFIED, no Golden/RTL evidence).");
