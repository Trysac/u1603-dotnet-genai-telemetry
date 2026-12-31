using System.Net;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Trysac.DotnetGenaiTelemetry.Tests;

[Collection("telemetry")]
public sealed class GenAiTelemetryHandlerTests
{
    private static readonly GenAiTelemetryOptions DefaultOptions = new() { ProviderName = "test-provider" };
    private static readonly IContentRedactor RemoveAll = new ReplacingRedactor("[REDACTED]");

    private static HttpClient CreateClient(LocalServer server, GenAiTelemetryOptions? options = null, IContentRedactor? redactor = null)
    {
        var handler = new GenAiTelemetryHandler(options ?? DefaultOptions, redactor ?? RemoveAll)
        {
            InnerHandler = new HttpClientHandler()
        };
        return new HttpClient(handler) { BaseAddress = new Uri(server.BaseAddress) };
    }

    [Fact]
    public void PublicApiMatchesSpecificationNames()
    {
        Assert.Equal(typeof(DelegatingHandler), typeof(GenAiTelemetryHandler).BaseType);
        Assert.Equal("error.type", GenAiConventions.AttributeErrorType);
        Assert.Equal("gen_ai.usage.input_tokens", GenAiConventions.AttributeInputTokens);
        Assert.Equal("gen_ai.usage.output_tokens", GenAiConventions.AttributeOutputTokens);
    }

    [Fact]
    public async Task ActivityHasRequiredAttributes()
    {
        using var capture = new TelemetryCapture();
        using var server = new LocalServer(async ctx =>
        {
            ctx.Response.StatusCode = 200;
            ctx.Response.ContentType = "application/json";
            var json = "{\"id\":\"chatcmpl-1\",\"usage\":{\"input_tokens\":10,\"output_tokens\":20}}";
            await ctx.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes(json));
            ctx.Response.Close();
        });
        using var client = CreateClient(server);
        var request = new HttpRequestMessage(HttpMethod.Post, "v1/chat/completions")
        {
            Content = new StringContent("{\"model\":\"gpt-4\",\"messages\":[]}", Encoding.UTF8, "application/json")
        };

        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var activity = capture.LastActivity;
        Assert.NotNull(activity);
        Assert.Equal(GenAiConventions.OperationName, activity.OperationName);
        Assert.Equal(GenAiConventions.OperationName, activity.GetTagItem(GenAiConventions.AttributeOperationName));
        Assert.Equal("test-provider", activity.GetTagItem(GenAiConventions.AttributeProviderName));
        Assert.Equal("gpt-4", activity.GetTagItem(GenAiConventions.AttributeRequestModel));
    }

    [Fact]
    public async Task MetricsRecorded()
    {
        using var capture = new TelemetryCapture();
        using var server = new LocalServer(async ctx =>
        {
            ctx.Response.StatusCode = 200;
            ctx.Response.ContentType = "application/json";
            var json = "{\"usage\":{\"input_tokens\":10,\"output_tokens\":20}}";
            await ctx.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes(json));
            ctx.Response.Close();
        });
        using var client = CreateClient(server);
        var request = new HttpRequestMessage(HttpMethod.Post, "v1/chat/completions")
        {
            Content = new StringContent("{\"model\":\"gpt-4\",\"messages\":[]}", Encoding.UTF8, "application/json")
        };

        using var response = await client.SendAsync(request);
        await response.Content.ReadAsStringAsync();

        Assert.Contains(capture.Measurements, m => m.Instrument == GenAiConventions.MetricCallDuration);
        Assert.Contains(capture.Measurements, m => m.Instrument == GenAiConventions.MetricTtft);
        Assert.Contains(capture.Measurements, m => m.Instrument == GenAiConventions.MetricInputTokens && (long)m.Value == 10);
        Assert.Contains(capture.Measurements, m => m.Instrument == GenAiConventions.MetricOutputTokens && (long)m.Value == 20);
    }

    [Fact]
    public async Task StreamingBodyIsUnchanged()
    {
        var expected = "data: first\n\ndata: second\n\ndata: [DONE]\n\n";
        using var server = new LocalServer(async ctx =>
        {
            ctx.Response.StatusCode = 200;
            ctx.Response.ContentType = "text/event-stream";
            var bytes = Encoding.UTF8.GetBytes(expected);
            await ctx.Response.OutputStream.WriteAsync(bytes);
            ctx.Response.Close();
        });
        using var client = CreateClient(server);
        var request = new HttpRequestMessage(HttpMethod.Post, "v1/chat/completions") { Content = new StringContent("{}") };

        using var response = await client.SendAsync(request);
        var actual = await response.Content.ReadAsStringAsync();
        Assert.Equal(expected, actual);
    }

    [Fact]
    public async Task FirstEventArrivesBeforeTheSecondIsSent()
    {
        var firstEventSent = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondEventCanBeSent = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var server = new LocalServer(async ctx =>
        {
            ctx.Response.StatusCode = 200;
            ctx.Response.ContentType = "text/event-stream";
            var output = ctx.Response.OutputStream;
            await output.WriteAsync(Encoding.UTF8.GetBytes("data: first\n\n"));
            await output.FlushAsync();
            firstEventSent.SetResult(true);
            await secondEventCanBeSent.Task;
            await output.WriteAsync(Encoding.UTF8.GetBytes("data: second\n\n"));
            await output.FlushAsync();
            ctx.Response.Close();
        });
        using var client = CreateClient(server);
        var request = new HttpRequestMessage(HttpMethod.Post, "v1/chat/completions") { Content = new StringContent("{}") };

        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
        var stream = await response.Content.ReadAsStreamAsync();
        var buffer = new byte[1024];
        // The server holds the second event, so a handler that buffers would never return from this read.
        int read = await stream.ReadAsync(buffer.AsMemory(0, buffer.Length)).AsTask().WaitAsync(TimeSpan.FromSeconds(10));
        var firstChunk = Encoding.UTF8.GetString(buffer, 0, read);
        Assert.Equal("data: first\n\n", firstChunk);
        // first event arrived before second was sent
        Assert.True(await firstEventSent.Task.WaitAsync(TimeSpan.FromSeconds(2)));
        secondEventCanBeSent.SetResult(true);
        var rest = await new StreamReader(stream).ReadToEndAsync();
        Assert.Contains("data: second", rest);
    }

    [Fact]
    public async Task ContentNotRecordedByDefault()
    {
        var prompt = "top secret prompt";
        using var capture = new TelemetryCapture();
        using var server = new LocalServer(async ctx =>
        {
            ctx.Response.StatusCode = 200;
            ctx.Response.ContentType = "application/json";
            await ctx.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes("{}"));
            ctx.Response.Close();
        });
        using var client = CreateClient(server);
        var request = new HttpRequestMessage(HttpMethod.Post, "v1/chat/completions")
        {
            Content = new StringContent($"{{\"model\":\"gpt-4\",\"messages\":[{{\"role\":\"user\",\"content\":\"{prompt}\"}}]}}", Encoding.UTF8, "application/json")
        };
        using var response = await client.SendAsync(request);
        await response.Content.ReadAsStringAsync();
        var activity = capture.LastActivity!;
        Assert.DoesNotContain(activity.Events, e => e.Tags.Any(t => t.Value?.ToString()?.Contains(prompt) == true));
        Assert.DoesNotContain(activity.TagObjects, t => t.Value?.ToString()?.Contains(prompt) == true);
    }

    [Fact]
    public async Task ContentRedactedWhenCaptureEnabled()
    {
        var prompt = "top secret prompt";
        var options = new GenAiTelemetryOptions { ProviderName = "test-provider", CaptureContent = true };
        var redactor = new ReplacingRedactor("XXX");
        using var capture = new TelemetryCapture();
        using var server = new LocalServer(async ctx =>
        {
            ctx.Response.StatusCode = 200;
            ctx.Response.ContentType = "application/json";
            await ctx.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes("{}"));
            ctx.Response.Close();
        });
        using var client = CreateClient(server, options, redactor);
        var request = new HttpRequestMessage(HttpMethod.Post, "v1/chat/completions")
        {
            Content = new StringContent($"{{\"model\":\"gpt-4\",\"messages\":[{{\"role\":\"user\",\"content\":\"{prompt}\"}}]}}", Encoding.UTF8, "application/json")
        };
        using var response = await client.SendAsync(request);
        await response.Content.ReadAsStringAsync();
        var activity = capture.LastActivity!;
        var contentEvent = activity.Events.Single(e => e.Name == GenAiConventions.EventContent);
        var tagValue = contentEvent.Tags.First(t => t.Key == GenAiConventions.TagContent).Value as string;
        Assert.Equal("XXX", tagValue);
        Assert.DoesNotContain(prompt, tagValue);
    }

    [Fact]
    public async Task CompletionContentRecordedForStreamedResponse()
    {
        var options = new GenAiTelemetryOptions { ProviderName = "test-provider", CaptureContent = true };
        var redactor = new ReplacingRedactor("XXX");
        using var capture = new TelemetryCapture();
        using var server = new LocalServer(async ctx =>
        {
            ctx.Response.StatusCode = 200;
            ctx.Response.ContentType = "text/event-stream";
            await ctx.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes("data: {\"usage\":{\"input_tokens\":5,\"output_tokens\":15}}\n\ndata: [DONE]\n\n"));
            ctx.Response.Close();
        });
        using var client = CreateClient(server, options, redactor);
        var request = new HttpRequestMessage(HttpMethod.Post, "v1/chat/completions")
        {
            Content = new StringContent("{\"model\":\"gpt-4\"}", Encoding.UTF8, "application/json")
        };
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
        using (var stream = await response.Content.ReadAsStreamAsync())
        {
            await new StreamReader(stream).ReadToEndAsync();
        }

        var activity = capture.LastActivity!;
        var completionEvent = activity.Events.Single(e => e.Name == GenAiConventions.EventCompletionContent);
        var tagValue = completionEvent.Tags.First(t => t.Key == GenAiConventions.TagContent).Value as string;
        Assert.Equal("XXX", tagValue);
    }

    [Fact]
    public async Task StreamedUsageIsRecordedWhenTheLineIsSplitAcrossChunks()
    {
        var firstPartSent = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var sendRest = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var capture = new TelemetryCapture();
        using var server = new LocalServer(async ctx =>
        {
            ctx.Response.StatusCode = 200;
            ctx.Response.ContentType = "text/event-stream";
            await ctx.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes("data: {\"usage\":{\"input_tokens\":7,"));
            await ctx.Response.OutputStream.FlushAsync();
            firstPartSent.SetResult(true);
            await sendRest.Task;
            await ctx.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes("\"output_tokens\":9}}\n\ndata: [DONE]\n\n"));
            await ctx.Response.OutputStream.FlushAsync();
            ctx.Response.Close();
        });
        using var client = CreateClient(server);
        var request = new HttpRequestMessage(HttpMethod.Post, "v1/chat/completions") { Content = new StringContent("{}") };
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
        using (var stream = await response.Content.ReadAsStreamAsync())
        {
            var buffer = new byte[4096];
            int read = await stream.ReadAsync(buffer.AsMemory(0, buffer.Length));
            Assert.True(read > 0);
            Assert.True(await firstPartSent.Task.WaitAsync(TimeSpan.FromSeconds(2)));
            sendRest.SetResult(true);
            await new StreamReader(stream).ReadToEndAsync();
        }

        Assert.Contains(capture.Measurements, m => m.Instrument == GenAiConventions.MetricInputTokens && (long)m.Value == 7);
        Assert.Contains(capture.Measurements, m => m.Instrument == GenAiConventions.MetricOutputTokens && (long)m.Value == 9);
    }

    [Fact]
    public async Task BodyAboveTheCapIsNotParsedForUsageButReachesTheCaller()
    {
        var body = "{\"pad\":\"" + new string('a', 2_000_000) + "\",\"usage\":{\"input_tokens\":3,\"output_tokens\":4}}";
        using var capture = new TelemetryCapture();
        using var server = new LocalServer(async ctx =>
        {
            ctx.Response.StatusCode = 200;
            ctx.Response.ContentType = "application/json";
            await ctx.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes(body));
            ctx.Response.Close();
        });
        using var client = CreateClient(server);
        var request = new HttpRequestMessage(HttpMethod.Post, "v1/chat/completions") { Content = new StringContent("{}") };
        using var response = await client.SendAsync(request);
        var actual = await response.Content.ReadAsStringAsync();
        Assert.Equal(body, actual);
        Assert.DoesNotContain(capture.Measurements, m => m.Instrument == GenAiConventions.MetricInputTokens);
        Assert.DoesNotContain(capture.Measurements, m => m.Instrument == GenAiConventions.MetricOutputTokens);
    }

    [Fact]
    public async Task CancellationRecordsErrorType()
    {
        using var capture = new TelemetryCapture();
        using var server = new LocalServer(async ctx =>
        {
            await Task.Delay(5000);
            ctx.Response.Close();
        });
        using var client = CreateClient(server);
        using var cts = new CancellationTokenSource(100);
        var request = new HttpRequestMessage(HttpMethod.Post, "v1/chat/completions") { Content = new StringContent("{}") };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await client.SendAsync(request, cts.Token));
        var activity = capture.LastActivity!;
        Assert.Equal(GenAiConventions.ErrorTypeCancelled, activity.GetTagItem(GenAiConventions.AttributeErrorType));
    }

    [Fact]
    public async Task Status429RecordsErrorType()
    {
        using var capture = new TelemetryCapture();
        using var server = new LocalServer(async ctx =>
        {
            ctx.Response.StatusCode = 429;
            ctx.Response.Close();
        });
        using var client = CreateClient(server);
        var request = new HttpRequestMessage(HttpMethod.Post, "v1/chat/completions") { Content = new StringContent("{}") };
        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        var activity = capture.LastActivity!;
        Assert.Equal(GenAiConventions.ErrorType429, activity.GetTagItem(GenAiConventions.AttributeErrorType));
    }

    [Fact]
    public async Task StreamInterruptedRecordsErrorType()
    {
        using var capture = new TelemetryCapture();
        using var server = new LocalServer(async ctx =>
        {
            ctx.Response.StatusCode = 200;
            ctx.Response.ContentType = "text/event-stream";
            // More than is sent: on Linux an aborted chunked response still ends with a valid last chunk.
            ctx.Response.ContentLength64 = 1000;
            await ctx.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes("data: partial"));
            await ctx.Response.OutputStream.FlushAsync();
            // Give the client time to receive the headers before the connection is cut mid-stream.
            await Task.Delay(100);
            // abruptly close the connection
            ctx.Response.Abort();
        });
        using var client = CreateClient(server);
        var request = new HttpRequestMessage(HttpMethod.Post, "v1/chat/completions") { Content = new StringContent("{}") };
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
        await Assert.ThrowsAnyAsync<Exception>(async () => await response.Content.ReadAsStringAsync());
        var activity = capture.LastActivity!;
        Assert.Equal(GenAiConventions.ErrorTypeStreamInterrupted, activity.GetTagItem(GenAiConventions.AttributeErrorType));
    }

    [Fact]
    public async Task StreamedUsageIsRecordedOnlyWhenPresent()
    {
        // With usage
        using (var capture = new TelemetryCapture())
        {
            var expected = "data: {\"usage\":{\"input_tokens\":5,\"output_tokens\":15}}\n\ndata: [DONE]\n\n";
            using var server = new LocalServer(async ctx =>
            {
                ctx.Response.StatusCode = 200;
                ctx.Response.ContentType = "text/event-stream";
                await ctx.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes(expected));
                ctx.Response.Close();
            });
            using var client = CreateClient(server);
            var request = new HttpRequestMessage(HttpMethod.Post, "v1/chat/completions") { Content = new StringContent("{}") };
            using var response = await client.SendAsync(request);
            await response.Content.ReadAsStringAsync();
            Assert.Contains(capture.Measurements, m => m.Instrument == GenAiConventions.MetricInputTokens && (long)m.Value == 5);
            Assert.Contains(capture.Measurements, m => m.Instrument == GenAiConventions.MetricOutputTokens && (long)m.Value == 15);
        }
        // Without usage
        using (var capture = new TelemetryCapture())
        {
            var expected = "data: {\"id\":\"1\"}\n\ndata: [DONE]\n\n";
            using var server = new LocalServer(async ctx =>
            {
                ctx.Response.StatusCode = 200;
                ctx.Response.ContentType = "text/event-stream";
                await ctx.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes(expected));
                ctx.Response.Close();
            });
            using var client = CreateClient(server);
            var request = new HttpRequestMessage(HttpMethod.Post, "v1/chat/completions") { Content = new StringContent("{}") };
            using var response = await client.SendAsync(request);
            await response.Content.ReadAsStringAsync();
            Assert.DoesNotContain(capture.Measurements, m => m.Instrument == GenAiConventions.MetricInputTokens);
            Assert.DoesNotContain(capture.Measurements, m => m.Instrument == GenAiConventions.MetricOutputTokens);
        }
    }

    [Fact]
    public async Task OneLineRegistrationRecordsTelemetry()
    {
        using var capture = new TelemetryCapture();
        using var server = new LocalServer(async ctx =>
        {
            ctx.Response.StatusCode = 200;
            ctx.Response.ContentType = "application/json";
            await ctx.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes("{\"usage\":{\"input_tokens\":1,\"output_tokens\":2}}"));
            ctx.Response.Close();
        });
        var services = new Microsoft.Extensions.DependencyInjection.ServiceCollection();
        services.AddHttpClient("llm").AddGenAiTelemetry();
        using var provider = services.BuildServiceProvider();
        var factory = provider.GetRequiredService<IHttpClientFactory>();
        var client = factory.CreateClient("llm");
        client.BaseAddress = new Uri(server.BaseAddress);
        var request = new HttpRequestMessage(HttpMethod.Post, "v1/chat/completions") { Content = new StringContent("{\"model\":\"gpt-4\"}", Encoding.UTF8, "application/json") };
        using var response = await client.SendAsync(request);
        await response.Content.ReadAsStringAsync();
        Assert.NotNull(capture.LastActivity);
        Assert.Contains(capture.Measurements, m => m.Instrument == GenAiConventions.MetricCallDuration);
    }

    private sealed class ReplacingRedactor : IContentRedactor
    {
        private readonly string _replacement;
        public ReplacingRedactor(string replacement) => _replacement = replacement;
        public string Redact(string content) => _replacement;
    }
}
