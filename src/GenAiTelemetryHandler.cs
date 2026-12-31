using System.Net;
using System.Text.Json;

namespace Trysac.DotnetGenaiTelemetry;

/// <summary>DelegatingHandler that records OpenTelemetry traces and metrics for OpenAI-compatible HTTP calls.</summary>
public sealed class GenAiTelemetryHandler : DelegatingHandler
{
    private readonly GenAiTelemetryOptions _options;
    private readonly IContentRedactor _redactor;

    /// <summary>Initializes a new instance of the <see cref="GenAiTelemetryHandler"/> class.</summary>
    /// <param name="options">The telemetry options.</param>
    /// <param name="redactor">The content redactor.</param>
    public GenAiTelemetryHandler(GenAiTelemetryOptions options, IContentRedactor redactor)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _redactor = redactor ?? throw new ArgumentNullException(nameof(redactor));
    }

    /// <inheritdoc />
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var recorder = new CallRecorder(_options, _redactor);
        try
        {
            if (request.Content != null)
            {
                await request.Content.LoadIntoBufferAsync(cancellationToken);
                var requestContent = await request.Content.ReadAsStringAsync(cancellationToken);
                if (_options.CaptureContent && !string.IsNullOrEmpty(requestContent))
                {
                    recorder.Content(requestContent);
                }
                var model = TryGetModel(requestContent);
                if (!string.IsNullOrEmpty(model))
                {
                    recorder.SetRequestModel(model);
                }
            }

            var response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                recorder.Fail(GenAiConventions.ErrorType429);
            }
            if (response.Content != null)
            {
                response.Content = new ObservedContent(response.Content, recorder, _options.CaptureContent);
            }
            return response;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            recorder.Fail(GenAiConventions.ErrorTypeCancelled);
            recorder.Complete();
            throw;
        }
        catch (Exception)
        {
            recorder.Fail();
            recorder.Complete();
            throw;
        }
    }

    private static string? TryGetModel(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty("model", out var modelElement)
                && modelElement.ValueKind == JsonValueKind.String)
            {
                return modelElement.GetString();
            }
        }
        catch (JsonException)
        {
            // ignore
        }
        return null;
    }
}
