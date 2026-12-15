using System.Diagnostics.Metrics;

namespace ZeroAlloc.Telemetry.Generated.Tests;

/// <summary>
/// Enables every instrument of one meter and discards the measurements, so a gate sees what the
/// proxy allocates and not what a recording listener does with the values.
/// </summary>
public sealed class EnabledMeterListener : IDisposable
{
    private readonly MeterListener _listener = new();

    public EnabledMeterListener(string meterName)
    {
        _listener.InstrumentPublished = (instrument, listener) =>
        {
            if (string.Equals(instrument.Meter.Name, meterName, StringComparison.Ordinal))
                listener.EnableMeasurementEvents(instrument);
        };
        _listener.SetMeasurementEventCallback<long>(static (_, _, _, _) => { });
        _listener.SetMeasurementEventCallback<double>(static (_, _, _, _) => { });
        _listener.Start();
    }

    public void Dispose() => _listener.Dispose();
}
