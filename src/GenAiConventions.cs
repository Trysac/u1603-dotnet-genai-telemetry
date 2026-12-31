namespace Trysac.DotnetGenaiTelemetry;

/// <summary>OpenTelemetry generative AI semantic conventions and metric names used by the library.</summary>
public static class GenAiConventions
{
    /// <summary>Version of the semantic conventions implemented by this library.</summary>
    public const string Version = "1.0.0";

    /// <summary>Name of the <see cref="System.Diagnostics.ActivitySource"/> and <see cref="System.Diagnostics.Metrics.Meter"/>.</summary>
    public const string SourceName = "Trysac.DotnetGenaiTelemetry";

    /// <summary>Operation name used as the activity name.</summary>
    public const string OperationName = "gen_ai.client.request";

    /// <summary>Attribute name for the operation name.</summary>
    public const string AttributeOperationName = "gen_ai.operation.name";

    /// <summary>Attribute name for the provider name.</summary>
    public const string AttributeProviderName = "gen_ai.provider.name";

    /// <summary>Attribute name for the request model.</summary>
    public const string AttributeRequestModel = "gen_ai.request.model";

    /// <summary>Attribute name for the response model.</summary>
    public const string AttributeResponseModel = "gen_ai.response.model";

    /// <summary>Attribute name for input token count.</summary>
    public const string AttributeInputTokens = "gen_ai.usage.input_tokens";

    /// <summary>Attribute name for output token count.</summary>
    public const string AttributeOutputTokens = "gen_ai.usage.output_tokens";

    /// <summary>Attribute name for error type.</summary>
    public const string AttributeErrorType = "error.type";

    /// <summary>Metric name for call duration in seconds.</summary>
    public const string MetricCallDuration = "gen_ai.client.call.duration";

    /// <summary>Metric name for time to first token in seconds.</summary>
    public const string MetricTtft = "gen_ai.client.time_to_first_token";

    /// <summary>Metric name for input tokens.</summary>
    public const string MetricInputTokens = "gen_ai.client.input_tokens";

    /// <summary>Metric name for output tokens.</summary>
    public const string MetricOutputTokens = "gen_ai.client.output_tokens";

    /// <summary>Name of the activity event used for prompt content (when capture is enabled).</summary>
    public const string EventContent = "gen_ai.content";

    /// <summary>Name of the activity event used for completion content (when capture is enabled).</summary>
    public const string EventCompletionContent = "gen_ai.content.completion";

    /// <summary>Tag key for the redacted content inside the content event.</summary>
    public const string TagContent = "content";

    /// <summary>Error type value for cancellation.</summary>
    public const string ErrorTypeCancelled = "cancelled";

    /// <summary>Error type value for HTTP 429 responses.</summary>
    public const string ErrorType429 = "429";

    /// <summary>Error type value for interrupted streams.</summary>
    public const string ErrorTypeStreamInterrupted = "stream_interrupted";
}
