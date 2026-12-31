using System.Diagnostics;
using System.Net;
using System.Text;
using Xunit;

namespace Trysac.DotnetGenaiTelemetry.Tests;

/// <summary>What is recorded for unusual usage objects, failed calls and answers that are not read to the end.</summary>
[Collection("telemetry")]
public sealed class UsageAndErrorTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);

    [Theory]
    [InlineData("{\"input_tokens\":3,\"output_tokens\":4}", 3L, 4L)]
    [InlineData("{\"prompt_tokens\":3,\"completion_tokens\":4,\"total_tokens\":7}", 3L, 4L)]
    [InlineData("{\"prompt_tokens\":3,\"completion_tokens\":0}", 3L, 0L)]
    [InlineData("{\"prompt_tokens\":3}", 3L, null)]
    [InlineData("{\"output_tokens\":4}", null, 4L)]
    [InlineData("{\"input_tokens\":null,\"output_tokens\":\"4\"}", null, null)]
    [InlineData("{\"input_tokens\":-1,\"output_tokens\":1.5}", null, null)]
    [InlineData("null", null, null)]
    public async Task OnlyTheReportedCountsAreRecorded(string usage, long? input, long? output)
    {
        var body = $"{{\"usage\":{usage}}}";
        using var capture = new TelemetryCapture();
        using var server = Answer("application/json", body);
        using var client = CreateClient(server);

        using var response = await client.SendAsync(Request());

        Assert.Equal(body, await response.Content.ReadAsStringAsync());
        AssertUsage(capture, input, output);
    }

    [Fact]
    public async Task TheLastUsageOfAStreamIsRecordedOnce()
    {
        using var capture = new TelemetryCapture();
        using var server = Answer(
            "text/event-stream",
            "data: {\"usage\":{\"prompt_tokens\":5,\"completion_tokens\":1}}\n\n"
            + "data: {\"usage\":null}\n\n"
            + "data: {\"usage\":{\"prompt_tokens\":5,\"completion_tokens\":8}}\n\ndata: [DONE]\n\n");
        using var client = CreateClient(server);

        using var response = await client.SendAsync(Request());

        AssertUsage(capture, 5, 8);
    }

    [Fact]
    public async Task CapturingAJsonAnswerKeepsItsUsageAndItsContentOnce()
    {
        const string Body = "{\"usage\":{\"input_tokens\":3,\"output_tokens\":4}}";
        using var capture = new TelemetryCapture();
        using var server = Answer("application/json", Body);
        using var client = CreateClient(server, captureContent: true);

        using var response = await client.SendAsync(Request());

        AssertUsage(capture, 3, 4);
        var completion = Assert.Single(capture.LastActivity!.Events, e => e.Name == GenAiConventions.EventCompletionContent);
        Assert.Equal(Body, completion.Tags.Single(t => t.Key == GenAiConventions.TagContent).Value);
    }

    [Fact]
    public async Task CancellingWhileTheAnswerIsBufferedIsRecordedAsCancelled()
    {
        using var capture = new TelemetryCapture();
        using var server = new HeldServer("data: {\"usage\":{\"input_tokens\":3}}\n\n");
        using var client = CreateClient(server.Server);
        using var source = new CancellationTokenSource();

        var call = client.SendAsync(Request(), source.Token);
        await FirstBytes(capture);
        await source.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call.WaitAsync(Limit));
        AssertError(capture, GenAiConventions.ErrorTypeCancelled);
        AssertUsage(capture, 3, null);
    }

    [Fact]
    public async Task CancellingAStreamedReadIsRecordedAsCancelled()
    {
        using var capture = new TelemetryCapture();
        using var server = new HeldServer("data: first\n\n");
        using var client = CreateClient(server.Server);
        using var source = new CancellationTokenSource();
        using var response = await client.SendAsync(Request(), HttpCompletionOption.ResponseHeadersRead);
        await using var stream = await response.Content.ReadAsStreamAsync();
        var buffer = new byte[256];
        Assert.True(await stream.ReadAsync(buffer).AsTask().WaitAsync(Limit) > 0);

        var read = stream.ReadAsync(buffer, source.Token).AsTask();
        await source.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => read.WaitAsync(Limit));
        AssertError(capture, GenAiConventions.ErrorTypeCancelled);
    }

    [Fact]
    public async Task AReadOfZeroBytesDoesNotEndTheCall()
    {
        using var capture = new TelemetryCapture();
        using var server = Answer("text/event-stream", "data: {\"usage\":{\"input_tokens\":3,\"output_tokens\":4}}\n\n");
        using var client = CreateClient(server);
        using var response = await client.SendAsync(Request(), HttpCompletionOption.ResponseHeadersRead);
        await using var stream = await response.Content.ReadAsStreamAsync();

        Assert.Equal(0, await stream.ReadAsync(Memory<byte>.Empty).AsTask().WaitAsync(Limit));
        Assert.DoesNotContain(capture.Measurements, m => m.Instrument == GenAiConventions.MetricCallDuration);
        using var reader = new StreamReader(stream);
        await reader.ReadToEndAsync().WaitAsync(Limit);

        AssertUsage(capture, 3, 4);
        Assert.Single(capture.Measurements, m => m.Instrument == GenAiConventions.MetricCallDuration);
    }

    [Fact]
    public async Task DisposingTheResponseMidStreamKeepsTheUsageSeen()
    {
        using var capture = new TelemetryCapture();
        using var server = new HeldServer("data: {\"usage\":{\"input_tokens\":3,\"output_tokens\":4}}\n\n");
        using var client = CreateClient(server.Server);
        var response = await client.SendAsync(Request(), HttpCompletionOption.ResponseHeadersRead);
        var stream = await response.Content.ReadAsStreamAsync();
        Assert.True(await stream.ReadAsync(new byte[256]).AsTask().WaitAsync(Limit) > 0);

        response.Dispose();

        AssertUsage(capture, 3, 4);
        Assert.Single(capture.Measurements, m => m.Instrument == GenAiConventions.MetricCallDuration);
    }

    [Theory]
    [InlineData("[1,2]")]
    [InlineData("\"text\"")]
    [InlineData("not json")]
    [InlineData("{\"model\":7}")]
    public async Task ARequestBodyWithoutAModelIsSentAsItIs(string body)
    {
        using var capture = new TelemetryCapture();
        string? received = null;
        using var server = new LocalServer(async context =>
        {
            using var reader = new StreamReader(context.Request.InputStream);
            received = await reader.ReadToEndAsync();
            context.Response.Close();
        });
        using var client = CreateClient(server);

        using var response = await client.SendAsync(Request(body));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(body, received);
        Assert.Null(capture.LastActivity!.GetTagItem(GenAiConventions.AttributeRequestModel));
    }

    [Fact]
    public async Task AFailedConnectionIsAnErrorWithoutAType()
    {
        string address;
        using (var closed = Answer("application/json", "{}"))
        {
            address = closed.BaseAddress;
        }

        using var capture = new TelemetryCapture();
        using var client = CreateClient(address);

        await Assert.ThrowsAsync<HttpRequestException>(() => client.SendAsync(Request()));

        AssertError(capture, null);
        Assert.Single(capture.Measurements, m => m.Instrument == GenAiConventions.MetricCallDuration);
    }

    private static HttpClient CreateClient(LocalServer server, bool captureContent = false)
    {
        return CreateClient(server.BaseAddress, captureContent);
    }

    private static HttpClient CreateClient(string address, bool captureContent = false)
    {
        var options = new GenAiTelemetryOptions { ProviderName = "test-provider", CaptureContent = captureContent };
        return new HttpClient(new GenAiTelemetryHandler(options, new KeepingRedactor()) { InnerHandler = new HttpClientHandler() })
        {
            BaseAddress = new Uri(address)
        };
    }

    private static HttpRequestMessage Request(string body = "{}")
    {
        return new HttpRequestMessage(HttpMethod.Post, "v1/chat/completions")
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };
    }

    private static LocalServer Answer(string contentType, string body)
    {
        return new LocalServer(async context =>
        {
            context.Response.ContentType = contentType;
            await context.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes(body));
            context.Response.Close();
        });
    }

    private static async Task FirstBytes(TelemetryCapture capture)
    {
        using var limit = new CancellationTokenSource(Limit);
        while (capture.Measurements.Count == 0)
        {
            await Task.Delay(10, limit.Token);
        }
    }

    private static void AssertUsage(TelemetryCapture capture, long? input, long? output)
    {
        AssertCount(capture, GenAiConventions.MetricInputTokens, GenAiConventions.AttributeInputTokens, input);
        AssertCount(capture, GenAiConventions.MetricOutputTokens, GenAiConventions.AttributeOutputTokens, output);
    }

    private static void AssertCount(TelemetryCapture capture, string metric, string attribute, long? expected)
    {
        var recorded = capture.Measurements.Where(m => m.Instrument == metric).Select(m => (long)m.Value);
        Assert.Equal(expected is { } count ? [count] : [], recorded);
        Assert.Equal(expected, capture.LastActivity!.GetTagItem(attribute));
    }

    private static void AssertError(TelemetryCapture capture, string? errorType)
    {
        var activity = capture.LastActivity!;
        Assert.Equal(ActivityStatusCode.Error, activity.Status);
        Assert.Equal(errorType, activity.GetTagItem(GenAiConventions.AttributeErrorType));
    }

    private sealed class KeepingRedactor : IContentRedactor
    {
        public string Redact(string content) => content;
    }

    /// <summary>A server that sends the start of a stream and then keeps it open until it is disposed.</summary>
    private sealed class HeldServer : IDisposable
    {
        private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public HeldServer(string start)
        {
            Server = new LocalServer(async context =>
            {
                context.Response.ContentType = "text/event-stream";
                await context.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes(start));
                await context.Response.OutputStream.FlushAsync();
                await _release.Task;
                context.Response.Abort();
            });
        }

        public LocalServer Server { get; }

        public void Dispose()
        {
            _release.TrySetResult();
            Server.Dispose();
        }
    }
}
