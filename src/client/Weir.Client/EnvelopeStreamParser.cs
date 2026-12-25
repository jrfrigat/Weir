using System.Buffers;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Weir.Client;

/// <summary>Receives the pieces of a WEIR response envelope as the parser completes them.</summary>
internal interface IEnvelopeRowSink
{
    /// <summary>Called when a result set (an inner array of <c>data</c>) begins.</summary>
    /// <param name="resultSetIndex">Zero-based index of the result set.</param>
    void ResultSetStarted(int resultSetIndex);

    /// <summary>Called with the exact bytes of one complete row object.</summary>
    /// <param name="json">The row's JSON object, valid only for the duration of the call.</param>
    /// <param name="resultSetIndex">Zero-based index of the result set the row belongs to.</param>
    void Row(ReadOnlySpan<byte> json, int resultSetIndex);

    /// <summary>Called when the envelope reports <c>truncated: true</c> after the rows.</summary>
    void Truncated();
}

/// <summary>
/// Reads a Weir response envelope out of a stream that is still arriving and reports each row the moment
/// its bytes are complete, which is what lets the streaming client methods hand data to a caller before
/// the gateway has finished writing the body.
/// <para>
/// The envelope is <c>{ "data": [[ {row}, ... ], ... ], ... }</c>, so the rows of interest are the objects
/// inside the inner arrays of <c>data</c>. Parsing is incremental: bytes are read into a pooled buffer
/// and the <see cref="Utf8JsonReader"/> backed by a <see cref="JsonReaderState"/> resumes across reads,
/// so a row split between two reads is kept whole. A complete row is located with <c>TrySkip</c> and
/// handed to the sink as a slice of the buffer - no <see cref="System.IO.MemoryStream"/> and no copy per
/// row - and a typed sink deserializes straight from that slice.
/// </para>
/// </summary>
internal sealed class EnvelopeStreamParser : IDisposable
{
    /// <summary>The initial rented buffer size.</summary>
    private const int InitialBufferSize = 64 * 1024;

    /// <summary>No top-level property is waiting for its value.</summary>
    private const int PropertyNone = 0;

    /// <summary>The top-level <c>data</c> property is waiting for its array value.</summary>
    private const int PropertyData = 1;

    /// <summary>The top-level <c>truncated</c> property is waiting for its boolean value.</summary>
    private const int PropertyTruncated = 2;

    /// <summary>The pooled buffer holding received bytes and the tail of an incomplete value.</summary>
    private byte[] _buffer;

    /// <summary>How many bytes of <see cref="_buffer"/> are live.</summary>
    private int _filled;

    /// <summary>The reader state carried across feeds (container stack included), so depth survives a split.</summary>
    private JsonReaderState _state;

    /// <summary>True once the <c>data</c> array has begun and until it ends.</summary>
    private bool _inData;

    /// <summary>The depth of the <c>data</c> array.</summary>
    private int _dataDepth = -1;

    /// <summary>The depth of a row object (an element of a result set); -1 until a set is seen.</summary>
    private int _rowDepth = -1;

    /// <summary>Index of the result set being read; -1 until the first one begins.</summary>
    private int _setIndex = -1;

    /// <summary>The top-level property whose value token is expected next, if any.</summary>
    private int _pendingProperty;

    /// <summary>Creates a parser with a buffer rented from the shared pool.</summary>
    public EnvelopeStreamParser() => _buffer = ArrayPool<byte>.Shared.Rent(InitialBufferSize);

    /// <inheritdoc />
    public void Dispose()
    {
        var buffer = _buffer;
        if (buffer.Length > 0)
        {
            _buffer = [];
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>Reads the next chunk from the response body and feeds it to the parser.</summary>
    /// <param name="body">The unbuffered response body.</param>
    /// <param name="sink">Receives the rows, result-set boundaries and the truncation flag.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>True when the body has ended and the final chunk has been parsed.</returns>
    /// <exception cref="JsonException">The body is not valid JSON or ended inside a value.</exception>
    public async ValueTask<bool> ReadAsync(Stream body, IEnvelopeRowSink sink, CancellationToken cancellationToken)
    {
        if (_filled == _buffer.Length)
        {
            Grow(_buffer.Length * 2);
        }

        var read = await body.ReadAsync(_buffer.AsMemory(_filled), cancellationToken).ConfigureAwait(false);
        if (read == 0)
        {
            Parse(isFinal: true, sink);
            return true;
        }

        _filled += read;
        Parse(isFinal: false, sink);
        return false;
    }

    /// <summary>
    /// Consumes every complete token in the buffer, reports complete rows and keeps the unconsumed tail
    /// for the next read.
    /// </summary>
    /// <param name="isFinal">True when no more bytes follow this buffer.</param>
    /// <param name="sink">Receives the rows, result-set boundaries and the truncation flag.</param>
    /// <exception cref="JsonException">A token or a row is malformed or incomplete in the final block.</exception>
    private void Parse(bool isFinal, IEnvelopeRowSink sink)
    {
        var reader = new Utf8JsonReader(_buffer.AsSpan(0, _filled), isFinal, _state);
        var consumed = 0;
        while (reader.Read())
        {
            // A row is skipped as one token so its bytes stay in the buffer untouched; TrySkip returning
            // false means the row continues in the next read, so the state and position stay before it.
            if (_inData && reader.TokenType == JsonTokenType.StartObject && reader.CurrentDepth == _rowDepth)
            {
                var start = (int)reader.TokenStartIndex;
                if (!reader.TrySkip())
                {
                    if (isFinal)
                    {
                        throw new JsonException("The streamed row is incomplete.");
                    }

                    break;
                }

                var end = (int)reader.BytesConsumed;
                sink.Row(_buffer.AsSpan(start, end - start), _setIndex);
                _state = reader.CurrentState;
                consumed = end;
                continue;
            }

            Track(ref reader, sink);
            _state = reader.CurrentState;
            consumed = (int)reader.BytesConsumed;
        }

        if (isFinal && consumed < _filled && _rowDepth >= 0 && _inData)
        {
            // A final read inside the data array that stopped before a complete row means the body was
            // cut short rather than being an envelope that merely has trailing whitespace.
            var tail = _buffer.AsSpan(consumed, _filled - consumed);
            if (!IsAsciiWhitespace(tail))
            {
                throw new JsonException("The streamed response ended inside a value.");
            }
        }

        var remaining = _filled - consumed;
        if (remaining > 0)
        {
            _buffer.AsSpan(consumed, remaining).CopyTo(_buffer);
        }

        _filled = remaining;
    }

    /// <summary>Whether a buffer tail consists only of JSON whitespace.</summary>
    /// <param name="tail">The unconsumed bytes.</param>
    /// <returns>True for spaces, tabs, CR and LF only.</returns>
    private static bool IsAsciiWhitespace(ReadOnlySpan<byte> tail)
    {
        foreach (var value in tail)
        {
            if (value is not ((byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n'))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Tracks the structure as tokens are consumed and reports boundaries and truncation.</summary>
    /// <param name="reader">The reader, positioned on the current token.</param>
    /// <param name="sink">Receives the reported events.</param>
    private void Track(ref Utf8JsonReader reader, IEnvelopeRowSink sink)
    {
        var token = reader.TokenType;
        if (token == JsonTokenType.PropertyName)
        {
            _pendingProperty = reader.CurrentDepth == 1
                ? reader.ValueTextEquals("data") ? PropertyData
                    : reader.ValueTextEquals("truncated") ? PropertyTruncated
                    : PropertyNone
                : PropertyNone;
            return;
        }

        var pending = _pendingProperty;
        _pendingProperty = PropertyNone;
        if (pending == PropertyData)
        {
            if (token == JsonTokenType.StartArray && !_inData)
            {
                _inData = true;
                _dataDepth = reader.CurrentDepth;
            }

            return;
        }

        if (pending == PropertyTruncated)
        {
            if (token == JsonTokenType.True)
            {
                sink.Truncated();
            }

            return;
        }

        if (!_inData)
        {
            return;
        }

        if (token == JsonTokenType.StartArray && reader.CurrentDepth == _dataDepth + 1)
        {
            _rowDepth = reader.CurrentDepth + 1;
            _setIndex++;
            sink.ResultSetStarted(_setIndex);
        }
        else if (token == JsonTokenType.EndArray && reader.CurrentDepth == _dataDepth)
        {
            // The data array is over: objects later in output or messages must not be taken for rows.
            _inData = false;
        }
    }

    /// <summary>Replaces the buffer with a larger pooled one, preserving the live bytes.</summary>
    /// <param name="minimum">The minimum requested capacity.</param>
    private void Grow(int minimum)
    {
        var larger = ArrayPool<byte>.Shared.Rent(minimum);
        _buffer.AsSpan(0, _filled).CopyTo(larger);
        ArrayPool<byte>.Shared.Return(_buffer);
        _buffer = larger;
    }
}

/// <summary>
/// Collects streamed rows as raw bytes for the event API. Each row is copied into an array of its exact
/// size because the caller may hold it after the parser reuses its buffer.
/// </summary>
internal sealed class StreamEventSink : IEnvelopeRowSink
{
    /// <summary>The events completed by the latest read; cleared before the next one.</summary>
    internal List<WeirStreamEvent> Events { get; } = [];

    /// <inheritdoc />
    public void ResultSetStarted(int resultSetIndex) =>
        Events.Add(new WeirStreamEvent(WeirStreamEventKind.ResultSetStarted, resultSetIndex, default));

    /// <inheritdoc />
    public void Row(ReadOnlySpan<byte> json, int resultSetIndex) =>
        Events.Add(new WeirStreamEvent(WeirStreamEventKind.Row, resultSetIndex, json.ToArray()));

    /// <inheritdoc />
    public void Truncated() =>
        Events.Add(new WeirStreamEvent(WeirStreamEventKind.Truncated, -1, default));
}

/// <summary>
/// Deserializes streamed rows into typed models straight from the parser's buffer slice, with no
/// intermediate copy and no JSON document.
/// </summary>
/// <typeparam name="T">The row model.</typeparam>
internal sealed class TypedRowSink<T> : IEnvelopeRowSink
{
    /// <summary>Reflection options used when the caller did not supply source-generated metadata.</summary>
    private readonly JsonSerializerOptions? _options;

    /// <summary>Source-generated metadata, when the caller supplied it.</summary>
    private readonly JsonTypeInfo<T>? _typeInfo;

    /// <summary>Creates a sink that deserializes with reflection and shared case-insensitive options.</summary>
    public TypedRowSink() => _options = WeirResultExtensions.RowOptions;

    /// <summary>Creates a sink that deserializes with source-generated metadata.</summary>
    /// <param name="typeInfo">The row metadata from a <see cref="System.Text.Json.Serialization.JsonSerializerContext"/>.</param>
    public TypedRowSink(JsonTypeInfo<T> typeInfo) => _typeInfo = typeInfo;

    /// <summary>The typed rows completed by the latest read; cleared before the next one.</summary>
    internal List<T> Rows { get; } = [];

    /// <summary>Whether the envelope reported <c>truncated: true</c>.</summary>
    internal bool IsTruncated { get; private set; }

    /// <inheritdoc />
    public void ResultSetStarted(int resultSetIndex)
    {
    }

    /// <inheritdoc />
    public void Row(ReadOnlySpan<byte> json, int resultSetIndex)
    {
        T? row;
        try
        {
            row = _typeInfo is not null
                ? JsonSerializer.Deserialize(json, _typeInfo)
                : JsonSerializer.Deserialize<T>(json, _options);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            throw new WeirApiException($"A streamed row could not be read as {typeof(T).Name}: {ex.Message}", ex);
        }

        if (row is not null)
        {
            Rows.Add(row);
        }
    }

    /// <inheritdoc />
    public void Truncated() => IsTruncated = true;
}
