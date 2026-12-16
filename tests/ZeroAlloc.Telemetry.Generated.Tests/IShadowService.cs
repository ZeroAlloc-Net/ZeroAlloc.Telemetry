namespace ZeroAlloc.Telemetry.Generated.Tests;

/// <summary>
/// Parameters named like the proxy's own fields: the wrapped instance, the meter, the activity
/// source, a metric's field and a resolved span name field. The proxy has to read its fields, not
/// the parameters.
/// </summary>
[Instrument(ShadowService.SourceName)]
public interface IShadowService
{
    [Trace("shadow.run")]
    [Histogram("shadow")]
    Task<int> RunAsync(string _inner, int _meter, long _activitySource, int _shadow, CancellationToken ct);

    [Trace("{type}.named")]
    [Count("shadow.count")]
    ValueTask<int> NamedAsync(int _spanName_NamedAsync_1, int _shadow_count);

    [Trace("shadow.sync")]
    [Count("shadow.sync")]
    int Sync(string _inner, long _activitySource, int _shadow_sync);

    [Trace("shadow.split")]
    [Count("shadow.split")]
    Task SplitAsync(string _inner, int _shadow_split, out int shard);
}
