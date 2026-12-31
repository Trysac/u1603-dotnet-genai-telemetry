# Security

## Threat Model

The library records telemetry data that may be sensitive.

Defended:

- **Prompt and completion content**: content is not recorded by default. When `GenAiTelemetryOptions.CaptureContent` is `true`, content passes through an `IContentRedactor` before it is added to an activity event. The default `RemoveAllRedactor` replaces content with `[REDACTED]`.
- **Error details**: only the `error.type` values `cancelled`, `429`, and `stream_interrupted` are recorded. Exception messages and request bodies are not recorded.
- **Token metrics**: token counts are recorded only when the response contains a usage object; a count that the answer does not report records no token metric, never zero.

Not defended:

- A custom `IContentRedactor` that returns raw content will cause that content to be recorded when `CaptureContent` is `true`.
- The library has no exporters. Once telemetry is recorded, protection depends on how the application configures its exporters and their endpoints.
- Usage metrics and timing data reveal workload patterns. Model names and the configured `ProviderName` are recorded as attributes.
- The library does not provide authentication, secret management, access control, or encryption.
- `UsageReader` parses response bytes up to internal limits and ignores invalid JSON; it does not validate or sanitize response semantics.

## Recommendations

- Keep `CaptureContent` at its default `false` unless content recording is required.
- When content capture is enabled, use an `IContentRedactor` that removes or masks sensitive data.
- Configure telemetry exporters to forward data only to trusted endpoints.
- Use `ProviderName` to identify the provider without revealing sensitive configuration.
- Treat exported telemetry as potentially sensitive because it includes model names, token counts, timing, and error types.
