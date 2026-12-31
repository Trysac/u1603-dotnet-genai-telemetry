using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Trysac.DotnetGenaiTelemetry;

/// <summary>Extension methods for <see cref="IHttpClientBuilder"/> to add GenAI telemetry.</summary>
public static class GenAiHttpClientBuilderExtensions
{
    /// <summary>Adds the GenAI telemetry handler, options and redactor to the named HttpClient.</summary>
    /// <param name="builder">The <see cref="IHttpClientBuilder"/>.</param>
    /// <param name="configure">Optional configuration action for <see cref="GenAiTelemetryOptions"/>.</param>
    /// <returns>The same builder for chaining.</returns>
    public static IHttpClientBuilder AddGenAiTelemetry(this IHttpClientBuilder builder, Action<GenAiTelemetryOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Services.TryAddSingleton<IContentRedactor, RemoveAllRedactor>();
        builder.Services.Configure<GenAiTelemetryOptions>(builder.Name, options => configure?.Invoke(options));
        builder.AddHttpMessageHandler(services =>
        {
            var options = services.GetRequiredService<IOptionsMonitor<GenAiTelemetryOptions>>().Get(builder.Name);
            var redactor = services.GetRequiredService<IContentRedactor>();
            return new GenAiTelemetryHandler(options, redactor);
        });
        return builder;
    }
}
