# Architecture

`Trysac.DotnetGenaiTelemetry` is built around a single `DelegatingHandler` (`GenAiTelemetryHandler`) that wraps outgoing requests to OpenAI-compatible APIs. It uses `System.Diagnostics.ActivitySource` for traces and `System.Diagnostics.Metrics.Meter` for metrics.

## Components

- **GenAiTelemetryHandler**: intercepts requests, extracts the model from the JSON body, starts an `Activity`, and wraps the response in `ObservedContent`. It records cancellation, 429, and stream interruption errors; any other exception only sets the error status.
- **CallRecorder**: owns the `Activity` and timing; records metrics for duration, time to first token, and token counts; optionally records redacted content as an activity event.
- **ObservedContent** / **ObservingStream**: transparently wrap the response content, observing reads to report first token and usage, and completing or failing the recorder.
- **UsageReader**: parses response bodies (JSON or server-sent events) to extract the token counts of `usage`, under the names `input_tokens` and `output_tokens` or `prompt_tokens` and `completion_tokens`. It reports the last counts seen when the answer ends.
- **GenAiInstruments**: holds the shared `ActivitySource`, `Meter`, and four histograms.
- **IContentRedactor** / **RemoveAllRedactor**: controls whether and how content is recorded. The default redactor replaces all content with `[REDACTED]`.

## Design decisions

1. **No external dependencies beyond `Microsoft.Extensions.Http`** – the library uses built-in .NET APIs for spans and metrics.
2. **One handler per call** – each `SendAsync` creates a `CallRecorder` that is completed exactly once, either by normal stream completion or on error.
3. **Streaming is pass-through** – the `ObservingStream` forwards bytes immediately and never buffers the entire stream; it only accumulates raw bytes for `UsageReader` to parse usage.
4. **Content is redacted before any telemetry recording** – raw prompts and completions are never stored unless `CaptureContent` is explicitly enabled and a redactor is supplied.
