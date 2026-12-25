using System.Buffers;
using System.Diagnostics;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Grpc.Core;
using Grpc.Net.Client;
using Weir.Host.Grpc;

namespace Weir.Sample.Client;

/// <summary>The data-plane front doors the sample CLI can call.</summary>
internal enum TransportKind
{
    /// <summary>HTTP/1.1 REST under <c>/api</c>.</summary>
    Http,

    /// <summary>gRPC over HTTP/2, service <c>weir.v1.WeirGateway</c>.</summary>
    Grpc,

    /// <summary>WebSocket session at <c>/ws</c>, one JSON request frame per call.</summary>
    WebSocket,
}

/// <summary>Parses transport names from the command line and environment, and formats their display names.</summary>
internal static class TransportNames
{
    /// <summary>Parses a transport name: <c>http</c>/<c>rest</c>, <c>grpc</c> or <c>ws</c>/<c>websocket</c>.</summary>
    /// <param name="value">The raw name, or null for the HTTP default.</param>
    /// <returns>The transport kind.</returns>
    /// <exception cref="WeirCliException">The name is not a known transport.</exception>
    public static TransportKind Parse(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        null or "" or "http" or "rest" => TransportKind.Http,
        "grpc" => TransportKind.Grpc,
        "ws" or "websocket" => TransportKind.WebSocket,
        _ => throw new WeirCliException($"Unknown transport '{value}'. Use http (or rest), grpc, or ws (or websocket)."),
    };

    /// <summary>Returns the lower-case display name for a transport.</summary>
    /// <param name="transport">The transport kind.</param>
    /// <returns>The display name.</returns>
    public static string Display(TransportKind transport) => transport switch
    {
        TransportKind.Grpc => "grpc",
        TransportKind.WebSocket => "ws",
        _ => "http",
    };
}

/// <summary>
/// Splits a route with an optional query string into the route path and decoded query values that
/// gRPC and WebSocket calls carry separately from the path.
/// </summary>
/// <param name="Route">The route beneath <c>/api</c>, without the query string or a leading slash.</param>
/// <param name="Query">Decoded query parameter values; empty when the route had no query string.</param>
internal readonly record struct RouteTarget(string Route, IReadOnlyDictionary<string, string> Query)
{
    /// <summary>Parses <paramref name="route"/>, accepting a leading slash and an optional query string.</summary>
    /// <param name="route">The route as typed on the command line, e.g. <c>products/by-id?id=1</c>.</param>
    /// <returns>The route path and query map.</returns>
    public static RouteTarget Parse(string route)
    {
        var trimmed = route.TrimStart('/');
        var question = trimmed.IndexOf('?', StringComparison.Ordinal);
        var query = new Dictionary<string, string>(StringComparer.Ordinal);
        if (question < 0)
        {
            return new RouteTarget(trimmed, query);
        }

        var path = trimmed[..question];
        var queryString = trimmed[(question + 1)..];
        foreach (var pair in queryString.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var equals = pair.IndexOf('=', StringComparison.Ordinal);
            var key = Decode(equals < 0 ? pair : pair[..equals]);
            var value = Decode(equals < 0 ? string.Empty : pair[(equals + 1)..]);
            if (key.Length > 0)
            {
                query[key] = value;
            }
        }

        return new RouteTarget(path, query);
    }

    /// <summary>Decodes one query component, treating '+' as a space.</summary>
    /// <param name="text">The raw component.</param>
    /// <returns>The decoded component.</returns>
    private static string Decode(string text) => Uri.UnescapeDataString(text.Replace('+', ' '));
}

/// <summary>One piece of a streamed response: a gRPC chunk, an HTTP read or a WebSocket fragment.</summary>
/// <param name="Number">One-based sequence number of the piece.</param>
/// <param name="Bytes">Size of this piece in bytes.</param>
/// <param name="TotalBytes">Total bytes received so far.</param>
/// <param name="AtMs">Milliseconds since the call started when the piece arrived.</param>
internal readonly record struct StreamChunk(int Number, int Bytes, long TotalBytes, double AtMs);

/// <summary>
/// The gRPC transport example: the generated <see cref="WeirGateway.WeirGatewayClient"/> from
/// <c>src/Weir.Host/Protos/weir.proto</c>, with the API key in call metadata and the envelope carried
/// as UTF-8 JSON bytes.
/// </summary>
internal sealed class GrpcGateway : IDisposable
{
    /// <summary>The underlying HTTP/2 channel.</summary>
    private readonly GrpcChannel _channel;

    /// <summary>The generated gateway client.</summary>
    private readonly WeirGateway.WeirGatewayClient _client;

    /// <summary>Per-call metadata carrying the API key.</summary>
    private readonly Metadata _metadata;

    /// <summary>Creates a gRPC gateway over a channel to <paramref name="address"/>.</summary>
    /// <param name="address">The gRPC address, TLS or cleartext HTTP/2.</param>
    /// <param name="apiKey">The API key sent as <c>x-api-key</c> metadata.</param>
    /// <exception cref="WeirCliException">The address is not an absolute URI.</exception>
    public GrpcGateway(string address, string apiKey)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out _))
        {
            throw new WeirCliException($"Invalid gRPC URL '{address}'.");
        }

        _channel = GrpcChannel.ForAddress(address);
        _client = new WeirGateway.WeirGatewayClient(_channel);
        _metadata = new Metadata { { "x-api-key", apiKey } };
    }

    /// <summary>Calls an endpoint with the unary <c>Invoke</c> RPC and returns the envelope JSON.</summary>
    /// <param name="route">The route, optionally with a query string.</param>
    /// <param name="method">The HTTP method the endpoint is registered under.</param>
    /// <param name="body">The JSON object body, or null for none.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The JSON envelope as text.</returns>
    public async Task<string> InvokeAsync(
        string route, string method, string? body, CancellationToken cancellationToken)
    {
        var reply = await _client.InvokeAsync(BuildRequest(route, method, body), _metadata,
            cancellationToken: cancellationToken);
        return reply.Envelope.ToStringUtf8();
    }

    /// <summary>
    /// Calls an endpoint with the server-streaming <c>InvokeStream</c> RPC and concatenates the chunks.
    /// </summary>
    /// <param name="route">The route, optionally with a query string.</param>
    /// <param name="method">The HTTP method the endpoint is registered under.</param>
    /// <param name="body">The JSON object body, or null for none.</param>
    /// <param name="onChunk">Callback invoked for each chunk as it arrives, or null.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The envelope JSON reassembled from all chunks.</returns>
    public async Task<string> InvokeStreamAsync(
        string route,
        string method,
        string? body,
        Action<StreamChunk>? onChunk,
        CancellationToken cancellationToken)
    {
        using var call = _client.InvokeStream(BuildRequest(route, method, body), _metadata,
            cancellationToken: cancellationToken);
        using var buffer = new MemoryStream();
        var clock = Stopwatch.StartNew();
        var number = 0;
        long total = 0;
        while (await call.ResponseStream.MoveNext(cancellationToken))
        {
            var data = call.ResponseStream.Current.Data;
            number++;
            total += data.Length;
            buffer.Write(data.Span);
            onChunk?.Invoke(new StreamChunk(number, data.Length, total, clock.Elapsed.TotalMilliseconds));
        }

        return Encoding.UTF8.GetString(buffer.GetBuffer(), 0, checked((int)buffer.Length));
    }

    /// <inheritdoc />
    public void Dispose() => _channel.Dispose();

    /// <summary>Builds the protobuf request from the CLI's route, method and body.</summary>
    /// <param name="route">The route, optionally with a query string.</param>
    /// <param name="method">The HTTP method.</param>
    /// <param name="body">The JSON object body, or null.</param>
    /// <returns>The request message.</returns>
    private static InvokeRequest BuildRequest(string route, string method, string? body)
    {
        var target = RouteTarget.Parse(route);
        var request = new InvokeRequest
        {
            Route = target.Route,
            Method = method,
            Body = body ?? string.Empty,
        };
        foreach (var (name, value) in target.Query)
        {
            request.Query.Add(name, value);
        }

        return request;
    }
}

/// <summary>
/// The WebSocket transport example: one authenticated session at <c>/ws</c>, reused across calls, with
/// one JSON request frame per call and one JSON reply frame read back as it arrives.
/// </summary>
internal sealed class WebSocketGateway : IDisposable
{
    /// <summary>The WebSocket endpoint URL, including <c>/ws</c>.</summary>
    private readonly string _url;

    /// <summary>The API key sent on the handshake.</summary>
    private readonly string _apiKey;

    /// <summary>The open session, created lazily and discarded on failure or close.</summary>
    private ClientWebSocket? _socket;

    /// <summary>Correlation id for the next request frame.</summary>
    private int _nextId;

    /// <summary>Creates a gateway wrapper; the connection opens on the first call.</summary>
    /// <param name="url">The WebSocket endpoint URL, <c>ws://...</c> or <c>wss://...</c>.</param>
    /// <param name="apiKey">The API key sent as the <c>X-Api-Key</c> handshake header.</param>
    public WebSocketGateway(string url, string apiKey)
    {
        _url = url;
        _apiKey = apiKey;
    }

    /// <summary>
    /// Sends one request frame and reads its reply frame, invoking <paramref name="onChunk"/> for each
    /// received fragment when supplied.
    /// </summary>
    /// <param name="route">The route, optionally with a query string.</param>
    /// <param name="method">The HTTP method the endpoint is registered under.</param>
    /// <param name="body">The JSON object body, or null for none.</param>
    /// <param name="onChunk">Callback invoked for each received fragment, or null.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The reply frame as JSON text.</returns>
    /// <exception cref="WeirCliException">The server closed the session instead of sending a reply.</exception>
    public async Task<string> CallAsync(
        string route,
        string method,
        string? body,
        Action<StreamChunk>? onChunk,
        CancellationToken cancellationToken)
    {
        var socket = await EnsureConnectedAsync(cancellationToken);
        var target = RouteTarget.Parse(route);
        var frame = BuildFrame(Interlocked.Increment(ref _nextId), target, method, body);
        try
        {
            await socket.SendAsync(frame, WebSocketMessageType.Text, endOfMessage: true, cancellationToken);
            var clock = Stopwatch.StartNew();
            var buffer = new byte[16 * 1024];
            using var message = new MemoryStream();
            var number = 0;
            long total = 0;
            while (true)
            {
                var result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), cancellationToken);
                if (result.MessageType == WebSocketMessageType.Close)
                {
                    var status = result.CloseStatus;
                    var description = result.CloseStatusDescription;
                    Reset();
                    throw new WeirCliException($"WebSocket session closed: {status} {description}".Trim());
                }

                number++;
                total += result.Count;
                message.Write(buffer, 0, result.Count);
                onChunk?.Invoke(new StreamChunk(number, result.Count, total, clock.Elapsed.TotalMilliseconds));
                if (result.EndOfMessage)
                {
                    break;
                }
            }

            return Encoding.UTF8.GetString(message.GetBuffer(), 0, checked((int)message.Length));
        }
        catch (WebSocketException)
        {
            Reset();
            throw;
        }
    }

    /// <inheritdoc />
    public void Dispose() => Reset();

    /// <summary>Returns the open session, connecting (and authenticating) on first use.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The open socket.</returns>
    private async Task<ClientWebSocket> EnsureConnectedAsync(CancellationToken cancellationToken)
    {
        if (_socket is { State: WebSocketState.Open } open)
        {
            return open;
        }

        Reset();
        var socket = new ClientWebSocket();
        socket.Options.SetRequestHeader("X-Api-Key", _apiKey);
        try
        {
            await socket.ConnectAsync(new Uri(_url), cancellationToken);
        }
        catch
        {
            socket.Dispose();
            throw;
        }

        _socket = socket;
        return socket;
    }

    /// <summary>Drops the current socket so the next call reconnects.</summary>
    private void Reset()
    {
        _socket?.Dispose();
        _socket = null;
    }

    /// <summary>Serializes one request frame, omitting an absent body or an empty query map.</summary>
    /// <param name="id">Correlation id echoed back in the reply.</param>
    /// <param name="target">The parsed route and query.</param>
    /// <param name="method">The HTTP method.</param>
    /// <param name="body">The JSON object body, or null.</param>
    /// <returns>The UTF-8 JSON frame.</returns>
    private static ReadOnlyMemory<byte> BuildFrame(int id, RouteTarget target, string method, string? body)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteNumber("id", id);
            writer.WriteString("route", target.Route);
            writer.WriteString("method", method);
            if (!string.IsNullOrWhiteSpace(body))
            {
                writer.WritePropertyName("body");
                writer.WriteRawValue(body);
            }

            if (target.Query.Count > 0)
            {
                writer.WriteStartObject("query");
                foreach (var (name, value) in target.Query)
                {
                    writer.WriteString(name, value);
                }

                writer.WriteEndObject();
            }

            writer.WriteEndObject();
        }

        return buffer.WrittenMemory;
    }
}

/// <summary>
/// The raw HTTP streaming example: sends one request with <see cref="HttpCompletionOption.ResponseHeadersRead"/>
/// and reads the response body as bytes arrive, so a streamed envelope can be observed chunk by chunk.
/// </summary>
internal static class HttpRawGateway
{
    /// <summary>Sends one HTTP call and reads the response body as it arrives.</summary>
    /// <param name="session">The active session, whose HTTP client carries the base address and key.</param>
    /// <param name="route">The route beneath <c>/api</c>, with its query string when present.</param>
    /// <param name="method">The HTTP method.</param>
    /// <param name="body">The JSON object body, or null for none.</param>
    /// <param name="onChunk">Callback invoked for each body read, or null.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The status code and the response body text.</returns>
    public static async Task<(int Status, string Body)> SendAsync(
        Session session,
        string route,
        string method,
        string? body,
        Action<StreamChunk>? onChunk,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), Session.Api(route));
        if (body is not null)
        {
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        }

        using var response = await session.Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        await using var responseBody = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var buffer = new MemoryStream();
        var bytes = new byte[64 * 1024];
        var clock = Stopwatch.StartNew();
        var number = 0;
        long total = 0;
        int read;
        while ((read = await responseBody.ReadAsync(bytes, cancellationToken)) > 0)
        {
            number++;
            total += read;
            buffer.Write(bytes, 0, read);
            onChunk?.Invoke(new StreamChunk(number, read, total, clock.Elapsed.TotalMilliseconds));
        }

        return ((int)response.StatusCode, Encoding.UTF8.GetString(buffer.GetBuffer(), 0, checked((int)buffer.Length)));
    }
}
