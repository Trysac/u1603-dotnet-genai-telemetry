using Xunit;

namespace Trysac.DotnetGenaiTelemetry.Tests;

/// <summary>Serializes the telemetry tests so global ActivityListener and MeterListener state never overlaps.</summary>
[CollectionDefinition("telemetry", DisableParallelization = true)]
public sealed class TelemetryTestGroup
{
}
