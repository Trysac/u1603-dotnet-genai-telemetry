namespace Trysac.DotnetGenaiTelemetry;

/// <summary>Read-only stream wrapper that observes reads, reports first token and usage, and completes/fails the recorder.</summary>
internal sealed class ObservingStream : Stream
{
    private readonly Stream _inner;
    private readonly CallRecorder _recorder;
    private readonly UsageReader _usageReader;
    private readonly bool _captureContent;
    private bool _firstRead = true;
    private bool _finished;
    private bool _disposed;

    public ObservingStream(Stream inner, CallRecorder recorder, UsageReader usageReader, bool captureContent)
    {
        _inner = inner;
        _recorder = recorder;
        _usageReader = usageReader;
        _captureContent = captureContent;
    }

    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override void Flush()
    {
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        return Read(buffer.AsSpan(offset, count));
    }

    public override int Read(Span<byte> buffer)
    {
        int read;
        try
        {
            read = _inner.Read(buffer);
        }
        catch (Exception error)
        {
            FailAndComplete(error);
            throw;
        }

        return AfterRead(buffer[..read], buffer.Length);
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        return ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        int read;
        try
        {
            read = await _inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception error)
        {
            FailAndComplete(error);
            throw;
        }

        return AfterRead(buffer.Span[..read], buffer.Length);
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        throw new NotSupportedException();
    }

    public override void SetLength(long value)
    {
        throw new NotSupportedException();
    }

    public override void Write(byte[] buffer, int offset, int count)
    {
        throw new NotSupportedException();
    }

    private int AfterRead(ReadOnlySpan<byte> data, int requested)
    {
        if (!data.IsEmpty)
        {
            _usageReader.ProcessBytes(data);
            if (_firstRead)
            {
                _firstRead = false;
                _recorder.FirstToken();
            }
        }
        else if (requested > 0)
        {
            // Zero bytes mean the end of the stream, unless zero were asked for.
            CompleteStream();
        }

        return data.Length;
    }

    private void CompleteStream()
    {
        if (_finished)
        {
            return;
        }

        _finished = true;
        _usageReader.Complete();
        if (_captureContent)
        {
            _recorder.Content(_usageReader.GetContent(), GenAiConventions.EventCompletionContent);
        }

        _recorder.Complete();
    }

    private void FailAndComplete(Exception error)
    {
        _finished = true;
        _usageReader.Complete();
        _recorder.Fail(error is OperationCanceledException
            ? GenAiConventions.ErrorTypeCancelled
            : GenAiConventions.ErrorTypeStreamInterrupted);
        _recorder.Complete();
    }

    protected override void Dispose(bool disposing)
    {
        if (!_disposed)
        {
            if (disposing)
            {
                if (!_finished)
                {
                    CompleteStream();
                }

                _inner.Dispose();
            }

            _disposed = true;
        }

        base.Dispose(disposing);
    }
}
