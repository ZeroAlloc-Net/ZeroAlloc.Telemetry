namespace ZeroAlloc.Telemetry.Generated.Tests;

/// <summary>Metrics only, no span: what a service with a meter listener and no tracer pays.</summary>
[Instrument(MeteredService.SourceName)]
public interface IMeteredService
{
    [Count("metered.task_of_t.calls")]
    Task<int> FetchAsync(int id);

    [Count("metered.task.calls")]
    Task RunAsync(int id);

    [Histogram("metered.valuetask.duration")]
    ValueTask StepAsync(int id);

    [CountFromResult("metered.values", "")]
    ValueTask<int> ReadAsync(int id);
}
