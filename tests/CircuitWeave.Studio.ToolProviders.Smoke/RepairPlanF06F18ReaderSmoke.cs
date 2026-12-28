using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.ToolProviders.External;

internal static class RepairPlanF06F18ReaderSmoke
{
    private const BindingFlags InstanceFlags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const BindingFlags StaticFlags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    public static void Run()
    {
        CheckBoundPropertyCount();
        CheckDefFraming();
        CheckStudioCoreSourceTextDraft();
        CheckStudioCoreEffectMapDraftParser();
        CheckTypedEffectMapResult();
        Console.WriteLine("RepairPlan F06/F18 and FG-S01 source decode checks passed.");
    }

    private static void CheckTypedEffectMapResult()
    {
        byte[] valid = Encoding.UTF8.GetBytes("{\"schema\":\"circuitweave.step-schedule-effect-map/v1-draft\",\"boundarySha256\":\"" + new string('a',64) + "\",\"imageSha256\":\"" + new string('b',64) + "\",\"sourceRegionId\":\"r\",\"backingRegionId\":\"r\",\"effects\":[{" +
            "\"ordinal\":0,\"alias\":\"step.fetch-opcode\",\"sourceEffectId\":\"x\",\"blockId\":\"b\",\"effectOrder\":1,\"indexValueId\":\"i\",\"dataValueId\":\"d\",\"inputVersion\":\"mem_v0\",\"outputVersion\":null,\"sourcePath\":\"p\",\"sourceStart\":0,\"sourceLength\":1,\"sourceSha256\":\"" + new string('c',64) + "\"},{" +
            "\"ordinal\":1,\"alias\":\"sta.read-low\",\"sourceEffectId\":\"x\",\"blockId\":\"b\",\"effectOrder\":2,\"indexValueId\":\"i\",\"dataValueId\":\"d\",\"inputVersion\":\"mem_v0\",\"outputVersion\":null,\"sourcePath\":\"p\",\"sourceStart\":0,\"sourceLength\":1,\"sourceSha256\":\"" + new string('c',64) + "\"},{" +
            "\"ordinal\":2,\"alias\":\"sta.read-high\",\"sourceEffectId\":\"x\",\"blockId\":\"b\",\"effectOrder\":3,\"indexValueId\":\"i\",\"dataValueId\":\"d\",\"inputVersion\":\"mem_v0\",\"outputVersion\":null,\"sourcePath\":\"p\",\"sourceStart\":0,\"sourceLength\":1,\"sourceSha256\":\"" + new string('c',64) + "\"},{" +
            "\"ordinal\":3,\"alias\":\"sta.write-accumulator\",\"sourceEffectId\":\"x\",\"blockId\":\"b\",\"effectOrder\":4,\"indexValueId\":\"i\",\"dataValueId\":\"d\",\"inputVersion\":\"mem_v0\",\"outputVersion\":\"mem_v1\",\"sourcePath\":\"p\",\"sourceStart\":0,\"sourceLength\":1,\"sourceSha256\":\"" + new string('c',64) + "\"}]}" );
        var accepted = StudioCoreEffectMapDraftReadResult.ReadSyntaxOnly(valid);
        Require(accepted.Accepted && accepted.CandidateOnly && accepted.CapabilityAvailable == false && accepted.Refusal is null, "typed accepted result mismatch");
        var semanticUnavailable = accepted.RequireSemanticAdmission();
        Require(!semanticUnavailable.Accepted && !semanticUnavailable.CandidateOnly &&
            semanticUnavailable.Refusal == StudioCoreEffectMapDraftRefusalCode.SemanticAdmissionUnavailable &&
            semanticUnavailable.CapabilityAvailable == false, "semantic admission was not refused as unavailable");
        var missing = StudioCoreEffectMapDraftReadResult.ReadSyntaxOnly(ReadOnlyMemory<byte>.Empty);
        Require(missing.Refusal == StudioCoreEffectMapDraftRefusalCode.MissingArtifact && !missing.Accepted, "missing result mismatch");
        Require(ReferenceEquals(missing, missing.RequireSemanticAdmission()), "missing refusal was not preserved");
        using var cancelledEmptyCts = new CancellationTokenSource(); cancelledEmptyCts.Cancel();
        var cancelledEmpty = StudioCoreEffectMapDraftReadResult.ReadSyntaxOnly(ReadOnlyMemory<byte>.Empty,
            cancelledEmptyCts.Token);
        Require(cancelledEmpty.Refusal == StudioCoreEffectMapDraftRefusalCode.Cancelled &&
            ReferenceEquals(cancelledEmpty, cancelledEmpty.RequireSemanticAdmission()),
            "pre-cancelled empty input did not preserve cancellation priority");
        var invalid = StudioCoreEffectMapDraftReadResult.ReadSyntaxOnly(new byte[] { 1, 2, 3 });
        Require(invalid.Refusal == StudioCoreEffectMapDraftRefusalCode.InvalidOrNonCanonicalSyntax, "invalid result mismatch");
        Require(ReferenceEquals(invalid, invalid.RequireSemanticAdmission()), "syntax refusal was not preserved");
        using var cts = new CancellationTokenSource(); cts.Cancel();
        var cancelled = StudioCoreEffectMapDraftReadResult.ReadSyntaxOnly(valid, cts.Token);
        Require(cancelled.Refusal == StudioCoreEffectMapDraftRefusalCode.Cancelled, "cancelled result mismatch");
        Require(ReferenceEquals(cancelled, cancelled.RequireSemanticAdmission()), "cancelled refusal was not preserved");
    }

    private static void CheckStudioCoreEffectMapDraftParser()
    {
        string Row(int i, string alias, string output = "null") =>
            $"{{\"ordinal\":{i},\"alias\":\"{alias}\",\"sourceEffectId\":\"same\",\"blockId\":\"b0\",\"effectOrder\":{i + 1},\"indexValueId\":\"i{i}\",\"dataValueId\":\"d{i}\",\"inputVersion\":\"mem_v0\",\"outputVersion\":{output},\"sourcePath\":\"Cpu.cs\",\"sourceStart\":{i},\"sourceLength\":1,\"sourceSha256\":\"{new string('a',64)}\"}}";
        string Json() => "{\"schema\":\"circuitweave.step-schedule-effect-map/v1-draft\",\"boundarySha256\":\"" + new string('a',64) + "\",\"imageSha256\":\"" + new string('b',64) + "\",\"sourceRegionId\":\"r\",\"backingRegionId\":\"r\",\"effects\":[" + string.Join(',', Row(0,"step.fetch-opcode"), Row(1,"sta.read-low"), Row(2,"sta.read-high"), Row(3,"sta.write-accumulator", "\"mem_v1\"")) + "]}";
        byte[] valid = Encoding.UTF8.GetBytes(Json());
        Require(StudioCoreEffectMapDraftParser.HasCanonicalSyntax(valid), "valid effect map refused");
        Require(!StudioCoreEffectMapDraftParser.HasCanonicalSyntax(Encoding.UTF8.GetBytes(Json().Replace("\"sta.read-low\"", "\"sta.read-high\"", StringComparison.Ordinal))), "alias order accepted");
        Require(!StudioCoreEffectMapDraftParser.HasCanonicalSyntax(Encoding.UTF8.GetBytes(Json().Replace("\"boundarySha256\":\"" + new string('a',64), "\"boundarySha256\":\"" + new string('A',64), StringComparison.Ordinal))), "uppercase hash accepted");
        Require(!StudioCoreEffectMapDraftParser.HasCanonicalSyntax(new byte[] {0xef,0xbb,0xbf}.Concat(valid).ToArray()), "BOM accepted");
        Require(!StudioCoreEffectMapDraftParser.HasCanonicalSyntax(new byte[] {0xff,0xfe}), "invalid UTF-8 accepted");
        Require(!StudioCoreEffectMapDraftParser.HasCanonicalSyntax(Encoding.UTF8.GetBytes(Json().Replace("\"schema\":", "\"unknown\":1,\"schema\":", StringComparison.Ordinal))), "unknown field accepted");
        Require(!StudioCoreEffectMapDraftParser.HasCanonicalSyntax(Encoding.UTF8.GetBytes(Json().Replace("\"schema\":", "\"schema\":\"x\",\"schema\":", StringComparison.Ordinal))), "duplicate key accepted");
        Require(!StudioCoreEffectMapDraftParser.HasCanonicalSyntax(new byte[65537]), "length limit accepted");
        string deep = "{" + string.Concat(Enumerable.Repeat("\"x\":{", 5)) + "0" + string.Concat(Enumerable.Repeat("}", 5)) + "}";
        Require(!StudioCoreEffectMapDraftParser.HasCanonicalSyntax(Encoding.UTF8.GetBytes(deep)), "depth limit accepted");
        Require(!StudioCoreEffectMapDraftParser.HasCanonicalSyntax(Encoding.UTF8.GetBytes(Json().Replace("\"effects\":[", "\"effects\":[{" + "\"ordinal\":0},", StringComparison.Ordinal))), "duplicate occurrence accepted");
        using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
        try { StudioCoreEffectMapDraftParser.HasCanonicalSyntax(valid, cancelled.Token); throw new InvalidOperationException("cancel accepted"); }
        catch (OperationCanceledException) { }
    }

    private static void CheckStudioCoreSourceTextDraft()
    {
        static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        byte[] raw = Encoding.UTF8.GetBytes("alpha😀omega");
        string semantic = Encoding.UTF8.GetString(raw);
        string rawHash = Hash(raw);
        string semanticHash = Hash(Encoding.UTF8.GetBytes(semantic));
        Require(StudioCoreSourceTextDraft.CheckSpan(raw, raw.Length, 64, rawHash, semanticHash, 5, 2),
            "valid supplementary scalar span refused");
        Require(!StudioCoreSourceTextDraft.CheckSpan(raw, raw.Length, 64, rawHash, semanticHash, 6, 1),
            "split surrogate span accepted");
        byte[] bom = [0xef, 0xbb, 0xbf, .. raw];
        Require(StudioCoreSourceTextDraft.CheckSpan(bom, bom.Length, 64, Hash(bom), semanticHash, 5, 2),
            "single UTF-8 BOM refused");
        byte[] invalid = [0xc3, 0x28];
        Require(!StudioCoreSourceTextDraft.CheckSpan(invalid, invalid.Length, 64, Hash(invalid), semanticHash, 0, 1),
            "invalid UTF-8 accepted");
        Require(!StudioCoreSourceTextDraft.CheckSpan(raw, raw.Length, raw.Length - 1, rawHash, semanticHash, 0, 1),
            "byte cap overflow accepted");
        Require(!StudioCoreSourceTextDraft.CheckSpan(raw, raw.Length + 1, 64, rawHash, semanticHash, 0, 1),
            "raw length mismatch accepted");
        Require(!StudioCoreSourceTextDraft.CheckSpan(raw, raw.Length, 64, new string('0', 64), semanticHash, 0, 1),
            "raw digest mismatch accepted");
        Require(!StudioCoreSourceTextDraft.CheckSpan(raw, raw.Length, 64, rawHash, new string('0', 64), 0, 1),
            "semantic digest mismatch accepted");
        Require(!StudioCoreSourceTextDraft.CheckSpan(raw, raw.Length, 64, rawHash, semanticHash, int.MaxValue, 1),
            "overflowing span accepted");
        Require(!StudioCoreSourceTextDraft.CapabilityAvailable, "draft unexpectedly enabled capability");
    }

    private static void CheckBoundPropertyCount()
    {
        Type reader = typeof(StudioPackedTransitionCandidateV1Reader);
        Type validatorType = reader.GetNestedType("Validator", BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("Validator type missing.");
        Type ownedType = validatorType.GetNestedType("OwnedDocument", BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("OwnedDocument type missing.");
        Type elementType = validatorType.GetNestedType("BoundElement", BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("BoundElement type missing.");
        MethodInfo count = validatorType.GetMethod("CountPropertiesAtMost", InstanceFlags)
            ?? throw new InvalidOperationException("CountPropertiesAtMost method missing.");
        ConstructorInfo ownedConstructor = ownedType.GetConstructors(InstanceFlags)
            .Single(constructor => constructor.GetParameters() is [{ ParameterType: var parameterType }] &&
                parameterType == typeof(JsonDocument));
        ConstructorInfo elementConstructor = elementType.GetConstructors(InstanceFlags)
            .Single(constructor => constructor.GetParameters() is
                [{ ParameterType: var ownerType }, { ParameterType: var valueType }] &&
                ownerType == ownedType && valueType == typeof(JsonElement));
        object validator = Activator.CreateInstance(validatorType, nonPublic: true)
            ?? throw new InvalidOperationException("Validator construction failed.");

        using JsonDocument exactlyBound = JsonDocument.Parse("{\"a\":1,\"b\":2,\"c\":3,\"d\":4}");
        object boundElement = MakeBoundElement(exactlyBound);
        object?[] args = [boundElement, 4, CancellationToken.None, DateTimeOffset.UtcNow.AddMinutes(1)];
        object? result = count.Invoke(validator, args);
        Require(result is 4, "property count at the limit must be accepted");

        using JsonDocument overBound = JsonDocument.Parse("{\"a\":1,\"b\":2,\"c\":3,\"d\":4,\"e\":5}");
        object overBoundElement = MakeBoundElement(overBound);
        ExpectInvocationFailure<InvalidDataException>(() => count.Invoke(validator,
            [overBoundElement, 4, CancellationToken.None, DateTimeOffset.UtcNow.AddMinutes(1)]),
            "first property beyond the limit must refuse");

        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        ExpectInvocationFailure<OperationCanceledException>(() => count.Invoke(validator,
            [boundElement, 4, cancelled.Token, DateTimeOffset.UtcNow.AddMinutes(1)]),
            "cancelled property counting must stop before accepting input");

        object MakeBoundElement(JsonDocument document)
        {
            object owned = ownedConstructor.Invoke([document]);
            return elementConstructor.Invoke([owned, document.RootElement]);
        }
    }

    private static void CheckDefFraming()
    {
        MethodInfo read = typeof(OpenRoadWslPhysicalRun).GetMethod("ReadGuestArtifact", StaticFlags)
            ?? throw new InvalidOperationException("ReadGuestArtifact method missing.");
        string frame = "TEST_DEF";
        byte[] raw = [0x00, 0xFF, 0x0A, 0x0D, 0x80, 0x41];
        object?[] args = [Frame(frame, Convert.ToBase64String(raw)), frame, 0, 0, 32];
        byte[] decoded = (byte[])(read.Invoke(null, args)
            ?? throw new InvalidOperationException("ReadGuestArtifact returned null."));
        Require(decoded.AsSpan().SequenceEqual(raw), "DEF frame must preserve exact binary bytes");
        Require((int)args[2]! > 0, "DEF frame reader must advance its cursor");

        ExpectInvocationFailure<InvalidDataException>(() => read.Invoke(null,
            ["no frame", frame, 0, 0, 32]), "missing DEF frame must refuse");
        string oneFrame = Frame(frame, Convert.ToBase64String(raw));
        ExpectInvocationFailure<InvalidDataException>(() => read.Invoke(null,
            [oneFrame + oneFrame, frame, 0, 0, 32]), "duplicate DEF frame must refuse");
        ExpectInvocationFailure<InvalidDataException>(() => read.Invoke(null,
            [Frame(frame, "AA== \n"), frame, 0, 0, 32]), "noncanonical base64 frame must refuse");
        ExpectInvocationFailure<InvalidDataException>(() => read.Invoke(null,
            [Frame(frame, Convert.ToBase64String([1, 2, 3, 4, 5])), frame, 0, 0, 4]),
            "oversized DEF frame must refuse");
        byte[] boundary = new byte[512 * 1024];
        string boundaryFrame = Frame(frame, Convert.ToBase64String(boundary));
        byte[] boundaryDecoded = (byte[])(read.Invoke(null, [boundaryFrame, frame, 0, 0, 512 * 1024])
            ?? throw new InvalidOperationException("boundary frame returned null"));
        Require(boundaryDecoded.Length == boundary.Length, "524288-byte DEF boundary must be accepted");
        ExpectInvocationFailure<InvalidDataException>(() => read.Invoke(null,
            [Frame(frame, Convert.ToBase64String(new byte[512 * 1024 + 1])), frame, 0, 0, 512 * 1024]),
            "524289-byte DEF must refuse");
        ExpectInvocationFailure<InvalidDataException>(() => read.Invoke(null,
            [Frame(frame, string.Empty), frame, 0, 0, 512 * 1024]),
            "empty DEF frame must refuse");
    }

    private static string Frame(string frame, string encoded) =>
        $"\n{frame}_BEGIN\n{encoded}\n{frame}_END\n";

    private static void ExpectInvocationFailure<T>(Action action, string message) where T : Exception
    {
        try { action(); }
        catch (TargetInvocationException error) when (error.InnerException is T) { return; }
        throw new InvalidOperationException(message);
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
