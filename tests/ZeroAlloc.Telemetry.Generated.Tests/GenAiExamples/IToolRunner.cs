using ZeroAlloc.Telemetry;

namespace ZeroAlloc.Telemetry.Generated.Tests.GenAiExamples;

[Instrument("MyApp.GenAi")]
public interface IToolRunner
{
    [Trace("execute_tool {call.Name}", TagsAtStart = true)]
    [TraceTagConstant("gen_ai.operation.name", "execute_tool")]
    ValueTask<string> RunAsync(
        [TraceTag("gen_ai.tool.name", "Name")]
        [TraceTag("gen_ai.tool.call.id", "CallId")] ToolCall call,
        CancellationToken ct);
}
