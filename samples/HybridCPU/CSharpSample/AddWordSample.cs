// Synthetic sample for the Studio C# viewer.
namespace HybridCpu.Sample;

public static class AddWordSample
{
    public static uint Add(uint left, uint right) => unchecked(left + right);
}
