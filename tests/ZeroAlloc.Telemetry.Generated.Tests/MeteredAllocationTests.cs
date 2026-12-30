using ZeroAlloc.TestHelpers;

namespace ZeroAlloc.Telemetry.Generated.Tests;

/// <summary>
/// A meter listener is attached and the proxy has no tracer: the usual production state of a service
/// that exports metrics. Every call is recorded, so every call goes through the instrumented path.
/// </summary>
/// <remarks>
/// When the inner awaitable has already completed successfully the proxy records and returns it as is,
/// with no async method: its Task of T used to cost a new task per call. A pending one still needs the
/// async core, whose state machine is boxed. The listener discards the measurements, so what is counted
/// is the proxy and the instruments, not a recording listener. Allocations are counted on the current
/// thread.
/// </remarks>
[Collection(MeteredCollection.Name)]
public sealed class MeteredAllocationTests
{
    private const int Calls = 1_000;

    [Fact]
    public async Task TaskOfT_CompletedInner_WithAMeterListener_AddsNoAllocation()
    {
        using var listener = new EnabledMeterListener(MeteredService.SourceName);
        var proxy = new MeteredServiceInstrumented(new MeteredService(completed: true));

        // The inner task holds 1234, which no task cache holds, so a new task per call would show.
        AllocationGate.AssertBudget(0, Calls, () => _ = proxy.FetchAsync(1), "MeteredServiceInstrumented.FetchAsync, completed inner, meter listener");
        (await proxy.FetchAsync(1).ConfigureAwait(true)).Should().Be(1234);
    }

    [Fact]
    public async Task Task_CompletedInner_WithAMeterListener_AddsNoAllocation()
    {
        using var listener = new EnabledMeterListener(MeteredService.SourceName);
        var proxy = new MeteredServiceInstrumented(new MeteredService(completed: true));

        AllocationGate.AssertBudget(0, Calls, () => _ = proxy.RunAsync(1), "MeteredServiceInstrumented.RunAsync, completed inner, meter listener");
        await proxy.RunAsync(1).ConfigureAwait(true);
    }

    [Fact]
    public async Task ValueTask_CompletedInner_WithAMeterListener_AddsNoAllocation()
    {
        using var listener = new EnabledMeterListener(MeteredService.SourceName);
        var proxy = new MeteredServiceInstrumented(new MeteredService(completed: true));

        AllocationGate.AssertBudget(0, Calls, () => _ = proxy.StepAsync(1), "MeteredServiceInstrumented.StepAsync, completed inner, meter listener");
        await proxy.StepAsync(1).ConfigureAwait(true);
    }

    [Fact]
    public async Task ValueTaskOfT_CompletedInner_WithAMeterListener_AddsNoAllocation()
    {
        using var listener = new EnabledMeterListener(MeteredService.SourceName);
        var proxy = new MeteredServiceInstrumented(new MeteredService(completed: true));

        AllocationGate.AssertBudget(0, Calls, () => _ = proxy.ReadAsync(1), "MeteredServiceInstrumented.ReadAsync, completed inner, meter listener");
        (await proxy.ReadAsync(1).ConfigureAwait(true)).Should().Be(1234);
    }

    // A pending inner awaitable: the proxy has to await it, so the async core boxes its state machine.
    // The figures pin that cost. They are not a target: a state machine for an awaitable that really
    // suspends cannot be avoided without a pooled builder, which the proxy does not use.

    [Fact]
    public async Task TaskOfT_PendingInner_WithAMeterListener_PinsTheStateMachineBox()
    {
        using var listener = new EnabledMeterListener(MeteredService.SourceName);
        var inner = new MeteredService();
        var proxy = new MeteredServiceInstrumented(inner);
        var tasks = new Task<int>[GateCalls.For(Calls)];
        var next = 0;

        // The async core's state machine box, and the Task of T it returns.
        AllocationGate.AssertBudget(PendingTaskOfTBytes, Calls, () => tasks[next] = proxy.FetchAsync(next++), "MeteredServiceInstrumented.FetchAsync, pending inner, meter listener");

        inner.Complete(5);
        next.Should().Be(tasks.Length);
        foreach (var task in tasks)
            (await task.ConfigureAwait(true)).Should().Be(5);
    }

    [Fact]
    public async Task ValueTaskOfT_PendingInner_WithAMeterListener_PinsTheStateMachineBox()
    {
        using var listener = new EnabledMeterListener(MeteredService.SourceName);
        var inner = new MeteredService();
        var proxy = new MeteredServiceInstrumented(inner);
        var tasks = new ValueTask<int>[GateCalls.For(Calls)];
        var next = 0;

        // The async core's state machine box, which the ValueTask returned wraps.
        AllocationGate.AssertBudget(PendingValueTaskOfTBytes, Calls, () => tasks[next] = proxy.ReadAsync(next++), "MeteredServiceInstrumented.ReadAsync, pending inner, meter listener");

        inner.Complete(5);
        next.Should().Be(tasks.Length);
        foreach (var task in tasks)
            (await task.ConfigureAwait(true)).Should().Be(5);
    }

    // Measured on .NET 10 and 11.
    private const int PendingTaskOfTBytes = 112;
    private const int PendingValueTaskOfTBytes = 128;
}
