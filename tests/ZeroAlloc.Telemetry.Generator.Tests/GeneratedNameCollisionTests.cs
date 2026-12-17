using Microsoft.CodeAnalysis;

namespace ZeroAlloc.Telemetry.Generator.Tests;

/// <summary>
/// The locals, parameters and methods the proxy generates for an awaitable method must not clash
/// with the names the interface gives its parameters, nor with the field of a metric. An interface
/// that compiled before a generated name was introduced has to keep compiling.
/// </summary>
public class GeneratedNameCollisionTests
{
    // Parameters named like the generated locals, on every awaitable shape that has a completed
    // path, a core, or both. The split call takes an out parameter.
    private const string ParameterSource = """
        using ZeroAlloc.Telemetry;
        using System.Threading;
        using System.Threading.Tasks;

        [Instrument("MyApp.Names")]
        public interface INames
        {
            [Count("calls")]
            Task<int> CountAsync(int _pending, int _span, int _oce, int _caller, int _dispose, CancellationToken ct);

            [Trace("names.traced")]
            [Histogram("names.duration")]
            ValueTask<int> TracedAsync(int _pending, int _span, int _oce, int _caller, int _dispose, CancellationToken ct);

            [Trace("names.tagged", TagsAtStart = true)]
            ValueTask TaggedAsync([TraceTag("pending")] int _pending, int _span, int _oce, int _caller, int _dispose, CancellationToken ct);

            [Trace("names.split")]
            [Count("split.calls")]
            Task SplitAsync(int _pending, int _span, int _oce, int _caller, int _dispose, out int shard);
        }
        """;

    // Parameters named like the locals every method had before the awaitable path: the span, the
    // timestamp, the catch variable, the result and its copy, the start tags and their locals.
    // The result is a class so that its member reads go through the copy.
    private const string OlderNamesSource = """
        using ZeroAlloc.Telemetry;
        using System.Threading;
        using System.Threading.Tasks;

        public sealed class Reply { public string? Model { get; set; } public int Tokens { get; set; } }

        [Instrument("MyApp.Older")]
        public interface IOlder
        {
            [Trace("older.traced")]
            [TraceTagFromResult("model", "Model")]
            [Histogram("older.duration")]
            [MetricTagFromResult("model", "Model")]
            Task<Reply?> TracedAsync(
                string _activity, long _sw, int _ex, int _result, int _tagged, string _startTags,
                [TraceTag("t", "Length")] string _tag_x, int _read0, int _each0, int _metricTags0, int _startTag0,
                CancellationToken ct);

            [Trace("older.tagged", TagsAtStart = true)]
            [Histogram("older.tagged.duration")]
            ValueTask<Reply?> TaggedAsync(
                [TraceTag("a")] string _activity, [TraceTag("b")] long _sw, int _ex, int _result, int _startTags,
                [TraceTag("c")] int _startTag0, CancellationToken ct);

            [Trace("older.sync")]
            [Histogram("older.sync.duration")]
            Reply? Sync(string _activity, long _sw, int _ex, int _result, int _tagged);

            [Trace("older.split")]
            [Histogram("older.split.duration")]
            Task SplitAsync(string _activity, long _sw, int _ex, int _result, out int shard);
        }
        """;

    // Parameters named like the proxy's fields: the wrapped instance, the meter, the activity
    // source, a metric's field and a resolved span name field. Ran as ShadowedFieldTests in
    // ZeroAlloc.Telemetry.Generated.Tests, which also checks what the proxy does.
    private const string FieldSource = """
        using ZeroAlloc.Telemetry;
        using System.Threading;
        using System.Threading.Tasks;

        [Instrument("MyApp.Fields")]
        public interface IFieldNames
        {
            [Trace("fields.run")]
            [Histogram("shadow")]
            Task<int> RunAsync(string _inner, int _meter, long _activitySource, int _shadow, CancellationToken ct);

            [Trace("{type}.named")]
            [Count("shadow.count")]
            ValueTask<int> NamedAsync(int _spanName_NamedAsync_1, int _shadow_count);

            [Trace("fields.sync")]
            [Count("shadow.sync")]
            int Sync(string _inner, long _activitySource, int _shadow_sync);

            [Trace("fields.split")]
            [Count("shadow.split")]
            Task SplitAsync(string _inner, int _shadow_split, out int shard);
        }
        """;

    // Metric names whose fields would be named like a generated local or method. The first method
    // of the interface is RunAsync, so its completed path is _done_RunAsync_0.
    private const string MetricSource = """
        using ZeroAlloc.Telemetry;
        using System.Threading;
        using System.Threading.Tasks;

        [Instrument("MyApp.Metrics")]
        public interface IMetrics
        {
            [Count("done.RunAsync.0")]
            [Histogram("pending")]
            Task RunAsync(CancellationToken ct);

            [Trace("metrics.span")]
            [Count("span")]
            ValueTask<int> SpanAsync(CancellationToken ct);

            [Trace("metrics.oce")]
            [Count("oce")]
            ValueTask<int> OceAsync(CancellationToken ct);

            [Trace("metrics.caller")]
            [Count("caller")]
            ValueTask<int> CallerAsync(CancellationToken ct);

            [Trace("metrics.dispose")]
            [Count("dispose")]
            ValueTask<int> DisposeAsync(CancellationToken ct);
        }
        """;

    [Fact]
    public void ParametersNamedLikeGeneratedLocals_Compile()
        => AssertCompiles(ParameterSource);

    [Fact]
    public void ParametersNamedLikeOlderGeneratedLocals_Compile()
        => AssertCompiles(OlderNamesSource);

    [Fact]
    public void ParametersNamedLikeProxyFields_Compile()
        => AssertCompiles(FieldSource);

    [Fact]
    public void MetricNamesThatSanitizeToGeneratedNames_Compile()
        => AssertCompiles(MetricSource);

    private static void AssertCompiles(string source)
    {
        var (generatorDiagnostics, output) = GeneratorCompilation.Run(source);

        var problems = generatorDiagnostics
            .Where(static d => d.Severity >= DiagnosticSeverity.Warning)
            .Concat(output.Where(static d => d.Severity >= DiagnosticSeverity.Error))
            .Select(static d => d.ToString())
            .ToArray();

        Assert.True(
            problems.Length == 0,
            "Generated code did not compile:" + Environment.NewLine + string.Join(Environment.NewLine, problems));
    }
}
