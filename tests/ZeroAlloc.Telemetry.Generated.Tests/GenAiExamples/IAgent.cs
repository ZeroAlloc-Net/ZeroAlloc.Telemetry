using ZeroAlloc.Telemetry;

namespace ZeroAlloc.Telemetry.Generated.Tests.GenAiExamples;

[Instrument("MyApp.GenAi")]
public interface IAgent
{
    [Trace("invoke_agent {agent.Name}", TagsAtStart = true, ErrorWhen = "IsFailure")]
    [TraceTagConstant("gen_ai.operation.name", "invoke_agent")]
    [TraceTagFromResult("error.type", "ErrorType")]
    ValueTask<AgentReply> InvokeAsync(
        [TraceTag("gen_ai.agent.name", "Name")] AgentInfo agent,
        string prompt,
        CancellationToken ct);
}
