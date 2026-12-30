using System.Diagnostics;
using ZeroAlloc.Telemetry;

namespace ZeroAlloc.Telemetry.Generated.Tests.GenAiExamples;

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
