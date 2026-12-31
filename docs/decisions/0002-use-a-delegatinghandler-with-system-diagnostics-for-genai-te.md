# Use a DelegatingHandler with System.Diagnostics for GenAI telemetry

Status: accepted (generated, pending human review)

## Context

The library must record OpenTelemetry-compatible traces and metrics for OpenAI-compatible HTTP calls without logging prompts by default. It must be easy to register with the standard HttpClient factory and support streaming responses.

## Decision

Implement a `DelegatingHandler` that starts an `Activity`, records metrics with `System.Diagnostics.Metrics`, and wraps the response stream to observe first token and usage. Content is redacted before recording. Dependencies are limited to `Microsoft.Extensions.Http`.

## Consequences

The handler integrates seamlessly with existing HttpClient pipelines. The library remains lightweight and testable. Streaming is passed through without buffering, but usage parsing for SSE requires scanning data lines and may consume CPU for large streams.
