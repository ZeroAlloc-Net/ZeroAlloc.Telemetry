namespace ZeroAlloc.Telemetry.Generated.Tests;

/// <summary>Returns one task, built up front: still pending, or already completed.</summary>
public sealed class MeteredService : IMeteredService
{
    public const string SourceName = "ZeroAlloc.Telemetry.Generated.Tests.Metered";

    private readonly TaskCompletionSource<int>? _pending;
    private readonly Task<int> _task;

    /// <param name="completed">Whether the returned task is already completed, with a value that no cache holds.</param>
    public MeteredService(bool completed = false)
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

    public Task<int> FetchAsync(int id) => _task;

    public Task RunAsync(int id) => _task;

    public ValueTask StepAsync(int id) => new(_task);

    public ValueTask<int> ReadAsync(int id) => new(_task);

    public void Complete(int value) => _pending!.SetResult(value);
}
