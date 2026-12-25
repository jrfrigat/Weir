using System.Globalization;
using System.Net.WebSockets;
using System.Text.Json;
using Grpc.Core;
using Spectre.Console;

namespace Weir.Sample.Client;

/// <summary>The <c>list</c> command: GET <c>/api/widgets</c> and render the rows as a table.</summary>
internal static class ListCommand
{
    /// <summary>Runs the command.</summary>
    /// <param name="session">The active session.</param>
    /// <param name="args">The command arguments (unused).</param>
    /// <returns>The process exit code.</returns>
    public static async Task<int> RunAsync(Session session, CliArgs args)
    {
        _ = args;

        // A read that only needs rows goes through the package's typed helper, with JsonElement as the
        // model: the sample stays schema-agnostic and still exercises the typed path.
        var rows = await Gateway.TryAsync(() => session.Client.GetListAsync<JsonElement>(Session.Api("widgets")));
        if (rows is null)
        {
            return 1;
        }

        if (rows.Count == 0)
        {
            AnsiConsole.MarkupLine("[yellow]No widgets yet.[/] Create one: [bold]create <name> <price>[/]");
            return 0;
        }

        var table = new Table { Border = TableBorder.Rounded };
        table.AddColumn("Id");
        table.AddColumn("Name");
        table.AddColumn(new TableColumn("Price").RightAligned());
        table.AddColumn("CreatedAt");
        foreach (var row in rows)
        {
            table.AddRow(
                Markup.Escape(Output.Field(row, "Id")),
                Markup.Escape(Output.Field(row, "Name")),
                Markup.Escape(Output.Field(row, "Price")),
                Markup.Escape(Output.Field(row, "CreatedAt")));
        }

        AnsiConsole.Write(table);
        AnsiConsole.MarkupLine($"[grey]{Fmt.N0(rows.Count)} widget(s).[/]");
        return 0;
    }
}

/// <summary>The <c>get</c> command: GET <c>/api/widgets/by-id?id=N</c> and render the single row.</summary>
internal static class GetCommand
{
    /// <summary>Runs the command.</summary>
    /// <param name="session">The active session.</param>
    /// <param name="args">The command arguments (positional id).</param>
    /// <returns>The process exit code.</returns>
    public static async Task<int> RunAsync(Session session, CliArgs args)
    {
        var idText = args.Positional(0) ?? throw new WeirCliException("Usage: get <id>");
        if (!int.TryParse(idText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id))
        {
            throw new WeirCliException($"'{idText}' is not a valid id.");
        }

        // The envelope, not the typed single-row helper: an empty set and a refused call both read as null
        // there, and "not found" deserves its own message.
        var result = await Gateway.TryAsync(() => session.Client.GetAsync(Session.Api($"widgets/by-id?id={id}")));
        if (result is null)
        {
            return 1;
        }

        if (result.Data.Count == 0 || result.Data[0].Count == 0)
        {
            AnsiConsole.MarkupLine($"[yellow]Widget {id} not found.[/]");
            return 0;
        }

        Output.KeyValues(result.Data[0][0], $"widget {id}");
        return 0;
    }
}

/// <summary>The <c>create</c> command: POST <c>/api/widgets</c> and report the new id (output parameter).</summary>
internal static class CreateCommand
{
    /// <summary>Runs the command.</summary>
    /// <param name="session">The active session.</param>
    /// <param name="args">The command arguments (positional name and price).</param>
    /// <returns>The process exit code.</returns>
    public static async Task<int> RunAsync(Session session, CliArgs args)
    {
        var name = args.Positional(0) ?? throw new WeirCliException("Usage: create <name> <price>");
        var priceText = args.Positional(1) ?? throw new WeirCliException("Usage: create <name> <price>");
        if (!decimal.TryParse(priceText, NumberStyles.Number, CultureInfo.InvariantCulture, out var price))
        {
            throw new WeirCliException($"'{priceText}' is not a valid price.");
        }

        var result = await Gateway.TryAsync(() => session.Client.PostAsync(Session.Api("widgets"), new { name, price }));
        if (result is null)
        {
            return 1;
        }

        var newId = Output.OutputField(result, "newId") ?? "(none)";
        AnsiConsole.MarkupLine($"[green]Created[/] widget [bold]{Markup.Escape(name)}[/] -> newId=[bold]{Markup.Escape(newId)}[/]");
        return 0;
    }
}

/// <summary>The <c>import</c> command: bulk-insert widgets through a table-valued parameter.</summary>
internal static class ImportCommand
{
    /// <summary>Runs the command.</summary>
    /// <param name="session">The active session.</param>
    /// <param name="args">The command arguments (repeatable --item Name:Price).</param>
    /// <returns>The process exit code.</returns>
    public static async Task<int> RunAsync(Session session, CliArgs args)
    {
        var items = args.Options("-i", "--item");
        if (items.Count == 0)
        {
            throw new WeirCliException("Provide at least one --item \"Name:Price\" (repeatable), e.g. --item Nut:0.25 --item Washer:0.10");
        }

        var rows = new List<object>(items.Count);
        foreach (var item in items)
        {
            var separator = item.LastIndexOf(':');
            if (separator <= 0 || separator == item.Length - 1)
            {
                throw new WeirCliException($"Bad --item '{item}'. Use Name:Price, e.g. Nut:0.25");
            }

            if (!decimal.TryParse(item[(separator + 1)..], NumberStyles.Number, CultureInfo.InvariantCulture, out var itemPrice))
            {
                throw new WeirCliException($"Bad price in --item '{item}'.");
            }

            rows.Add(new { Name = item[..separator], Price = itemPrice });
        }

        var result = await Gateway.TryAsync(
            () => session.Client.PostAsync(Session.Api("widgets/import"), new { items = rows }));
        if (result is null)
        {
            return 1;
        }

        var imported = result.Data.Count > 0 && result.Data[0].Count > 0
            ? Output.Field(result.Data[0][0], "Imported")
            : Fmt.N0(rows.Count);
        AnsiConsole.MarkupLine($"[green]Imported[/] [bold]{Markup.Escape(imported)}[/] widget(s).");
        return 0;
    }
}

/// <summary>
/// The <c>call</c> command: call any route over HTTP, gRPC or WebSocket with an optional body and print
/// the response. HTTP uses the shipped package client; gRPC and WebSocket show the same call through their
/// contracts. <c>--stream</c> observes chunks or fragments as they arrive.
/// </summary>
internal static class CallCommand
{
    /// <summary>Runs the command.</summary>
    /// <param name="session">The active session.</param>
    /// <param name="args">The command arguments (positional route; -X method; -b body or -f file;
    /// -T transport; --stream).</param>
    /// <returns>The process exit code.</returns>
    public static async Task<int> RunAsync(Session session, CliArgs args)
    {
        var route = args.Positional(0)
            ?? throw new WeirCliException("Usage: call <route> [-X METHOD] [-b JSON | -f FILE] [-T http|grpc|ws] [--stream]");
        var method = (args.Option("-X", "--method") ?? "GET").ToUpperInvariant();
        var body = await ResolveBodyAsync(args);

        // The HTTP package takes parameters as an object and the body arrives as JSON text: parsing it
        // first keeps it an object. gRPC and WebSocket carry the object text themselves.
        var parameters = Gateway.ParseBody(body);
        var rawBody = parameters?.GetRawText();
        var transport = args.Option("-T", "--transport") is { } name
            ? TransportNames.Parse(name)
            : session.Transport;
        var stream = args.Flag("--stream");
        Action<StreamChunk>? onChunk = stream ? PrintChunk : null;

        return transport switch
        {
            TransportKind.Grpc => await CallGrpcAsync(session, route, method, rawBody, stream, onChunk),
            TransportKind.WebSocket => await CallWebSocketAsync(session, route, method, rawBody, onChunk),
            _ => await CallHttpAsync(session, route, method, parameters, rawBody, stream, onChunk),
        };
    }

    /// <summary>Reads the body from <c>-b/--body</c> or the file named by <c>-f/--body-file</c>.</summary>
    /// <param name="args">The command arguments.</param>
    /// <returns>The body text, or null when none was supplied.</returns>
    /// <exception cref="WeirCliException">The body file does not exist.</exception>
    private static async Task<string?> ResolveBodyAsync(CliArgs args)
    {
        var bodyFile = args.Option("-f", "--body-file");
        if (bodyFile is null)
        {
            return args.Option("-b", "--body");
        }

        if (!File.Exists(bodyFile))
        {
            throw new WeirCliException($"Body file not found: {bodyFile}");
        }

        return await File.ReadAllTextAsync(bodyFile, CancellationToken.None);
    }

    /// <summary>Calls the route over HTTP; with <c>--stream</c> reads the body bytes as they arrive.</summary>
    /// <param name="session">The active session.</param>
    /// <param name="route">The route with its query string.</param>
    /// <param name="method">The HTTP method.</param>
    /// <param name="parameters">Parsed JSON body parameters, or null.</param>
    /// <param name="rawBody">The body text, or null.</param>
    /// <param name="stream">Whether to stream the response body with raw HttpClient.</param>
    /// <param name="onChunk">Chunk callback for streaming mode.</param>
    /// <returns>The process exit code.</returns>
    private static async Task<int> CallHttpAsync(
        Session session,
        string route,
        string method,
        JsonElement? parameters,
        string? rawBody,
        bool stream,
        Action<StreamChunk>? onChunk)
    {
        if (!stream)
        {
            var result = await Gateway.TryAsync(
                () => Gateway.SendAsync(session.Client, method, Session.Api(route), parameters));
            if (result is null)
            {
                return 1;
            }

            Output.Envelope(result);
            return 0;
        }

        var (status, body) = await HttpRawGateway.SendAsync(
            session, route, method, rawBody, onChunk, CancellationToken.None);
        if (status >= 400)
        {
            return PrintProblemBody(body, status, "HTTP");
        }

        Output.RawEnvelope(body);
        return 0;
    }

    /// <summary>Calls the route over gRPC, with <c>InvokeStream</c> when <paramref name="stream"/> is set.</summary>
    /// <param name="session">The active session.</param>
    /// <param name="route">The route with its optional query string.</param>
    /// <param name="method">The HTTP method the endpoint is registered under.</param>
    /// <param name="rawBody">The JSON object body, or null.</param>
    /// <param name="stream">Whether to call the server-streaming RPC.</param>
    /// <param name="onChunk">Chunk callback for streaming mode.</param>
    /// <returns>The process exit code.</returns>
    private static async Task<int> CallGrpcAsync(
        Session session,
        string route,
        string method,
        string? rawBody,
        bool stream,
        Action<StreamChunk>? onChunk)
    {
        try
        {
            var envelope = stream
                ? await session.Grpc.InvokeStreamAsync(route, method, rawBody, onChunk, CancellationToken.None)
                : await session.Grpc.InvokeAsync(route, method, rawBody, CancellationToken.None);
            Output.RawEnvelope(envelope);
            return 0;
        }
        catch (RpcException ex)
        {
            AnsiConsole.MarkupLine($"[red]gRPC {Markup.Escape(ex.StatusCode.ToString())}[/] - {Markup.Escape(ex.Status.Detail)}");
            return 1;
        }
    }

    /// <summary>Calls the route over one reused WebSocket session and prints the reply frame.</summary>
    /// <param name="session">The active session.</param>
    /// <param name="route">The route with its optional query string.</param>
    /// <param name="method">The HTTP method the endpoint is registered under.</param>
    /// <param name="rawBody">The JSON object body, or null.</param>
    /// <param name="onChunk">Fragment callback when the user asked to observe arrival.</param>
    /// <returns>The process exit code.</returns>
    private static async Task<int> CallWebSocketAsync(
        Session session,
        string route,
        string method,
        string? rawBody,
        Action<StreamChunk>? onChunk)
    {
        try
        {
            var frame = await session.WebSocket.CallAsync(route, method, rawBody, onChunk, CancellationToken.None);
            return PrintWebSocketFrame(frame);
        }
        catch (WebSocketException ex)
        {
            AnsiConsole.MarkupLine($"[red]WebSocket error:[/] {Markup.Escape(ex.Message)}");
            return 1;
        }
        catch (WeirCliException ex)
        {
            AnsiConsole.MarkupLine($"[red]{Markup.Escape(ex.Message)}[/]");
            return 1;
        }
    }

    /// <summary>Prints a WebSocket reply frame, turning an error frame into a clean refusal.</summary>
    /// <param name="frame">The reply frame text.</param>
    /// <returns>The process exit code.</returns>
    private static int PrintWebSocketFrame(string frame)
    {
        try
        {
            using var document = JsonDocument.Parse(frame);
            var root = document.RootElement;
            if (root.TryGetProperty("status", out var statusElement) &&
                statusElement.TryGetInt32(out var status) && status >= 400)
            {
                return PrintProblemBody(frame, status, "WebSocket");
            }

            Output.RawEnvelope(frame, "WebSocket frame");
            return 0;
        }
        catch (JsonException)
        {
            AnsiConsole.MarkupLine("[red]WebSocket reply is not valid JSON.[/]");
            AnsiConsole.WriteLine(Markup.Escape(frame));
            return 1;
        }
    }

    /// <summary>Extracts title/detail from an error frame or problem JSON and prints it.</summary>
    /// <param name="json">The error body or frame text.</param>
    /// <param name="status">The status code.</param>
    /// <param name="label">Transport label.</param>
    /// <returns>The process exit code (1).</returns>
    private static int PrintProblemBody(string json, int status, string label)
    {
        string? title = null;
        string? detail = null;
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            var error = root.ValueKind == JsonValueKind.Object &&
                root.TryGetProperty("error", out var inner) && inner.ValueKind == JsonValueKind.Object
                ? inner
                : root;
            if (error.ValueKind == JsonValueKind.Object)
            {
                title = error.TryGetProperty("title", out var titleElement) ? titleElement.GetString() : null;
                detail = error.TryGetProperty("detail", out var detailElement) ? detailElement.GetString() : null;
            }
        }
        catch (JsonException)
        {
            detail = json;
        }

        return Output.Problem(status, title, detail, label);
    }

    /// <summary>Prints one streamed chunk or fragment as it arrives.</summary>
    /// <param name="chunk">The chunk metadata.</param>
    private static void PrintChunk(StreamChunk chunk) =>
        AnsiConsole.MarkupLine(
            $"[grey]chunk {chunk.Number}: {Fmt.Bytes(chunk.Bytes)} at {Fmt.N0((long)chunk.AtMs)} ms (total {Fmt.Bytes(chunk.TotalBytes)})[/]");
}
