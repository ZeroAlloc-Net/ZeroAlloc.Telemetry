namespace ZeroAlloc.Telemetry.Generated.Tests;

/// <summary>An inner service whose async method returns one task, built once, that has completed.</summary>
public sealed class CompletedModelService : IModelService
{
    private readonly Task<ModelReply> _reply = Task.FromResult(new ModelReply { Model = "gpt-9-2026-09", Tokens = 12, Shard = 3 });

    public ModelResult Complete(string prompt) => throw new NotSupportedException();

    public Task<ModelReply> PingAsync(CancellationToken ct) => _reply;
}
