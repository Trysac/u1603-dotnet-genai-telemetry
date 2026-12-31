using System.Diagnostics;

namespace Trysac.DotnetGenaiTelemetry;

/// <summary>Per-call recorder that owns the Activity and timing, and records metrics.</summary>
internal sealed class CallRecorder
{
    private readonly Activity? _activity;
    private readonly Stopwatch _stopwatch;
    private readonly IContentRedactor _redactor;
    private bool _completed;
    private bool _firstTokenRecorded;
    private bool _usageRecorded;

    public CallRecorder(GenAiTelemetryOptions options, IContentRedactor redactor)
    {
        _redactor = redactor;
        _activity = GenAiInstruments.ActivitySource.StartActivity(GenAiConventions.OperationName, ActivityKind.Client);
        _stopwatch = Stopwatch.StartNew();
        if (_activity != null)
        {
            _activity.SetTag(GenAiConventions.AttributeOperationName, GenAiConventions.OperationName);
            _activity.SetTag(GenAiConventions.AttributeProviderName, options.ProviderName);
        }
    }

    /// <summary>Sets the request model attribute.</summary>
    public void SetRequestModel(string model)
    {
        _activity?.SetTag(GenAiConventions.AttributeRequestModel, model);
    }

    /// <summary>Records the time to first token metric.</summary>
    public void FirstToken()
    {
        if (_completed || _firstTokenRecorded)
        {
            return;
        }

        _firstTokenRecorded = true;
        GenAiInstruments.TtftHistogram.Record(_stopwatch.Elapsed.TotalSeconds);
    }

    /// <summary>Records the token counts the answer reported; a count that is null is not recorded.</summary>
    public void Usage(long? inputTokens, long? outputTokens)
    {
        if (_completed || _usageRecorded)
        {
            return;
        }

        _usageRecorded = true;
        if (inputTokens is { } input)
        {
            GenAiInstruments.InputTokensHistogram.Record(input);
            _activity?.SetTag(GenAiConventions.AttributeInputTokens, input);
        }

        if (outputTokens is { } output)
        {
            GenAiInstruments.OutputTokensHistogram.Record(output);
            _activity?.SetTag(GenAiConventions.AttributeOutputTokens, output);
        }
    }

    /// <summary>Adds a redacted content event (only if capture is enabled).</summary>
    public void Content(string content, string eventName = GenAiConventions.EventContent)
    {
        if (_completed)
        {
            return;
        }

        var redacted = _redactor.Redact(content);
        _activity?.AddEvent(new ActivityEvent(eventName, tags: new ActivityTagsCollection { { GenAiConventions.TagContent, redacted } }));
    }

    /// <summary>Marks the activity as error and sets the error type, when the failure has one.</summary>
    public void Fail(string? errorType = null)
    {
        if (_completed)
        {
            return;
        }

        if (errorType != null)
        {
            _activity?.SetTag(GenAiConventions.AttributeErrorType, errorType);
        }

        _activity?.SetStatus(ActivityStatusCode.Error);
    }

    /// <summary>Records the call duration and completes the activity exactly once.</summary>
    public void Complete()
    {
        if (_completed)
        {
            return;
        }

        _completed = true;
        GenAiInstruments.CallDurationHistogram.Record(_stopwatch.Elapsed.TotalSeconds);
        _activity?.Stop();
        _activity?.Dispose();
    }
}
