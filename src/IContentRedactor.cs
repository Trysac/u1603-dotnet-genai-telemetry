namespace Trysac.DotnetGenaiTelemetry;

/// <summary>Defines a content redactor used when <see cref="GenAiTelemetryOptions.CaptureContent"/> is enabled.</summary>
public interface IContentRedactor
{
    /// <summary>Redacts the supplied content.</summary>
    /// <param name="content">The raw content to redact.</param>
    /// <returns>Redacted content safe for telemetry recording.</returns>
    string Redact(string content);
}
