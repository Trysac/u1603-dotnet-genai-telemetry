using System.Net;

namespace Trysac.DotnetGenaiTelemetry;

/// <summary>HttpContent wrapper that observes the response stream for telemetry.</summary>
internal sealed class ObservedContent : HttpContent
{
    private readonly HttpContent _inner;
    private readonly CallRecorder _recorder;
    private readonly bool _captureContent;

    public ObservedContent(HttpContent inner, CallRecorder recorder, bool captureContent)
    {
        _inner = inner;
        _recorder = recorder;
        _captureContent = captureContent;
        foreach (var header in inner.Headers)
        {
            Headers.TryAddWithoutValidation(header.Key, header.Value);
        }
    }

    protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context)
    {
        return SerializeToStreamAsync(stream, context, CancellationToken.None);
    }

    protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context, CancellationToken cancellationToken)
    {
        var usageReader = new UsageReader(_inner.Headers.ContentType?.MediaType, _recorder, _captureContent);
        var innerStream = await _inner.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var observingStream = new ObservingStream(innerStream, _recorder, usageReader, _captureContent);
        await observingStream.CopyToAsync(stream, cancellationToken).ConfigureAwait(false);
    }

    protected override Task<Stream> CreateContentReadStreamAsync()
    {
        return CreateContentReadStreamAsync(CancellationToken.None);
    }

    protected override async Task<Stream> CreateContentReadStreamAsync(CancellationToken cancellationToken)
    {
        var usageReader = new UsageReader(_inner.Headers.ContentType?.MediaType, _recorder, _captureContent);
        var innerStream = await _inner.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        return new ObservingStream(innerStream, _recorder, usageReader, _captureContent);
    }

    protected override bool TryComputeLength(out long length)
    {
        if (_inner.Headers.ContentLength.HasValue)
        {
            length = _inner.Headers.ContentLength.Value;
            return true;
        }

        length = 0;
        return false;
    }

    protected override void Dispose(bool disposing)
    {
        // The base disposes the read stream first, which reports the usage seen so far.
        base.Dispose(disposing);
        if (disposing)
        {
            _recorder.Complete();
            _inner.Dispose();
        }
    }
}
