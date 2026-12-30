namespace ZeroAlloc.Telemetry.Generated.Tests.GenAiExamples;

public sealed record ChatReply(string? ResponseModel, TokenCount[] Tokens, string? ErrorType = null)
{
    public bool IsFailure => ErrorType is not null;
}
