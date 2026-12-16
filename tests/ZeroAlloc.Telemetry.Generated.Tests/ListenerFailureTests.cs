using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace ZeroAlloc.Telemetry.Generated.Tests;

/// <summary>
/// A callback of a listener that throws fails the call the way it did when the async core ran it:
/// the proxy returns a faulted awaitable and throws nothing itself, and the caller's current span
/// is the one it had before the call. The same tests pass on the proxy from before the fast path, which started the
/// span inside the async core.
/// </summary>
public sealed class ListenerFailureTests
{
    private static readonly InvalidOperationException Boom = new("listener failed");

    private static ActivityListener Listener(
        SampleActivity<ActivityContext>? sample = null, Action<Activity>? started = null, Action<Activity>? stopped = null) => new()
    {
        ShouldListenTo = s => string.Equals(s.Name, ListenerFailureService.SourceName, StringComparison.Ordinal),
        Sample = sample ?? ((ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded),
        ActivityStarted = started,
        ActivityStopped = stopped,
    };

    private static ActivityListener Attach(ActivityListener listener)
    {
        ActivitySource.AddActivityListener(listener);
        return listener;
    }

    private static async Task AssertFaulted(Task task, Exception expected)
    {
        var thrown = await Record(task).ConfigureAwait(true);
        thrown.Should().BeSameAs(expected);
        task.IsFaulted.Should().BeTrue();
    }

    private static async Task<Exception?> Record(Task task)
    {
        try
        {
            await task.ConfigureAwait(true);
            return null;
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ASamplerThatThrows_FaultsTheReturnedAwaitable(bool tagsAtStart)
    {
        using var listener = Attach(Listener(sample: (ref ActivityCreationOptions<ActivityContext> _) => throw Boom));
        var proxy = new ListenerFailureServiceInstrumented(new ListenerFailureService());
        Activity.Current.Should().BeNull();

        Task task = null!;
        Action call = () => task = tagsAtStart ? proxy.StepAsync(1).AsTask() : proxy.RunAsync();
        call.Should().NotThrow();

        await AssertFaulted(task, Boom).ConfigureAwait(true);
        Activity.Current.Should().BeNull();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnActivityStartedCallbackThatThrows_FaultsTheAwaitable_AndLeavesTheCallersSpanCurrent(bool tagsAtStart)
    {
        using var listener = Attach(Listener(started: _ => throw Boom));
        var proxy = new ListenerFailureServiceInstrumented(new ListenerFailureService());
        using var source = new ActivitySource("caller");
        using var callerListener = Attach(new ActivityListener
        {
            ShouldListenTo = s => string.Equals(s.Name, "caller", StringComparison.Ordinal),
            Sample = static (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
        });
        using var parent = source.StartActivity("parent");
        parent.Should().NotBeNull();
        Activity.Current.Should().BeSameAs(parent);

        Task task = null!;
        Action call = () => task = tagsAtStart ? proxy.StepAsync(1).AsTask() : proxy.RunAsync();
        call.Should().NotThrow();

        Activity.Current.Should().BeSameAs(parent);
        await AssertFaulted(task, Boom).ConfigureAwait(true);
        Activity.Current.Should().BeSameAs(parent);
    }

    [Fact]
    public async Task AnActivityStoppedCallbackThatThrows_OnACompletedCall_FaultsTheAwaitable_AndRestoresTheCaller()
    {
        using var listener = Attach(Listener(stopped: _ => throw Boom));
        var proxy = new ListenerFailureServiceInstrumented(new ListenerFailureService());
        Activity.Current.Should().BeNull();

        Task task = null!;
        Action call = () => task = proxy.RunAsync();
        call.Should().NotThrow();

        Activity.Current.Should().BeNull();
        await AssertFaulted(task, Boom).ConfigureAwait(true);
    }

    [Fact]
    public async Task AHistogramCallbackThatThrows_OnACompletedCall_FaultsTheAwaitable()
    {
        using var listener = Attach(Listener());
        using var meters = ThrowingMeterListener();
        var proxy = new ListenerFailureServiceInstrumented(new ListenerFailureService());

        ValueTask<int> awaitable = default;
        Action call = () => awaitable = proxy.ReadAsync(CancellationToken.None);
        call.Should().NotThrow();

        var thrown = await Record(awaitable.AsTask()).ConfigureAwait(true);
        thrown.Should().BeSameAs(Boom);
        Activity.Current.Should().BeNull();
    }

    [Fact]
    public async Task ACounterCallbackThatThrows_OnACompletedCall_WithNoSpan_FaultsTheAwaitable()
    {
        using var meters = ThrowingMeterListener();
        var proxy = new ListenerFailureServiceInstrumented(new ListenerFailureService());

        Task<int> task = null!;
        Action call = () => task = proxy.CountAsync();
        call.Should().NotThrow();

        var thrown = await Record(task).ConfigureAwait(true);
        thrown.Should().BeSameAs(Boom);
    }

    /// <summary>The proxy span is what Activity.Current is while a measurement is recorded, so trace-based exemplars find it.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AMeasurement_IsRecordedWhileTheProxySpanIsCurrent(bool completed)
    {
        using var listener = Attach(Listener());
        string? seen = null;
        using var meters = MeterListenerThat(() => seen = Activity.Current?.OperationName);
        var service = new ListenerFailureService(completed);
        var proxy = new ListenerFailureServiceInstrumented(service);

        var awaitable = proxy.ReadAsync(CancellationToken.None);
        Activity.Current.Should().BeNull();
        if (!completed)
            service.Complete();

        await awaitable.ConfigureAwait(true);

        seen.Should().Be("failure.timed");
        Activity.Current.Should().BeNull();
    }

    private static MeterListener ThrowingMeterListener() => MeterListenerThat(() => throw Boom);

    private static MeterListener MeterListenerThat(Action onMeasurement)
    {
        var meters = new MeterListener
        {
            InstrumentPublished = (instrument, listener) =>
            {
                if (string.Equals(instrument.Meter.Name, ListenerFailureService.SourceName, StringComparison.Ordinal))
                    listener.EnableMeasurementEvents(instrument);
            },
        };
        meters.SetMeasurementEventCallback<long>((_, _, _, _) => onMeasurement());
        meters.SetMeasurementEventCallback<double>((_, _, _, _) => onMeasurement());
        meters.Start();
        return meters;
    }
}
