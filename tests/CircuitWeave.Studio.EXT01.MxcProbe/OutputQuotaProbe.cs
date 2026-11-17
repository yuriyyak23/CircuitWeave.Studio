internal static class OutputQuotaProbe
{
    public static async Task RunAsync()
    {
        using var bytes = new MemoryStream(new byte[5]);
        using var bounded = new QuotaReadStream(bytes, 4);
        var buffer = new byte[4];
        if (await bounded.ReadAsync(buffer) != 4) throw new InvalidDataException("Quota boundary failed.");
        await RefuseAsync(bounded, buffer);
        await RefuseAsync(bounded, buffer);
        Console.WriteLine("PASS cumulative stdout quota and poisoned stream");
    }

    private static async Task RefuseAsync(Stream stream, byte[] buffer)
    {
        try { _ = await stream.ReadAsync(buffer); }
        catch (InvalidDataException) { return; }
        throw new InvalidDataException("Expected output quota refusal.");
    }
}
