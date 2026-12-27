using System.Reflection;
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
        Console.WriteLine("RepairPlan F06/F18 reader checks passed: bounded property count/cancellation and binary DEF framing.");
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
