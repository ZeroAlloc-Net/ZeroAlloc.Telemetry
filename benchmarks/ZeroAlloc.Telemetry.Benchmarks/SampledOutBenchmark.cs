using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Threading;
using System.Threading.Tasks;
using BenchmarkDotNet.Attributes;

namespace ZeroAlloc.Telemetry.Benchmarks;

// A tracer is subscribed but its sampler drops every span, as OpenTelemetry does at a low
// sampling ratio, and no meter listener is attached. This is the case the HasListeners check
// used to miss: the source has a listener, yet nothing is recorded.
//
// The baseline is a hand-written wrapper that starts the span first and returns the inner call
// as is when the span is null and no instrument is enabled, the same shape the proxy has. The
// naive wrapper is kept as a second row. All three sources use the listener below, which is removed in
// the cleanup so it cannot reach another benchmark class run in the same process.
[MemoryDiagnoser]
[SimpleJob]
public class SampledOutBenchmark
{
    private static readonly ActivitySource s_handSource = new("ZeroAlloc.Telemetry.Benchmarks.SampledOut");
    private static readonly Meter s_handMeter = new("ZeroAlloc.Telemetry.Benchmarks.SampledOut");
    private static readonly Counter<long> s_handCreated = s_handMeter.CreateCounter<long>("orders.created");
    private static readonly Histogram<double> s_handDuration = s_handMeter.CreateHistogram<double>("order.create_ms");

    private ActivityListener _listener = null!;
    private IOrderService _direct = null!;
    private IOrderService _zaProxy = null!;
    private HandWrittenStartFirstOrderService _handWrittenStartFirst = null!;
    private HandWrittenComparisonBenchmark.HandWrittenOrderService _handWrittenNaive = null!;

    [GlobalSetup]
    public void Setup()
    {
        _listener = new ActivityListener
        {
            // The proxy's source, the hand-written baseline's, and the naive wrapper's: every row
            // consults the sampler, so none measures the no-listener case.
            ShouldListenTo = static s => s.Name is "ZeroAlloc.Telemetry.Benchmarks"
                or "ZeroAlloc.Telemetry.Benchmarks.SampledOut"
                or "ZeroAlloc.Telemetry.Benchmarks.HandWritten",
            Sample = static (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.None,
        };
        ActivitySource.AddActivityListener(_listener);

        _direct = new OrderService();
        _zaProxy = new OrderServiceInstrumented(_direct);
        _handWrittenStartFirst = new HandWrittenStartFirstOrderService(_direct);
        _handWrittenNaive = new HandWrittenComparisonBenchmark.HandWrittenOrderService(_direct);
    }

    [GlobalCleanup]
    public void Cleanup() => _listener.Dispose();

    [Benchmark(Baseline = true, Description = "Hand-written, span first, early return")]
    public ValueTask<int> HandWrittenStartFirst()
        => _handWrittenStartFirst.CreateAsync("cust-1", CancellationToken.None);

    [Benchmark(Description = "Direct call (no instrumentation)")]
    public ValueTask<int> Direct()
        => _direct.CreateAsync("cust-1", CancellationToken.None);

    [Benchmark(Description = "Hand-written ActivitySource + Counter, always async")]
    public ValueTask<int> HandWrittenNaive()
        => _handWrittenNaive.CreateAsync("cust-1", CancellationToken.None);

    [Benchmark(Description = "ZA.Telemetry generated proxy")]
    public ValueTask<int> Za_Proxy()
        => _zaProxy.CreateAsync("cust-1", CancellationToken.None);

    public sealed class HandWrittenStartFirstOrderService : IOrderService
    {
        private readonly IOrderService _inner;

        public HandWrittenStartFirstOrderService(IOrderService inner) => _inner = inner;

        public ValueTask<int> CreateAsync(string customerId, CancellationToken ct)
        {
            var activity = s_handSource.StartActivity("order.create");
            if (activity is null && !s_handCreated.Enabled && !s_handDuration.Enabled)
                return _inner.CreateAsync(customerId, ct);

            return RecordedAsync(activity, customerId, ct);
        }

        private async ValueTask<int> RecordedAsync(Activity? activity, string customerId, CancellationToken ct)
        {
            using var span = activity;
            var start = Stopwatch.GetTimestamp();
            try
            {
                var result = await _inner.CreateAsync(customerId, ct).ConfigureAwait(false);
                s_handCreated.Add(1);
                return result;
            }
            finally
            {
                s_handDuration.Record(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
            }
        }
    }
}
