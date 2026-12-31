using System.Net;

namespace Trysac.DotnetGenaiTelemetry.Tests;

/// <summary>A minimal in-process HTTP server on 127.0.0.1 with a free port.</summary>
public sealed class LocalServer : IDisposable
{
    private readonly HttpListener _listener;
    private readonly Task _listenTask;
    private readonly CancellationTokenSource _cts;

    /// <summary>Gets the base address (e.g., http://127.0.0.1:12345/).</summary>
    public string BaseAddress { get; }

    public LocalServer(Func<HttpListenerContext, Task> handler)
    {
        _cts = new CancellationTokenSource();
        _listener = new HttpListener();
        var random = new Random();
        int port;
        do
        {
            port = random.Next(10000, 60000);
            _listener.Prefixes.Clear();
            _listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        }
        while (!TryStart());
        BaseAddress = $"http://127.0.0.1:{port}/";
        _listenTask = ListenLoop(handler, _cts.Token);
    }

    private bool TryStart()
    {
        try
        {
            _listener.Start();
            return true;
        }
        catch
        {
            return false;
        }
    }

    private async Task ListenLoop(Func<HttpListenerContext, Task> handler, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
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

            _ = Task.Run(async () =>
            {
                try
                {
                    await handler(context).ConfigureAwait(false);
                }
                catch
                {
                    // Swallow handler errors; tests assert on the client side.
                }
            }, ct);
        }
    }

    public void Dispose()
    {
        _cts.Cancel();
        _listener.Stop();
        _listener.Close();
        ((IDisposable)_listener).Dispose();
        _listenTask.Wait(TimeSpan.FromSeconds(1));
        _cts.Dispose();
    }
}
