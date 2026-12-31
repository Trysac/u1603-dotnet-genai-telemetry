# Project record

## Objective

.NET applications that call OpenAI-compatible models do not record tokens, latency, and errors in a uniform way. This library provides an `HttpClient` handler that records OpenTelemetry-compatible traces and metrics for those calls without logging prompts by default.

## Scope

- `GenAiTelemetryHandler` as a `DelegatingHandler` that starts one `Activity` per call with the attribute names of the OpenTelemetry generative AI semantic conventions exposed by `GenAiConventions`.
- `Meter` histograms for call duration, time to first token, input tokens, and output tokens.
- Pass-through handling for normal and server-sent-events streaming responses, with token metrics recorded only when usage is present.
- Content capture disabled by default; when enabled, content passes through `IContentRedactor`.
- Error types `cancelled`, `429`, and `stream_interrupted`.
- One-line registration with `services.AddHttpClient("llm").AddGenAiTelemetry()`.

Out of scope: exporters, cost calculation, and providers that are not OpenAI-compatible.

## Timeline

| Date | Event                                                 |
| ---- | ----------------------------------------------------- |
| 2026 | Repository created from the factory utility template. |

## Effort metrics

Measured values only; a value that has not been measured stays "pending measurement".

| Metric                  | Value               |
| ----------------------- | ------------------- |
| Tokens (input / output) | 3129853 / 132253    |
| Hours (human)           | pending measurement |
| Cost (USD)              | 0.2153              |
