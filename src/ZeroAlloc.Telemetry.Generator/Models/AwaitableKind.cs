namespace ZeroAlloc.Telemetry.Generator.Models;

/// <summary>
/// The awaitable a method returns, when the proxy has to know more than that it is awaited. The four
/// BCL types can be asked whether they completed successfully and read without an <c>await</c>; a
/// custom task-like type cannot, so it always goes through the async core.
/// </summary>
internal enum AwaitableKind
{
    /// <summary>Not awaited, or a task-like type of the consumer's own.</summary>
    Other,
    Task,
    TaskOfT,
    ValueTask,
    ValueTaskOfT,
}
