# Trysac.DotnetGenaiTelemetry

`Trysac.DotnetGenaiTelemetry` is an `HttpClient` `DelegatingHandler` that records OpenTelemetry-compatible traces and metrics for OpenAI-compatible calls without logging prompts by default. It uses `System.Diagnostics` (`ActivitySource`, `Activity`, `Meter`) and requires no OpenTelemetry package. Trace attribute names follow the OpenTelemetry generative AI semantic conventions; the operation name `gen_ai.client.request` and the metric names are the library's own. All of them are constants in `GenAiConventions`.

## Installation

The package is not yet published. Clone the repository next to your project and reference it from the project folder:

```bash
cd your-project
git clone https://github.com/Trysac/u1603-dotnet-genai-telemetry.git ../u1603-dotnet-genai-telemetry
dotnet add your-project.csproj reference ../u1603-dotnet-genai-telemetry/src/Library.csproj
```

Replace `your-project` with the folder and project file that consume the library.

## Usage

```csharp
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Trysac.DotnetGenaiTelemetry;

var services = new ServiceCollection();
services.AddHttpClient("llm").AddGenAiTelemetry();
using var provider = services.BuildServiceProvider();
var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient("llm");
using var response = await client.PostAsJsonAsync("http://localhost:8080/v1/chat/completions", new { model = "gpt-4", messages = new[] { new { role = "user", content = "Hello" } } });
Console.WriteLine(await response.Content.ReadAsStringAsync());
```

By default, no prompt or completion content is recorded. To enable content recording, after redaction:

```csharp
services.AddHttpClient("llm").AddGenAiTelemetry(options => options.CaptureContent = true);
```

Provide a custom `IContentRedactor` to control what is stored. The default `RemoveAllRedactor` returns `[REDACTED]`.

## Public API

- `GenAiTelemetryHandler` is a `DelegatingHandler` that starts one `Activity` per call, reads the request model from the JSON body, and wraps the response content without changing its bytes or headers. A failed call marks the activity as an error, and the original exception reaches the caller. Only asynchronous calls are recorded; `HttpClient.Send` passes through.
- `GenAiHttpClientBuilderExtensions.AddGenAiTelemetry(this IHttpClientBuilder builder, Action<GenAiTelemetryOptions>? configure = null)` registers the options, the `IContentRedactor` with `TryAddSingleton`, and the handler.
- `GenAiTelemetryOptions` has `CaptureContent` (default `false`) and `ProviderName`.
- `IContentRedactor` has `string Redact(string content)`. The internal default `RemoveAllRedactor` returns a fixed `[REDACTED]` mark.
- `GenAiConventions` exposes constants `Version` and `SourceName`, the attribute names `gen_ai.operation.name`, `gen_ai.provider.name`, `gen_ai.request.model`, `gen_ai.response.model`, `gen_ai.usage.input_tokens`, `gen_ai.usage.output_tokens` and `error.type`, the error type values, and the metric names.

The meter records `gen_ai.client.call.duration` in seconds, `gen_ai.client.time_to_first_token` in seconds, `gen_ai.client.input_tokens`, and `gen_ai.client.output_tokens`. Token counts are read from `usage`, as `input_tokens` and `output_tokens` or as `prompt_tokens` and `completion_tokens`. Only the counts the answer reports are recorded: a missing one records no metric, never zero. When a stream reports usage more than once, the last value counts.

`error.type` is `cancelled` for cancellation, also in the middle of an answer, `429` for HTTP 429, and `stream_interrupted` when a stream is cut before completion. A call that fails before any answer, such as a refused connection, has the error status but no `error.type`. Other HTTP error codes are not marked as errors.

The request body is loaded into memory to read the model. Streaming responses are passed through without buffering. `UsageReader` parses server-sent events line by line and JSON bodies up to internal size limits. Content capture is off by default; when enabled, content passes through `IContentRedactor` before being added to an activity event. The library has no exporters and does not calculate cost.

## Console example

The repository contains a runnable console example that starts its own local server on `127.0.0.1`, sends one request through `GenAiTelemetryHandler`, and prints the recorded trace and metrics:

```bash
dotnet run docs/console-example.cs
```

## How to verify

Run the test suite and gates:

```bash
dotnet restore Library.sln --locked-mode
dotnet run --project scripts/Check --
```

## Security

See [docs/SECURITY.md](docs/SECURITY.md) for the threat model and limits.

## Requirements

- .NET 10 or later
- An OpenAI-compatible HTTP endpoint
