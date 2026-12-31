using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace Trysac.DotnetGenaiTelemetry;

/// <summary>Internal static instrumentation: one ActivitySource, one Meter and four histograms.</summary>
internal static class GenAiInstruments
{
    /// <summary>The ActivitySource used for all traces.</summary>
    public static readonly ActivitySource ActivitySource = new(GenAiConventions.SourceName, GenAiConventions.Version);

    /// <summary>The Meter used for all metrics.</summary>
    public static readonly Meter Meter = new(GenAiConventions.SourceName, GenAiConventions.Version);

    /// <summary>Histogram for call duration in seconds.</summary>
    public static readonly Histogram<double> CallDurationHistogram = Meter.CreateHistogram<double>(GenAiConventions.MetricCallDuration, "s");

    /// <summary>Histogram for time to first token in seconds.</summary>
    public static readonly Histogram<double> TtftHistogram = Meter.CreateHistogram<double>(GenAiConventions.MetricTtft, "s");

    /// <summary>Histogram for input tokens.</summary>
    public static readonly Histogram<long> InputTokensHistogram = Meter.CreateHistogram<long>(GenAiConventions.MetricInputTokens, "token");

    /// <summary>Histogram for output tokens.</summary>
    public static readonly Histogram<long> OutputTokensHistogram = Meter.CreateHistogram<long>(GenAiConventions.MetricOutputTokens, "token");
}
