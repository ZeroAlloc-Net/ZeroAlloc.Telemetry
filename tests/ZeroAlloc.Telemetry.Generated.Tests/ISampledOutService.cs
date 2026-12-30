namespace ZeroAlloc.Telemetry.Generated.Tests;

/// <summary>
/// One method per return shape the sampled-out and listener-enabled gates cover. Each has a span
/// and a metric, so the fast path has to check both.
/// </summary>
[Instrument(SampledOutService.SourceName)]
public interface ISampledOutService
{
    [Trace("sampled.task")]
    [Count("sampled.task.calls")]
    Task RunAsync(int id);

    [Trace("sampled.valuetask")]
    [Histogram("sampled.valuetask.duration")]
    ValueTask StepAsync(int id);

    [Trace("sampled.valuetask_of_t")]
    [CountFromResult("sampled.values", "")]
    ValueTask<int> ReadAsync(int id);

    [Trace("sampled.task_of_t")]
    [Count("sampled.task_of_t.calls")]
    Task<int> FetchAsync(int id);

    // A synchronous traced method.
    [Trace("sampled.sync")]
    [Count("sampled.sync.calls")]
    int Compute(int id);

    // The split-call shape: an out parameter cannot be carried into an async method.
    [Trace("sampled.split")]
    [Count("sampled.split.calls")]
    Task SplitAsync(int id, out int shard);
}
