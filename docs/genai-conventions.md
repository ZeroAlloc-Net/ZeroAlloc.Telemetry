---
id: genai-conventions
title: GenAI Conventions
slug: /docs/genai-conventions
description: Emit the product line's GenAI spans and metrics, based on the OpenTelemetry GenAI semantic conventions, with ZeroAlloc.Telemetry.
sidebar_position: 8
---

# GenAI Conventions

The [product-line telemetry conventions](https://github.com/MarcelRoozekrans/product-line/blob/main/docs/telemetry.md) record agent activity with the OpenTelemetry GenAI names, as published in semantic conventions v1.41.0. This page has one interface for each of their span types. Wrap your implementation in the generated proxy, such as `new AgentInstrumented(agent)`, and subscribe to the source and the meter, both named `MyApp.GenAi` here.

| Span | Name | `gen_ai.operation.name` | Example |
|---|---|---|---|
| Agent run | `invoke_agent {agent name}` | `invoke_agent` | [Agent run](#agent-run) |
| Tool call | `execute_tool {tool name}` | `execute_tool` | [Tool call](#tool-call) |
| Chat call | `chat {model}` | `chat` | [Model calls](#model-calls) |
| Embeddings call | `embeddings {model}` | `embeddings` | [Model calls](#model-calls) |
| Retrieval | `retrieval {data source id}` | `retrieval` | [Retrieval](#retrieval) |

Three things hold for every example:

- The `{parameter}` tokens in a `[Trace]` name become the span's `DisplayName` once the span is sampled. See [Naming the span from its parameters](attributes.md#naming-the-span-from-its-parameters).
- `TagsAtStart = true` passes the constant and argument tags to `StartActivity`, so a sampler sees them.
- Prompts, responses, tool arguments and queries have no tag attribute, so they are not recorded. Keep it that way unless your application opts in to recording content.

A streaming method, one that returns `IAsyncEnumerable<T>`, is not covered by these examples: the proxy ends its span and records its duration when the method returns the stream, not when the stream ends.

## Agent run

A failed run that returns instead of throwing is marked by `ErrorWhen`, and `ErrorType` supplies `error.type`. It is null on success, and a null value adds no tag. An exception sets `error.type` by itself, except when the [caller cancelled the call](attributes.md#a-cancelled-call-is-not-an-error).

```csharp
public sealed record AgentInfo(string Name);

public sealed record AgentReply(string Text, string? ErrorType = null)
{
    public bool IsFailure => ErrorType is not null;
}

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
```

## Tool call

`gen_ai.tool.call.id` is left off when the CLI or model gives no id.

```csharp
public sealed record ToolCall(string Name, string? CallId, string Arguments);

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
```

## Model calls

A model call is named after its operation. Both methods record `gen_ai.client.operation.duration` with `Unit = "s"`, so the histogram holds seconds. The two share one instrument, so the bucket boundaries are declared once.

`ChatAsync` also records `gen_ai.client.token.usage`, one measurement for each element of `Tokens`, with `gen_ai.token.type` read from the element. Return the counts as such a collection: a constant tag applies to a whole metric, so two separate `[HistogramFromResult]` members could not be told apart as `input` and `output`.

```csharp
public sealed record ChatRequest(string Model, string Prompt);

public sealed record TokenCount(string Type, long Count);

public sealed record ChatReply(string? ResponseModel, TokenCount[] Tokens, string? ErrorType = null)
{
    public bool IsFailure => ErrorType is not null;
}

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
```

## Retrieval

```csharp
[Instrument("MyApp.GenAi")]
public interface IRetriever
{
    [Trace("retrieval {dataSourceId}", Kind = ActivityKind.Client, TagsAtStart = true)]
    [TraceTagConstant("gen_ai.operation.name", "retrieval")]
    ValueTask<string[]> SearchAsync(
        [TraceTag("gen_ai.data_source.id")] string dataSourceId,
        string query,
        CancellationToken ct);
}
```
