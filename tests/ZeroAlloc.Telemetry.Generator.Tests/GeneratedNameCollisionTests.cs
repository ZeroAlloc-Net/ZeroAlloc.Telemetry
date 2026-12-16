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
