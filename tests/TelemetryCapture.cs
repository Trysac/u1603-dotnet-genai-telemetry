using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace Trysac.DotnetGenaiTelemetry.Tests;

/// <summary>In-memory ActivityListener and MeterListener for capturing telemetry during tests.</summary>
public sealed class TelemetryCapture : IDisposable
{
    private readonly List<Activity> _activities = new();
    private readonly List<(string Instrument, object Value, KeyValuePair<string, object?>[] Tags)> _measurements = new();
    private readonly ActivityListener _activityListener;
    private readonly MeterListener _meterListener;

    public TelemetryCapture()
    {
        _activityListener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == GenAiConventions.SourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> options) => ActivitySamplingResult.AllData,
            ActivityStarted = activity => _activities.Add(activity),
            ActivityStopped = activity => { }
        };
        ActivitySource.AddActivityListener(_activityListener);

        _meterListener = new MeterListener();
        _meterListener.InstrumentPublished = (instrument, listener) =>
        {
            if (instrument.Meter.Name == GenAiConventions.SourceName)
            {
                listener.EnableMeasurementEvents(instrument);
            }
        };
        _meterListener.SetMeasurementEventCallback<double>((instrument, measurement, tags, state) =>
        {
            _measurements.Add((instrument.Name, measurement, tags.ToArray()));
        });
        _meterListener.SetMeasurementEventCallback<long>((instrument, measurement, tags, state) =>
        {
            _measurements.Add((instrument.Name, measurement, tags.ToArray()));
        });
        _meterListener.Start();
    }

    public IReadOnlyList<Activity> Activities => _activities;

    public IReadOnlyList<(string Instrument, object Value, KeyValuePair<string, object?>[] Tags)> Measurements => _measurements;

    public Activity? LastActivity => _activities.LastOrDefault();

    public void Dispose()
    {
        _activityListener.Dispose();
        _meterListener.Dispose();
    }
}
