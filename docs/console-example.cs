#:project ../src/Library.csproj
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Trysac.DotnetGenaiTelemetry;

var activities = new List<Activity>();
using var activityListener = new ActivityListener
{
    ShouldListenTo = source => source.Name == GenAiConventions.SourceName,
    Sample = (ref ActivityCreationOptions<ActivityContext> options) => ActivitySamplingResult.AllData,
    ActivityStopped = activity =>
    {
        lock (activities)
        {
            activities.Add(activity);
        }
    }
};
ActivitySource.AddActivityListener(activityListener);

var metrics = new List<(string Name, double Value)>();
using var meterListener = new MeterListener();
meterListener.InstrumentPublished = (instrument, listener) =>
{
    if (instrument.Meter.Name == GenAiConventions.SourceName)
    {
        listener.EnableMeasurementEvents(instrument);
    }
};
meterListener.SetMeasurementEventCallback<double>((instrument, measurement, tags, state) =>
{
    lock (metrics)
    {
        metrics.Add((instrument.Name, measurement));
    }
});
meterListener.SetMeasurementEventCallback<long>((instrument, measurement, tags, state) =>
{
    lock (metrics)
    {
        metrics.Add((instrument.Name, measurement));
    }
});
meterListener.Start();

using var server = new LocalServer();
var handler = new GenAiTelemetryHandler(new GenAiTelemetryOptions { ProviderName = "openai" }, new RemoveAllRedactor())
{
    InnerHandler = new HttpClientHandler()
};
using var client = new HttpClient(handler) { BaseAddress = new Uri(server.BaseAddress) };
using var request = new HttpRequestMessage(HttpMethod.Post, "v1/chat/completions")
{
    Content = new StringContent("{\"model\":\"gpt-4\",\"messages\":[{\"role\":\"user\",\"content\":\"Hello\"}]}", Encoding.UTF8, "application/json")
};
using (var response = await client.SendAsync(request))
{
    var body = await response.Content.ReadAsStringAsync();
    Console.WriteLine("Response: " + body);
}

Console.WriteLine("Recorded trace:");
foreach (var activity in activities)
{
    Console.WriteLine("Activity: " + activity.OperationName);
    foreach (var tag in activity.TagObjects)
    {
        var value = Convert.ToString(tag.Value, CultureInfo.InvariantCulture);
        Console.WriteLine("  " + tag.Key + " = " + value);
    }
}

Console.WriteLine("Recorded metrics:");
foreach (var metric in metrics)
{
    var value = metric.Value.ToString("0.###", CultureInfo.InvariantCulture);
    Console.WriteLine("  " + metric.Name + " = " + value);
}

internal sealed class RemoveAllRedactor : IContentRedactor
{
    public string Redact(string content) => "[REDACTED]";
}

/// <summary>Minimal in-process HTTP server on 127.0.0.1 that answers one OpenAI-compatible call.</summary>
internal sealed class LocalServer : IDisposable
{
    private readonly HttpListener _listener;
    private readonly CancellationTokenSource _cts = new();
    private readonly Task _listenTask;

    public string BaseAddress { get; }

    public LocalServer()
    {
        _listener = new HttpListener();
        var port = FindFreePort();
        _listener.Prefixes.Add("http://127.0.0.1:" + port.ToString(CultureInfo.InvariantCulture) + "/");
        _listener.Start();
        BaseAddress = "http://127.0.0.1:" + port.ToString(CultureInfo.InvariantCulture) + "/";
        _listenTask = Task.Run(() => ListenAsync(_cts.Token));
    }

    public void Dispose()
    {
        _cts.Cancel();
        _listener.Stop();
        _listener.Close();
        _listenTask.Wait(TimeSpan.FromSeconds(1));
        _cts.Dispose();
    }

    private static int FindFreePort()
    {
        var tcpListener = new TcpListener(IPAddress.Loopback, 0);
        tcpListener.Start();
        try
        {
            return ((IPEndPoint)tcpListener.LocalEndpoint).Port;
        }
        finally
        {
            tcpListener.Stop();
        }
    }

    private async Task ListenAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            HttpListenerContext context;
            try
            {
                context = await _listener.GetContextAsync().ConfigureAwait(false);
            }
            catch (HttpListenerException)
            {
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }

            context.Response.StatusCode = 200;
            context.Response.ContentType = "application/json";
            var body = Encoding.UTF8.GetBytes("{\"id\":\"chatcmpl-example\",\"model\":\"gpt-4\",\"usage\":{\"input_tokens\":12,\"output_tokens\":34}}");
            await context.Response.OutputStream.WriteAsync(body, cancellationToken).ConfigureAwait(false);
            context.Response.Close();
        }
    }
}
