namespace ZeroAlloc.Telemetry.Generated.Tests;

/// <summary>Completes every call at once, or leaves it pending until <see cref="Complete"/>.</summary>
public sealed class ListenerFailureService : IListenerFailureService
{
    public const string SourceName = "ZeroAlloc.Telemetry.Generated.Tests.ListenerFailure";

    private readonly TaskCompletionSource<int>? _pending;
    private readonly Task<int> _task;

    public ListenerFailureService(bool completed = true)
    {
        if (completed)
        {
            _task = Task.FromResult(7);
        }
        else
        {
            _pending = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
            _task = _pending.Task;
        }
    }

    public Task RunAsync() => _task;

    public ValueTask StepAsync(int id) => new(_task);

    public ValueTask<int> ReadAsync(CancellationToken ct) => new(_task);

    public Task<int> CountAsync() => _task;

    public void Complete() => _pending!.SetResult(7);
}
