using System.Diagnostics;

namespace ZeroAlloc.Telemetry.Generated.Tests;

/// <summary>
/// A parameter called like one of the proxy's fields neither breaks the generated file nor takes
/// the field's place: the call reaches the wrapped instance, the span is recorded under its name,
/// and the metric is recorded.
/// </summary>
public sealed class ShadowedFieldTests
{
    private static ActivityListener Record(List<string> stopped)
    {
        var listener = new ActivityListener
        {
            ShouldListenTo = s => string.Equals(s.Name, ShadowService.SourceName, StringComparison.Ordinal),
            Sample = static (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = a =>
            {
                lock (stopped)
                    stopped.Add(a.OperationName);
            },
        };
        ActivitySource.AddActivityListener(listener);
        return listener;
    }

    [Fact]
    public async Task AnAwaitableMethod_ReachesTheInstance_AndRecordsTheSpanAndTheMetric()
    {
        var stopped = new List<string>();
        using var listener = Record(stopped);
        using var metrics = new MetricCapture(ShadowService.SourceName);
        var inner = new ShadowService();
        var proxy = new ShadowServiceInstrumented(inner);

        var result = await proxy.RunAsync("a", 1, 2L, 3, CancellationToken.None).ConfigureAwait(true);

        result.Should().Be(42);
        inner.Calls.Should().Be(1);
        stopped.Should().Equal("shadow.run");
        metrics.ValuesOf("shadow").Should().ContainSingle();
    }

    [Fact]
    public async Task ATemplatedSpanName_IsReadFromTheField()
    {
        var stopped = new List<string>();
        using var listener = Record(stopped);
        using var metrics = new MetricCapture(ShadowService.SourceName);
        var inner = new ShadowService();
        var proxy = new ShadowServiceInstrumented(inner);

        var result = await proxy.NamedAsync(1, 2).ConfigureAwait(true);

        result.Should().Be(43);
        inner.Calls.Should().Be(1);
        stopped.Should().Equal("ShadowService.named");
        metrics.ValuesOf("shadow.count").Should().Equal(1);
    }

    [Fact]
    public void ASyncMethod_ReachesTheInstance_AndRecordsTheSpanAndTheMetric()
    {
        var stopped = new List<string>();
        using var listener = Record(stopped);
        using var metrics = new MetricCapture(ShadowService.SourceName);
        var inner = new ShadowService();
        var proxy = new ShadowServiceInstrumented(inner);

        proxy.Sync("a", 1L, 2).Should().Be(44);

        inner.Calls.Should().Be(1);
        stopped.Should().Equal("shadow.sync");
        metrics.ValuesOf("shadow.sync").Should().Equal(1);
    }

    [Fact]
    public async Task ASplitCall_ReachesTheInstance_AndRecordsTheSpanAndTheMetric()
    {
        var stopped = new List<string>();
        using var listener = Record(stopped);
        using var metrics = new MetricCapture(ShadowService.SourceName);
        var inner = new ShadowService();
        var proxy = new ShadowServiceInstrumented(inner);

        await proxy.SplitAsync("a", 1, out var shard).ConfigureAwait(true);

        shard.Should().Be(45);
        inner.Calls.Should().Be(1);
        stopped.Should().Equal("shadow.split");
        metrics.ValuesOf("shadow.split").Should().Equal(1);
    }
}
