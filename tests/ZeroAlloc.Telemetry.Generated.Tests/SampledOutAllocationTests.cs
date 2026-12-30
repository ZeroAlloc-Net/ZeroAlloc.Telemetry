using System.Diagnostics;
using ZeroAlloc.TestHelpers;

namespace ZeroAlloc.Telemetry.Generated.Tests;

/// <summary>
/// A tracer is subscribed to the source but its sampler drops every span, as OpenTelemetry does at a
/// low sampling ratio. Nothing is recorded, so the proxy returns the inner awaitable as is: the
/// span is started first, and a null span with every instrument disabled is the quiet path. What is
/// left is the BCL's own allocation inside <c>StartActivity</c>, which every call pays.
/// </summary>
/// <remarks>
/// Before, the quiet check was <c>!HasListeners()</c>, true for any subscribed tracer, so every call
/// went through the async core: a state machine box and its tasks, 120 B for a Task and 128 B for a
/// ValueTask or ValueTask of T on top of the 48 B of StartActivity, whatever the sampler said. The inner methods return a task that is still pending,
/// so an async proxy could not finish synchronously. Allocations are counted on the current thread.
/// </remarks>
[Collection(SampledOutCollection.Name)]
public sealed class SampledOutAllocationTests
{
    private const int Calls = 1_000;

    // What ActivitySource.StartActivity allocates when a listener is subscribed and its sampler
    // returns None: 48 B per call on .NET 10 and 11, measured with no proxy involved. It is the
    // BCL's own cost of consulting the sampler, so a sampled-out call cannot reach 0 B; this is
    // the whole of what the proxy allocates now.
    private const int StartActivityBytes = 48;

    private static ActivityListener DropEverything() => new()
    {
        ShouldListenTo = s => string.Equals(s.Name, SampledOutService.SourceName, StringComparison.Ordinal),
        Sample = static (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.None,
    };

    [Fact]
    public async Task Task_WithASamplerThatDropsEverything_AddsOnlyTheSamplersAllocation()
    {
        using var listener = DropEverything();
        ActivitySource.AddActivityListener(listener);
        var inner = new SampledOutService();
        var proxy = new SampledOutServiceInstrumented(inner);
        var tasks = new Task[GateCalls.For(Calls)];
        var next = 0;

        AllocationGate.AssertBudget(
            StartActivityBytes, Calls, () => tasks[next] = proxy.RunAsync(next++), "SampledOutServiceInstrumented.RunAsync, sampler drops all");

        next.Should().Be(tasks.Length);
        tasks.Should().OnlyContain(t => !t.IsCompleted);
        inner.Complete(1);
        await Task.WhenAll(tasks).ConfigureAwait(true);
    }

    [Fact]
    public async Task ValueTask_WithASamplerThatDropsEverything_AddsOnlyTheSamplersAllocation()
    {
        using var listener = DropEverything();
        ActivitySource.AddActivityListener(listener);
        var inner = new SampledOutService();
        var proxy = new SampledOutServiceInstrumented(inner);
        var tasks = new ValueTask[GateCalls.For(Calls)];
        var next = 0;

        AllocationGate.AssertBudget(
            StartActivityBytes, Calls, () => tasks[next] = proxy.StepAsync(next++), "SampledOutServiceInstrumented.StepAsync, sampler drops all");

        next.Should().Be(tasks.Length);
        inner.Complete(1);
        foreach (var task in tasks)
            await task.ConfigureAwait(true);
    }

    [Fact]
    public async Task ValueTaskOfT_WithASamplerThatDropsEverything_AddsOnlyTheSamplersAllocation()
    {
        using var listener = DropEverything();
        ActivitySource.AddActivityListener(listener);
        var inner = new SampledOutService();
        var proxy = new SampledOutServiceInstrumented(inner);
        var tasks = new ValueTask<int>[GateCalls.For(Calls)];
        var next = 0;

        AllocationGate.AssertBudget(
            StartActivityBytes, Calls, () => tasks[next] = proxy.ReadAsync(next++), "SampledOutServiceInstrumented.ReadAsync, sampler drops all");

        next.Should().Be(tasks.Length);
        inner.Complete(42);
        foreach (var task in tasks)
            (await task.ConfigureAwait(true)).Should().Be(42);
    }

    [Fact]
    public async Task TaskOfT_WithASamplerThatDropsEverything_AddsOnlyTheSamplersAllocation()
    {
        using var listener = DropEverything();
        ActivitySource.AddActivityListener(listener);
        var inner = new SampledOutService();
        var proxy = new SampledOutServiceInstrumented(inner);
        var tasks = new Task<int>[GateCalls.For(Calls)];
        var next = 0;

        AllocationGate.AssertBudget(
            StartActivityBytes, Calls, () => tasks[next] = proxy.FetchAsync(next++), "SampledOutServiceInstrumented.FetchAsync, sampler drops all");

        next.Should().Be(tasks.Length);
        inner.Complete(42);
        foreach (var task in tasks)
            (await task.ConfigureAwait(true)).Should().Be(42);
    }

    [Fact]
    public async Task SplitCall_WithASamplerThatDropsEverything_AddsOnlyTheSamplersAllocation()
    {
        using var listener = DropEverything();
        ActivitySource.AddActivityListener(listener);
        var inner = new SampledOutService();
        var proxy = new SampledOutServiceInstrumented(inner);
        var tasks = new Task[GateCalls.For(Calls)];
        var next = 0;

        AllocationGate.AssertBudget(
            StartActivityBytes, Calls, () => tasks[next] = proxy.SplitAsync(next++, out _), "SampledOutServiceInstrumented.SplitAsync, sampler drops all");

        next.Should().Be(tasks.Length);
        inner.Complete(1);
        await Task.WhenAll(tasks).ConfigureAwait(true);
    }

    [Fact]
    public void Sync_WithASamplerThatDropsEverything_AddsOnlyTheSamplersAllocation()
    {
        using var listener = DropEverything();
        ActivitySource.AddActivityListener(listener);
        var proxy = new SampledOutServiceInstrumented(new SampledOutService());

        AllocationGate.AssertBudget(
            StartActivityBytes, Calls, () => proxy.Compute(1), "SampledOutServiceInstrumented.Compute, sampler drops all");
    }

    /// <summary>
    /// The same shapes with no tracer and no meter listener at all. A synchronous traced method and
    /// the split-call shape had no gate; the awaitable shapes are gated by <see cref="NoListenerAllocationTests"/>.
    /// </summary>
    [Fact]
    public async Task SplitCallAndSyncMethod_WithNoListener_AddsNoAllocation()
    {
        var inner = new SampledOutService();
        var proxy = new SampledOutServiceInstrumented(inner);
        var tasks = new Task[GateCalls.For(Calls)];
        var next = 0;

        AllocationGate.AssertBudget(
            0, Calls, () => tasks[next] = proxy.SplitAsync(next++, out _), "SampledOutServiceInstrumented.SplitAsync, no listener");
        AllocationGate.AssertBudget(
            0, Calls, () => proxy.Compute(1), "SampledOutServiceInstrumented.Compute, no listener");

        inner.Complete(1);
        await Task.WhenAll(tasks.Take(next)).ConfigureAwait(true);
    }

    /// <summary>
    /// The control: a sampler that records everything still gets its span, its tags and its metric.
    /// Without it a proxy that never started a span would pass the gates above.
    /// </summary>
    [Fact]
    public async Task WithASamplerThatRecords_TheSpanAndTheMetricAreRecorded()
    {
        using var capture = new MetricCapture(SampledOutService.SourceName);
        var spans = new List<string>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = s => string.Equals(s.Name, SampledOutService.SourceName, StringComparison.Ordinal),
            Sample = static (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = a =>
            {
                lock (spans)
                    spans.Add(a.OperationName);
            },
        };
        ActivitySource.AddActivityListener(listener);
        var proxy = new SampledOutServiceInstrumented(new SampledOutService(completed: true));

        (await proxy.FetchAsync(1).ConfigureAwait(true)).Should().Be(1234);
        await proxy.RunAsync(2).ConfigureAwait(true);

        lock (spans)
            spans.Should().Equal("sampled.task_of_t", "sampled.task");
        capture.ValuesOf("sampled.task_of_t.calls").Should().Equal(1d);
        capture.ValuesOf("sampled.task.calls").Should().Equal(1d);
    }
}
