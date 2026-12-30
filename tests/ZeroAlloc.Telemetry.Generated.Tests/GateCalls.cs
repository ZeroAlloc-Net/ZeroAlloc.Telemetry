using ZeroAlloc.TestHelpers;

namespace ZeroAlloc.Telemetry.Generated.Tests;

internal static class GateCalls
{
    /// <summary>
    /// How many times <c>AllocationGate.AssertBudget</c> calls its action for <paramref name="calls"/>
    /// iterations: its warmup calls plus every call it measures. Counted rather than assumed, because
    /// the gate's warmup and number of measured windows are its own business and may change. Lets a
    /// gate keep one pending task per call without sizing the array by guess.
    /// </summary>
    public static int For(int calls)
    {
        var count = 0;
        AllocationGate.AssertBudget(0, calls, () => count++, "counting the gate's calls");
        return count;
    }
}
