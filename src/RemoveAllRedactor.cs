namespace Trysac.DotnetGenaiTelemetry;

/// <summary>Default redactor that removes all content and returns a fixed marker.</summary>
internal sealed class RemoveAllRedactor : IContentRedactor
{
    public string Redact(string content) => "[REDACTED]";
}
