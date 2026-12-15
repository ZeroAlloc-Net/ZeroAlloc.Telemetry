using System.Diagnostics;

namespace ZeroAlloc.Telemetry.Generated.Tests;

/// <summary>
/// Returns one task, built up front: still pending, or already completed. The inner call itself
/// allocates nothing, so anything allocated during a call is the proxy's.
/// </summary>
public sealed class SampledOutService : ISampledOutService
{
    public const string SourceName = "ZeroAlloc.Telemetry.Generated.Tests.SampledOut";

    private readonly TaskCompletionSource<int>? _pending;
    private readonly Task<int> _task;

    /// <param name="completed">Whether the returned task is already completed, with a value that no cache holds.</param>
    public SampledOutService(bool completed = false)
    {
        if (completed)
        {
            _task = Task.FromResult(1234);
        }
        else
        {
            _pending = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
            _task = _pending.Task;
        }
    }

    /// <summary>The span current while the last <see cref="RunAsync"/> or <see cref="FetchAsync"/> ran.</summary>
    public Activity? Observed { get; private set; }

    public Task RunAsync(int id)
    {
        Observed = Activity.Current;
        return _task;
    }

    public ValueTask StepAsync(int id) => new(_task);

    public ValueTask<int> ReadAsync(int id) => new(_task);

    public Task<int> FetchAsync(int id)
    {
        Observed = Activity.Current;
        return _task;
    }

    public int Compute(int id) => id;

    public Task SplitAsync(int id, out int shard)
    {
        shard = id;
        return _task;
    }

    /// <summary>Completes every call made so far, and every later one, with <paramref name="value"/>.</summary>
    public void Complete(int value) => _pending!.SetResult(value);
}
