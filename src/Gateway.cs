using System.Net.Http;
using System.Net.WebSockets;
using System.Text.Json;

namespace AlfredConnector;

internal static class Gateway
{
    private static readonly HttpMessageInvoker Transport = new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        UseProxy = false,
        ConnectTimeout = TimeSpan.FromSeconds(10)
    });

    public static async Task Open(ClientWebSocket socket, Settings settings, CancellationToken token)
    {
        socket.Options.SetRequestHeader("CF-Access-Client-Id", settings.ClientId);
        socket.Options.SetRequestHeader("CF-Access-Client-Secret", settings.ClientSecret);
        socket.Options.SetRequestHeader("Origin", "https://" + settings.Host);
        socket.Options.KeepAliveInterval = TimeSpan.FromSeconds(30);
        socket.Options.KeepAliveTimeout = TimeSpan.FromSeconds(30);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        await socket.ConnectAsync(new Uri($"wss://{settings.Host}/"), Transport, timeout.Token);
    }

    public static async Task<int> Probe(Settings settings)
    {
        using var socket = new ClientWebSocket();
        socket.Options.CollectHttpResponseDetails = true;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        try
        {
            await Open(socket, settings, timeout.Token);
            var buffer = new byte[16384];
            int n = 0;
            ValueWebSocketReceiveResult message;
            do
            {
                message = await socket.ReceiveAsync(buffer.AsMemory(n), timeout.Token);
                n += message.Count;
                if (message.MessageType != WebSocketMessageType.Text || n >= buffer.Length) return 4;
            } while (!message.EndOfMessage);
            using var json = JsonDocument.Parse(buffer.AsMemory(0, n));
            return json.RootElement.ValueKind == JsonValueKind.Object &&
                   json.RootElement.TryGetProperty("event", out var ev) &&
                   ev.ValueKind == JsonValueKind.String && ev.GetString() == "connect.challenge" ? 0 : 4;
        }
        catch (JsonException) { return 4; }
        catch (OperationCanceledException) { return 6; }
        catch (Exception e) when (e is WebSocketException or HttpRequestException or IOException)
        {
            return (int)socket.HttpStatusCode >= 300 ? (int)socket.HttpStatusCode : 5;
        }
    }
}
