namespace ZeroAlloc.Telemetry.Generated.Tests.GenAiExamples;

public sealed record AgentReply(string Text, string? ErrorType = null)
{
    public bool IsFailure => ErrorType is not null;
}
