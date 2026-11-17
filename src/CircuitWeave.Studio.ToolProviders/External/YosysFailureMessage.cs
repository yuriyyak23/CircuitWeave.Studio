namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>Bounded untrusted process error for a local structural observation.</summary>
internal static class YosysFailureMessage
{
    public static string Format(ToolExecutionReceipt receipt)
    {
        if (receipt.Status != ToolRunStatus.ProcessFailed || string.IsNullOrWhiteSpace(receipt.CapturedStderr))
            return receipt.Diagnostic;
        string source = receipt.CapturedStderr;
        char[] chars = source.Take(400).Select(c => char.IsControl(c) ? ' ' : c).ToArray();
        return receipt.Diagnostic + " (exit " + receipt.ExitCode + ") · stderr: " + new string(chars).Trim() +
            (source.Length > chars.Length ? "…" : "");
    }
}
