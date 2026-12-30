using System.Diagnostics;
using ZeroAlloc.Telemetry;

namespace ZeroAlloc.Telemetry.Generated.Tests.GenAiExamples;

[Instrument("MyApp.GenAi")]
public interface IModelClient
{
    [Trace("chat {request.Model}", Kind = ActivityKind.Client, TagsAtStart = true, ErrorWhen = "IsFailure")]
    [TraceTagConstant("gen_ai.operation.name", "chat")]
    [TraceTagConstant("gen_ai.provider.name", "openai")]
    [TraceTagFromResult("gen_ai.response.model", "ResponseModel")]
    [TraceTagFromResult("error.type", "ErrorType")]
    [Histogram("gen_ai.client.operation.duration", Unit = "s",
        Buckets = new[] { 0.01, 0.02, 0.04, 0.08, 0.16, 0.32, 0.64, 1.28, 2.56, 5.12, 10.24, 20.48, 40.96, 81.92 })]
    [HistogramFromResult("gen_ai.client.token.usage", "Tokens", Each = true, ElementMember = "Count", Unit = "{token}",
        Buckets = new double[] { 1, 4, 16, 64, 256, 1024, 4096, 16384, 65536, 262144, 1048576, 4194304, 16777216, 67108864 })]
    [MetricTagConstant("gen_ai.operation.name", "chat")]
    [MetricTagConstant("gen_ai.provider.name", "openai")]
    [MetricTagFromResult("gen_ai.response.model", "ResponseModel")]
    [MetricTagFromResult("error.type", "ErrorType", Metric = "gen_ai.client.operation.duration")]
    [MetricTagFromResult("gen_ai.token.type", "Type", FromElement = true, Metric = "gen_ai.client.token.usage")]
    ValueTask<ChatReply> ChatAsync(
        [TraceTag("gen_ai.request.model", "Model")]
        [MetricTag("gen_ai.request.model", "Model")] ChatRequest request,
        CancellationToken ct);

    [Trace("embeddings {model}", Kind = ActivityKind.Client, TagsAtStart = true)]
    [TraceTagConstant("gen_ai.operation.name", "embeddings")]
    [TraceTagConstant("gen_ai.provider.name", "openai")]
    [Histogram("gen_ai.client.operation.duration", Unit = "s")]
    [MetricTagConstant("gen_ai.operation.name", "embeddings")]
    [MetricTagConstant("gen_ai.provider.name", "openai")]
    ValueTask<float[]> EmbedAsync(
        [TraceTag("gen_ai.request.model")]
        [MetricTag("gen_ai.request.model")] string model,
        string text,
        CancellationToken ct);
}
