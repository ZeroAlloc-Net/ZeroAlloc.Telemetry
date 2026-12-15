using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Threading;
using System.Threading.Tasks;
using BenchmarkDotNet.Attributes;

namespace ZeroAlloc.Telemetry.Benchmarks;

// Compares ZA.Telemetry's generator-emitted instrumented proxy against
// hand-written ActivitySource / Meter wrapping — the alternative pattern
// developers reach for when they want trace spans + metrics without a
// source generator.
//
// Every row exercises the "no listeners attached" hot path. Two hand-written wrappers are
// compared. The baseline is the one an author who cares writes: it returns the inner call
// as is when nothing listens, the same early return the proxy has. The naive one always wraps
// the call in an async method with a span and timestamps, which is what the first draft of such
// a wrapper usually is; it is kept as a second row, since it is the cost of not remembering the
// early return. The ratio that matters is the proxy against the baseline.
//
// The benchmark methods return the ValueTask itself rather than awaiting it in an async Task
// method, whose state machine and Task allocate 72 B per call and would hide what the proxy adds.
[MemoryDiagnoser]
[SimpleJob]
public class HandWrittenComparisonBenchmark
{
    private static readonly ActivitySource s_handSource = new("ZeroAlloc.Telemetry.Benchmarks.HandWritten");
    private static readonly Meter s_handMeter = new("ZeroAlloc.Telemetry.Benchmarks.HandWritten");
    private static readonly Counter<long> s_handCreated = s_handMeter.CreateCounter<long>("orders.created");
    private static readonly Histogram<double> s_handDuration = s_handMeter.CreateHistogram<double>("order.create_ms");

    private IOrderService _direct = null!;
    private IOrderService _zaProxy = null!;
    private HandWrittenOrderService _handWritten = null!;
    private HandWrittenEarlyReturnOrderService _handWrittenEarlyReturn = null!;

    [GlobalSetup]
    public void Setup()
    {
        _direct = new OrderService();
        _zaProxy = new OrderServiceInstrumented(_direct);
        _handWritten = new HandWrittenOrderService(_direct);
        _handWrittenEarlyReturn = new HandWrittenEarlyReturnOrderService(_direct);
    }

    [Benchmark(Baseline = true, Description = "Hand-written with early return")]
    [BenchmarkCategory("NoListeners")]
    public ValueTask<int> HandWrittenEarlyReturn()
        => _handWrittenEarlyReturn.CreateAsync("cust-1", CancellationToken.None);

    [Benchmark(Description = "Direct call (no instrumentation)")]
    [BenchmarkCategory("NoListeners")]
    public ValueTask<int> Direct()
        => _direct.CreateAsync("cust-1", CancellationToken.None);

    [Benchmark(Description = "Hand-written ActivitySource + Counter, always async")]
    [BenchmarkCategory("NoListeners")]
    public ValueTask<int> HandWritten()
        => _handWritten.CreateAsync("cust-1", CancellationToken.None);

    [Benchmark(Description = "ZA.Telemetry generated proxy")]
    [BenchmarkCategory("NoListeners")]
    public ValueTask<int> Za_Proxy()
        => _zaProxy.CreateAsync("cust-1", CancellationToken.None);

    // The hand-written equivalent of what ZA.Telemetry's generator emits for the no-listener
    // path: nothing listens and no instrument is enabled, so the inner call is returned as is.
    // When something does listen, the recording goes through the same async method as the
    // naive wrapper below.
    public sealed class HandWrittenEarlyReturnOrderService : IOrderService
    {
        private readonly IOrderService _inner;
        private readonly HandWrittenOrderService _recorded;

        public HandWrittenEarlyReturnOrderService(IOrderService inner)
        {
            _inner = inner;
            _recorded = new HandWrittenOrderService(inner);
        }

        public ValueTask<int> CreateAsync(string customerId, CancellationToken ct)
        {
            if (!s_handSource.HasListeners() && !s_handCreated.Enabled && !s_handDuration.Enabled)
                return _inner.CreateAsync(customerId, ct);

            return _recorded.CreateAsync(customerId, ct);
        }
    }

    // The naive hand-written wrapper: start an Activity, increment a counter, record a
    // histogram, dispose, all in an async method, whether or not anything listens.
    public sealed class HandWrittenOrderService : IOrderService
    {
        private readonly IOrderService _inner;
        public HandWrittenOrderService(IOrderService inner) => _inner = inner;

        public async ValueTask<int> CreateAsync(string customerId, CancellationToken ct)
        {
            using var activity = s_handSource.StartActivity("order.create");
            var start = Stopwatch.GetTimestamp();
            try
            {
                var result = await _inner.CreateAsync(customerId, ct).ConfigureAwait(false);
                s_handCreated.Add(1);
                return result;
            }
            finally
            {
                var elapsedMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                s_handDuration.Record(elapsedMs);
            }
        }
    }
}
