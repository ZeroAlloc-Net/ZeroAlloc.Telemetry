namespace ZeroAlloc.Telemetry.Generated.Tests;

/// <summary>
/// Awaitable methods that a listener's callback can make fail: a plain span, a span with its tags
/// passed at the start, a span with a histogram, and a metric without a span.
/// </summary>
[Instrument(ListenerFailureService.SourceName)]
public interface IListenerFailureService
{
    [Trace("failure.plain")]
    Task RunAsync();

    [Trace("failure.tagged", TagsAtStart = true)]
    ValueTask StepAsync([TraceTag("failure.id")] int id);

    [Trace("failure.timed")]
    [Histogram("failure.timed.duration")]
    ValueTask<int> ReadAsync(CancellationToken ct);

    [Count("failure.counted")]
    Task<int> CountAsync();
}
