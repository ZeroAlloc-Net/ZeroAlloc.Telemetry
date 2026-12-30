using System.Diagnostics;

namespace ZeroAlloc.Telemetry.Generated.Tests;

/// <summary>
/// The proxy starts the span of an awaitable method itself, in the public method, so a call the
/// sampler drops can return the inner awaitable as is. The async core used to start it, where the
/// span was current only inside that method's execution context.
/// </summary>
[Collection(SampledOutCollection.Name)]
public sealed class SampledOutBehaviorTests
{
    private static ActivityListener Record(List<Activity> stopped) => new()
    {
        ShouldListenTo = s => string.Equals(s.Name, SampledOutService.SourceName, StringComparison.Ordinal),
        Sample = static (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
        ActivityStopped = a =>
        {
            lock (stopped)
                stopped.Add(a);
        },
    };

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheSpan_IsCurrentForTheInnerCall_AndNotForTheCaller(bool completed)
    {
        var stopped = new List<Activity>();
        using var listener = Record(stopped);
        ActivitySource.AddActivityListener(listener);
        var inner = new SampledOutService(completed);
        var proxy = new SampledOutServiceInstrumented(inner);
        Activity.Current.Should().BeNull();

        var first = proxy.FetchAsync(1);
        var seenByInner = inner.Observed;

        // The caller's current span is what it was, so the next call is not nested in the first.
        Activity.Current.Should().BeNull();
        var second = proxy.RunAsync(2);
        Activity.Current.Should().BeNull();

        seenByInner.Should().NotBeNull();
        seenByInner!.OperationName.Should().Be("sampled.task_of_t");
        inner.Observed!.OperationName.Should().Be("sampled.task");
        inner.Observed.Parent.Should().BeNull();

        if (!completed)
            inner.Complete(5);

        (await first.ConfigureAwait(true)).Should().Be(completed ? 1234 : 5);
        await second.ConfigureAwait(true);
        Activity.Current.Should().BeNull();
        lock (stopped)
        {
            stopped.Select(a => a.OperationName).Should().BeEquivalentTo(["sampled.task_of_t", "sampled.task"]);
            stopped.Should().OnlyContain(a => a.Parent == null);
        }
    }

    [Fact]
    public async Task ASpanStartedUnderAParent_ReturnsToThatParent()
    {
        var stopped = new List<Activity>();
        using var listener = Record(stopped);
        ActivitySource.AddActivityListener(listener);
        var inner = new SampledOutService();
        var proxy = new SampledOutServiceInstrumented(inner);
        using var source = new ActivitySource(SampledOutService.SourceName);
        using var parent = source.StartActivity("parent");
        parent.Should().NotBeNull();

        var task = proxy.FetchAsync(1);

        Activity.Current.Should().BeSameAs(parent);
        inner.Observed!.Parent.Should().BeSameAs(parent);
        inner.Complete(5);
        await task.ConfigureAwait(true);
        Activity.Current.Should().BeSameAs(parent);
    }
}
