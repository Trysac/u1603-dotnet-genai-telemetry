using System.Text;
using System.Text.Json;

namespace Trysac.DotnetGenaiTelemetry;

/// <summary>
/// Reads response bytes incrementally and extracts usage information for JSON and SSE responses.
/// Only a bounded amount of data is kept in memory.
/// </summary>
internal sealed class UsageReader
{
    /// <summary>Maximum number of response bytes kept for JSON parsing and content capture.</summary>
    internal const int MaxBodyBytes = 1 << 20;

    /// <summary>Maximum length of a single SSE line kept while waiting for its terminating newline.</summary>
    private const int MaxPendingLineBytes = 64 * 1024;

    private readonly string _contentType;
    private readonly CallRecorder _recorder;
    private readonly bool _isJson;
    private readonly bool _isSse;
    private readonly bool _captureContent;
    private byte[] _body = Array.Empty<byte>();
    private int _bodyLength;
    private bool _bodyTruncated;
    private byte[] _pendingLine = Array.Empty<byte>();
    private int _pendingLineLength;
    private bool _lineOverflow;
    private bool _completed;
    private long? _inputTokens;
    private long? _outputTokens;

    /// <summary>Initializes a new instance of the <see cref="UsageReader"/> class.</summary>
    /// <param name="contentType">The response media type.</param>
    /// <param name="recorder">The recorder that receives the parsed usage.</param>
    /// <param name="captureContent">Whether the raw body should be kept for content capture.</param>
    public UsageReader(string? contentType, CallRecorder recorder, bool captureContent)
    {
        _contentType = contentType ?? "";
        _recorder = recorder;
        _captureContent = captureContent;
        _isJson = _contentType.StartsWith("application/json", StringComparison.OrdinalIgnoreCase);
        _isSse = _contentType.StartsWith("text/event-stream", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Processes a chunk of response bytes as it arrives.</summary>
    public void ProcessBytes(ReadOnlySpan<byte> data)
    {
        if (_completed || data.IsEmpty)
        {
            return;
        }

        if (_captureContent || _isJson)
        {
            AppendBody(data, MaxBodyBytes);
        }

        if (_isSse)
        {
            ProcessSseBytes(data);
        }
    }

    /// <summary>
    /// Marks the reader as complete, parses whatever is left (final SSE line or JSON body) and
    /// reports the last usage seen to the recorder.
    /// </summary>
    public void Complete()
    {
        if (_completed)
        {
            return;
        }

        _completed = true;
        if (_isSse)
        {
            if (!_lineOverflow && _pendingLineLength > 0)
            {
                ProcessSseLine(_pendingLine.AsSpan(0, _pendingLineLength));
            }

            _pendingLineLength = 0;
            _lineOverflow = false;
        }
        else if (_isJson && !_bodyTruncated)
        {
            TryParseJson(_body.AsMemory(0, _bodyLength));
        }

        _recorder.Usage(_inputTokens, _outputTokens);
    }

    /// <summary>Returns the captured content (the first <see cref="MaxBodyBytes"/> bytes) as a string.</summary>
    public string GetContent()
    {
        return _bodyLength == 0 ? string.Empty : Encoding.UTF8.GetString(_body, 0, _bodyLength);
    }

    private void AppendBody(ReadOnlySpan<byte> data, int limit)
    {
        if (_bodyTruncated)
        {
            return;
        }

        int remaining = limit - _bodyLength;
        if (data.Length > remaining)
        {
            data = data[..remaining];
            _bodyTruncated = true;
        }

        if (data.IsEmpty)
        {
            return;
        }

        int required = _bodyLength + data.Length;
        if (required > _body.Length)
        {
            Array.Resize(ref _body, Math.Max(_body.Length * 2, required));
        }

        data.CopyTo(_body.AsSpan(_bodyLength));
        _bodyLength = required;
    }

    private void ProcessSseBytes(ReadOnlySpan<byte> data)
    {
        foreach (byte value in data)
        {
            if (value == (byte)'\n')
            {
                if (!_lineOverflow)
                {
                    ProcessSseLine(_pendingLine.AsSpan(0, _pendingLineLength));
                }

                _pendingLineLength = 0;
                _lineOverflow = false;
                continue;
            }

            if (_lineOverflow)
            {
                continue;
            }

            if (_pendingLineLength == MaxPendingLineBytes)
            {
                // Hard cap on the pending line: drop the over-long line up to its terminator.
                _lineOverflow = true;
                _pendingLineLength = 0;
                continue;
            }

            AppendPendingLineByte(value);
        }
    }

    private void AppendPendingLineByte(byte value)
    {
        if (_pendingLineLength == _pendingLine.Length)
        {
            Array.Resize(ref _pendingLine, Math.Max(_pendingLine.Length * 2, 256));
        }

        _pendingLine[_pendingLineLength] = value;
        _pendingLineLength++;
    }

    private void ProcessSseLine(ReadOnlySpan<byte> line)
    {
        var text = Encoding.UTF8.GetString(line).Trim();
        if (!text.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var data = text[5..].Trim();
        if (data.Length == 0 || string.Equals(data, "[DONE]", StringComparison.Ordinal))
        {
            return;
        }

        TryParseJson(Encoding.UTF8.GetBytes(data));
    }

    private void TryParseJson(ReadOnlyMemory<byte> jsonBytes)
    {
        try
        {
            using var doc = JsonDocument.Parse(jsonBytes);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                return;
            }

            if (!doc.RootElement.TryGetProperty("usage", out var usageElement) || usageElement.ValueKind != JsonValueKind.Object)
            {
                return;
            }

            // A stream may report running totals, so a later count replaces an earlier one.
            _inputTokens = ReadCount(usageElement, "input_tokens", "prompt_tokens") ?? _inputTokens;
            _outputTokens = ReadCount(usageElement, "output_tokens", "completion_tokens") ?? _outputTokens;
        }
        catch (JsonException)
        {
            // Ignore what is not valid JSON.
        }
    }

    /// <summary>Reads a token count under either of its two names, or null when it is absent or not a count.</summary>
    private static long? ReadCount(JsonElement usage, string name, string otherName)
    {
        return ReadCount(usage, name) ?? ReadCount(usage, otherName);
    }

    private static long? ReadCount(JsonElement usage, string name)
    {
        return usage.TryGetProperty(name, out var element)
            && element.ValueKind == JsonValueKind.Number
            && element.TryGetInt64(out var count)
            && count >= 0
            ? count
            : null;
    }
}
