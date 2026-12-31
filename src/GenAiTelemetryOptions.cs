namespace Trysac.DotnetGenaiTelemetry;

/// <summary>Options for <see cref="GenAiTelemetryHandler"/>.</summary>
public sealed class GenAiTelemetryOptions
{
    /// <summary>Gets or sets a value indicating whether prompt and completion content is recorded (after redaction).</summary>
    /// <remarks>Defaults to <c>false</c>.</remarks>
    public bool CaptureContent { get; set; }

    /// <summary>Gets or sets the name of the AI provider. Defaults to <c>"openai"</c>.</summary>
    public string ProviderName { get; set; } = "openai";
}
