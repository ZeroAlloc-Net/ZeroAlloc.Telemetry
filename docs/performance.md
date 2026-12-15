---
id: performance
title: Performance
slug: /docs/performance
description: Allocation and latency profile of the generated instrumentation proxy.
sidebar_position: 7
---

# Performance

The value proposition of ZeroAlloc.Telemetry is instrumentation that is cheap enough to leave enabled in production even when nobody is listening. The common case for a trace-heavy service is that a sampler drops most spans — in that world, the per-call cost of *not* observing a span is what drives the aggregate overhead. This page covers the design decisions that keep that path cheap, the benchmark that validates the claim, and exactly what the tests gate.

**What is gated, in bytes per call.** Every figure is an exact `AllocationGate` budget on the generated proxy, with an inner call that returns a task that is still pending, unless noted:

| Situation | Allocated per call | Gate |
|---|---:|---|
| No listener on the source, no instrument enabled | 0 B | `NoListenerAllocationTests`, `MetricTagAllocationTests`, `PerElementMetricsTests`, `GenAiMetricsTests` |
| A tracer whose sampler returns `None` for every span, no instrument enabled | 48 B | `SampledOutAllocationTests` |
| A meter listener, no tracer, inner task already completed | 0 B | `MeteredAllocationTests`, `MetricTagAllocationTests` |
| A meter listener, no tracer, inner task pending | 112 B for `Task<T>`, 128 B for `ValueTask<T>` | `MeteredAllocationTests` |

The 48 B of a sampled-out call are not the proxy's: they are what `ActivitySource.StartActivity` allocates in the BCL whenever a listener is subscribed, measured on .NET 10 and 11 with no proxy involved, even when the sampler answers `None`. Nothing in the proxy can avoid them, because only the sampler can say a span is dropped. A span a sampler records allocates its `Activity` and tags, and no gate promises otherwise.

## Why most instrumentation libraries allocate

Typical OpenTelemetry adoption patterns route every call through a reflection- or DynamicProxy-based interceptor:

```csharp
// Reflection-based wrapper — allocates a MethodInfo lookup, ParameterInfo[],
// and a tags dictionary per call.
public T Call<T>(string operationName, object[] args, Func<T> body) { ... }
```

Three allocation sources stack up:

- **Tag dictionaries**: every call builds a `Dictionary<string, object?>` to attach request attributes, even when no `ActivityListener` is subscribed
- **`params object[]`**: tag values are boxed as `object` into an array created per call
- **Closure captures**: the `Func<T>` body captures state in a compiler-generated closure

Under load each of these lights up the GC. The instrumented path can cost more than the work being instrumented.

## How ZeroAlloc.Telemetry eliminates it

The generator emits a fully concrete proxy class per `[Instrument]`-annotated interface. Key decisions:

**1. Pre-resolved `static readonly ActivitySource` and `Meter`**

```csharp
internal sealed class OrderServiceInstrumented : IOrderService
{
    private static readonly ActivitySource _source = new("MyApp.Orders");
    private static readonly Counter<long> _created  = _meter.CreateCounter<long>("orders.created");
    private static readonly Histogram<double> _durationMs = _meter.CreateHistogram<double>("order.create_ms");
    // ...
}
```

One allocation per type at startup. Zero per call.

**2. Cheap early-return when no listeners**

`ActivitySource.StartActivity(name)` returns `null` when no listener is subscribed — the emitted code guards on this and skips all tag-attachment work:

```csharp
var activity = _source.StartActivity("order.create");
try
{
    return await _inner.CreateOrderAsync(request, ct).ConfigureAwait(false);
}
finally
{
    activity?.Dispose();
}
```

For a method returning `Task`, `ValueTask` or another awaitable, the proxy goes one step further. Its public method is not `async`. It starts the span first, because only the sampler can say a span is dropped, and when the span is null and none of the method's instruments is enabled it returns the inner task as is, so no state machine is allocated even when the inner call completes asynchronously. That holds with no listener at all and with a tracer whose sampler drops every span. When something would record the call, the public method calls the inner method itself: an inner task that has already completed successfully is recorded and returned as it is, with no state machine and no new task; a pending one goes to an `async` core. An exception the inner method throws before returning its task still reaches the caller inside the returned task, so failures look the same with telemetry on or off; only that exception path allocates:

```csharp
public ValueTask<OrderId> CreateOrderAsync(CreateOrderCommand cmd, CancellationToken ct)
{
    var _activity = _activitySource.StartActivity("order.create");

    if (_activity is null && !_orders_created.Enabled)
    {
        try
        {
            return _inner.CreateOrderAsync(cmd, ct);
        }
        catch (Exception _ex)
        {
            return _fault_CreateOrderAsync_0(_ex);
        }
    }

    // ... calls the inner method, then hands the awaitable to _done_ or _core_
}
```

Counter/histogram increments go through `Counter<long>.Add(...)` and `Histogram<double>.Record(...)` — these are `Interlocked`-backed on a single field, no per-call allocation.

**3. No `params object[]`**

Tags, when present, go into a `TagList` struct on the stack, never a `params` array or a dictionary, and the generator knows the tag names at compile time. A tag value is an `object?`, so a value-type tag value boxes; strings do not. That happens only when someone is listening: the tag list is built inside the check of the instrument's `Enabled` or the span's existence, so the unsampled path allocates nothing. See [what tags cost](attributes.md#what-tags-cost) for spans and [`[MetricTagFromResult]`](attributes.md#metrictagfromresult) for metrics.

## Head-to-head vs hand-written ActivitySource

<!-- BENCH:START -->
_Last refreshed: 2026-10-21. The rows below were measured against the naive wrapper only; see "Benchmarks to re-run" below._

The realistic alternative to ZA.Telemetry's generator is hand-written `ActivitySource` + `Meter` wrapping. There are two ways to write it. The naive one wraps every instrumented method in an `async` method with `using var activity = source.StartActivity(...); counter.Add(1); histogram.Record(...)`. The careful one returns the inner call as is when nothing listens, which is what the proxy does. `HandWrittenComparisonBenchmark` has both, with the careful one as its baseline, and `SampledOutBenchmark` repeats the comparison with a tracer subscribed whose sampler drops every span. The table below is the earlier run, which had only the naive wrapper.

.NET 10.0.13, BenchmarkDotNet v0.15.8, Windows 11 on an otherwise idle i9-12900HK; out of process, three launches, pinned to two performance cores. The benchmark methods return the service's `ValueTask<int>` directly, so the rows show only what each wrapper adds.

> Allocations are exact. Speed is shown as same-run ratios; absolute timings are not published.

| Method | Time vs ZA proxy | Launch range | Allocated |
|---|---:|---:|---:|
| Hand-written `ActivitySource` + `Counter` + `Histogram`, always `async` (naive) | 7.51× | 7.47–7.59 | 0 B |
| **ZA.Telemetry generated proxy** | **1.00** | | **0 B** |

Neither wrapper allocates in the no-listeners path. Against the uninstrumented direct call, which takes well under a nanosecond, the proxy took 8.1 times as long and the naive wrapper 61 times. That gap is the cost of the naive wrapper not returning early: it runs its `async` state machine, takes two `Stopwatch` timestamps, and calls `Counter.Add` and `Histogram.Record` on instruments nobody is listening to. A wrapper with the same early return closes it, so the naive ratio says what forgetting the early return costs, not what the proxy saves over careful hand-written code.

**The takeaway**: ZA.Telemetry's value isn't faster instrumentation than careful hand-writing — it's eliminating the boilerplate so every instrumented method gets the same early return + try/finally + counter + histogram pattern, with zero risk of forgetting to dispose an Activity, skip a metric or skip the early return.

### Benchmarks to re-run

The classes and rows changed after the table above was measured, so its ratios are not refreshed. Run on a quiet machine, three launches:

```bash
dotnet run -c Release --project benchmarks/ZeroAlloc.Telemetry.Benchmarks -- --filter '*HandWrittenComparisonBenchmark*' --launchCount 3
dotnet run -c Release --project benchmarks/ZeroAlloc.Telemetry.Benchmarks -- --filter '*SampledOutBenchmark*' --launchCount 3
```
<!-- BENCH:END -->

## Self-benchmark

The [benchmarks/ZeroAlloc.Telemetry.Benchmarks](https://github.com/ZeroAlloc-Net/ZeroAlloc.Telemetry/tree/main/benchmarks/ZeroAlloc.Telemetry.Benchmarks) project also contains `InstrumentedProxyBenchmark`. It compares:

- **Baseline**: direct call on the underlying `IOrderService` implementation
- **Proxy (no listeners)**: the generator-emitted `OrderServiceInstrumented` with no `ActivityListener` subscribed — the production-common path when tracing is sampled away

The claim to verify: the proxy path allocates `0 B/op` when no listener is attached, matching the baseline byte-for-byte. (`SampledOutBenchmark` shows the sampled-out case, where the proxy allocates the 48 B of `StartActivity`.) The latency delta measures the `StartActivity` call and the `Enabled` checks the proxy makes before handing the call to the inner service.

Measured in the same run as the comparison above:

| Benchmark | Ratio | Allocated |
|---|---:|---:|
| direct | 1.00 | 0 B |
| proxy (no listeners) | 7.07 | 0 B |

### Run the benchmark

```bash
dotnet run --project benchmarks/ZeroAlloc.Telemetry.Benchmarks -c Release -- --filter "*" --launchCount 3
```

Results are written to `benchmarks/ZeroAlloc.Telemetry.Benchmarks/BenchmarkDotNet.Artifacts/results/`.

### What to watch

- **Allocated column**: both rows must read `0 B`. A regression here points at a new tag-capture path that escaped into a boxed value or dictionary.
- **Ratio column**: the proxy should stay a small constant overhead over the baseline. Because the direct call takes well under a nanosecond, the ratio is large and moves with the machine; compare it within one session.

## When listeners ARE subscribed

Once a sampler selects a span and an `ActivityListener.Sample` returns `AllData`, the Activity object is allocated by the BCL. That allocation is intrinsic to Activity itself — ZeroAlloc.Telemetry doesn't claim to eliminate it. The **unsampled** path, which dominates the aggregate workload in production, allocates only what the BCL's `StartActivity` allocates when it asks the sampler (48 B per call): the proxy adds nothing to it. With no listener on the source at all, the call allocates 0 B.

## Aggregate impact

For a service handling 10,000 req/s with instrumentation on every request, a reflection-based wrapper at ~1 KB/call allocates roughly 10 MB/s. At default GC settings this forces a Gen0 collection every ~250 ms. ZeroAlloc.Telemetry's proxy path takes this to 0 B/s with no listener, and to the 48 B per call of `StartActivity` (about 0.5 MB/s at that rate) with a tracer that samples every span out — collections are driven by the actual application workload, not the tracing overhead.
