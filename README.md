# ZeroAlloc.Telemetry

[![NuGet](https://img.shields.io/nuget/v/ZeroAlloc.Telemetry.svg)](https://www.nuget.org/packages/ZeroAlloc.Telemetry)
[![Build](https://github.com/ZeroAlloc-Net/ZeroAlloc.Telemetry/actions/workflows/ci.yml/badge.svg)](https://github.com/ZeroAlloc-Net/ZeroAlloc.Telemetry/actions/workflows/ci.yml)
[![codecov](https://codecov.io/gh/ZeroAlloc-Net/ZeroAlloc.Telemetry/graph/badge.svg)](https://codecov.io/gh/ZeroAlloc-Net/ZeroAlloc.Telemetry)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](https://github.com/ZeroAlloc-Net/ZeroAlloc.Telemetry/blob/main/LICENSE)
[![AOT](https://img.shields.io/badge/AOT--Compatible-passing-brightgreen)](https://learn.microsoft.com/dotnet/core/deploying/native-aot/)
[![GitHub Sponsors](https://img.shields.io/github/sponsors/MarcelRoozekrans?style=flat&logo=githubsponsors&color=ea4aaa&label=Sponsor)](https://github.com/sponsors/MarcelRoozekrans)

Put `[Instrument]` on an interface and get OpenTelemetry spans and metrics for every call, generated at compile time: no hand-written `ActivitySource` boilerplate, no reflection, and nothing allocated when nobody is listening.

## Why ZeroAlloc.Telemetry

- **0 B per call when nothing listens**: no listener on the source and no enabled instrument. Tests assert it for `Task`, `ValueTask`, `ValueTask<T>` and `Task<T>` methods, tagged metrics included.
- **A tracer that drops every span costs 48 B per call, and the proxy adds nothing to it.** Those 48 B are what `ActivitySource.StartActivity` allocates inside the BCL whenever a listener's sampler is consulted, even when it answers `None`. The proxy starts the span first and, when it is null and no instrument is enabled, returns the inner task as is. Tests assert it for `Task`, `ValueTask`, `ValueTask<T>`, `Task<T>` and the `out`/`ref` shape, on spans without `TagsAtStart`. With `TagsAtStart = true` the tags are built before the sampler answers, so a value-typed tag value, an `int` parameter for instance, is boxed on every call; that allocation is not part of the 48 B and no test pins it.
- **With a meter listener, a call whose inner task has already completed allocates nothing.** A pending inner task costs the async core's state machine, which the tests pin. The tested methods have no metric tags or string-valued ones; a value-typed metric tag, a `bool` or an `int`, is boxed each time the measurement is recorded, which the tests do not pin.
- **Works under NativeAOT and trimming.** Plain generated code over BCL `ActivitySource` and `Meter`, no reflection and no `params object[]`; CI publishes a NativeAOT app.
- **Mistakes surface at compile time.** A result member that is not numeric, or a metric attribute on an interface without `[Instrument]`, is a compiler diagnostic.

## Install

```bash
dotnet add package ZeroAlloc.Telemetry
```

No OpenTelemetry SDK dependency: add the exporters you want, OTLP, Prometheus or Console, in your application.

## Quick start

```csharp
using System.Diagnostics;
using ZeroAlloc.Telemetry;

using var listener = new ActivityListener
{
    ShouldListenTo = source => source.Name == "MyApp.Orders",
    Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
    ActivityStopped = activity => Console.WriteLine($"span {activity.DisplayName}: {activity.Duration.TotalMilliseconds:F1} ms"),
};
ActivitySource.AddActivityListener(listener);

IOrderService orders = new OrderServiceInstrumented(new OrderService()); // generated proxy
await orders.PlaceOrderAsync("book", CancellationToken.None);            // prints the order.place span

[Instrument("MyApp.Orders")]
public interface IOrderService
{
    [Trace("order.place")]
    [Count("orders.placed")]
    [Histogram("order.place_ms")]
    ValueTask<int> PlaceOrderAsync(string product, CancellationToken ct);
}

public sealed class OrderService : IOrderService
{
    public async ValueTask<int> PlaceOrderAsync(string product, CancellationToken ct)
    {
        await Task.Delay(10, ct);
        return 42;
    }
}
```

In an application, register the proxy in DI in place of the implementation, and subscribe with OpenTelemetry's `AddSource("MyApp.Orders")` and `AddMeter("MyApp.Orders")`. Your code keeps calling `IOrderService`.

## What you get

- **Spans** per method, with error status and `error.type` on exceptions, or on a failed `Result` you choose to treat as an error.
- **Counters and duration histograms** per method, recorded on success or on every call, optionally only when a result guard such as `IsSuccess` holds.
- **Metrics from the return value**, such as tokens consumed or a cost, recorded straight from a member of the result.
- **Tags** on spans and metrics from arguments, from the result, or as constants, built only when a listener needs them.
- **Consistent instrumentation**: every method gets the same span, counter and histogram pattern, with no Activity left undisposed and no metric forgotten.
- **Testable with BCL listeners**, no exporter needed: [Testing](https://github.com/ZeroAlloc-Net/ZeroAlloc.Telemetry/blob/main/docs/testing.md).
- Every attribute and option: [attribute reference](https://github.com/ZeroAlloc-Net/ZeroAlloc.Telemetry/blob/main/docs/attributes.md). Compile-time diagnostics: [the full list](https://github.com/ZeroAlloc-Net/ZeroAlloc.Telemetry/blob/main/docs/source-generator.md#diagnostics).

## Performance

Measured 2026-12-15 on an Intel Core i9-12900HK laptop, Windows 11, .NET 10.0.16, BenchmarkDotNet 0.15.8, three launches. Allocations are exact; speed is a same-run ratio, with the proxy as 1.00.

| Situation | Method | Time vs ZA proxy | Launch range | Allocated |
|---|---|---:|---:|---:|
| No listener | Hand-written wrapper, always `async` (naive) | 4.59× | 4.56–4.60 | 0 B |
| No listener | **ZA.Telemetry generated proxy** | **1.00** | | **0 B** |
| Tracer drops every span | Hand-written wrapper, always `async` (naive) | 2.82× | 2.69–3.05 | not measured |
| Tracer drops every span | **ZA.Telemetry generated proxy** | **1.00** | | **48 B** |

With a tracer whose sampler drops every span, the 48 B are `ActivitySource.StartActivity` itself, which allocates them whenever a listener is subscribed. The proxy adds nothing to it.

The naive wrapper always runs its `async` state machine, takes timestamps and calls instruments nobody listens to, so it is not the fair comparison: a hand-written wrapper with the same early return as the proxy is. With no listener that wrapper takes about a nanosecond, too short to give a ratio worth publishing, so it is not in the table; the proxy takes several times as long as it. Methodology and the commands to run: [docs/performance.md](https://github.com/ZeroAlloc-Net/ZeroAlloc.Telemetry/blob/main/docs/performance.md).

## Learn more

- Documentation: [telemetry.zeroalloc.net](https://telemetry.zeroalloc.net)
- [Getting started](https://github.com/ZeroAlloc-Net/ZeroAlloc.Telemetry/blob/main/docs/getting-started.md), [what the generator emits](https://github.com/ZeroAlloc-Net/ZeroAlloc.Telemetry/blob/main/docs/source-generator.md) and [AOT and trimming](https://github.com/ZeroAlloc-Net/ZeroAlloc.Telemetry/blob/main/docs/aot.md)
- [GenAI conventions](https://github.com/ZeroAlloc-Net/ZeroAlloc.Telemetry/blob/main/docs/genai-conventions.md): agent, tool, model and retrieval spans following the [product-line telemetry conventions](https://github.com/MarcelRoozekrans/product-line/blob/main/docs/telemetry.md)
- Related packages: [ZeroAlloc.Cache](https://github.com/ZeroAlloc-Net/ZeroAlloc.Cache) and [ZeroAlloc.Resilience](https://github.com/ZeroAlloc-Net/ZeroAlloc.Resilience), proxies generated the same way; [ZeroAlloc.Results](https://github.com/ZeroAlloc-Net/ZeroAlloc.Results) for `Result`-aware metrics
- Contributing: issues and pull requests are welcome on [GitHub](https://github.com/ZeroAlloc-Net/ZeroAlloc.Telemetry/issues)
- License: [MIT](https://github.com/ZeroAlloc-Net/ZeroAlloc.Telemetry/blob/main/LICENSE)
