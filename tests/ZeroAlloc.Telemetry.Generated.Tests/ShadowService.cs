namespace ZeroAlloc.Telemetry.Generated.Tests;

/// <summary>Counts its calls, so a test can tell that the proxy reached the wrapped instance.</summary>
public sealed class ShadowService : IShadowService
{
    public const string SourceName = "ZeroAlloc.Telemetry.Generated.Tests.Shadow";

    public int Calls { get; private set; }

    public Task<int> RunAsync(string _inner, int _meter, long _activitySource, int _shadow, CancellationToken ct)
    {
        Calls++;
        return Task.FromResult(42);
    }

    public ValueTask<int> NamedAsync(int _spanName_NamedAsync_1, int _shadow_count)
    {
        Calls++;
        return new ValueTask<int>(43);
    }

    public int Sync(string _inner, long _activitySource, int _shadow_sync)
    {
        Calls++;
        return 44;
    }

    public Task SplitAsync(string _inner, int _shadow_split, out int shard)
    {
        Calls++;
        shard = 45;
        return Task.CompletedTask;
    }
}
