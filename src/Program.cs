using System.Net;
using System.Net.Http;
using System.Net.WebSockets;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace AlfredConnector;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args is ["--configure"]) return SetupDialog.Configure();
        if (args is not ([] or ["--probe"])) return 2;
        Settings settings;
        try { settings = Settings.Load(Settings.FileName); }
        catch (Exception e) when (Settings.IsStorageError(e)) { return 3; }

        if (args is ["--probe"]) return Gateway.Probe(settings).GetAwaiter().GetResult();
        using var app = CreateServer(settings);
        try { app.Run(); }
        catch (IOException) { return 7; }
        return 0;
    }

    internal static WebApplication CreateServer(Settings settings)
    {
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions
        {
            ContentRootPath = AppContext.BaseDirectory
        });
        // No extra listeners from appsettings.json or ASPNETCORE_*.
        builder.Configuration.Sources.Clear();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(server =>
        {
            server.Listen(IPAddress.Loopback, settings.Port);
            server.AddServerHeader = false;
            server.Limits.MaxConcurrentConnections = 24;
            server.Limits.MaxConcurrentUpgradedConnections = 12;
            server.Limits.RequestHeadersTimeout = TimeSpan.FromSeconds(5);
        });
        var app = builder.Build();
        app.UseWebSockets();
        app.Run(ctx => Connect(ctx, settings));
        return app;
    }

    private static async Task Connect(HttpContext ctx, Settings settings)
    {
        var req = ctx.Request;
        string authority = $"127.0.0.1:{settings.Port}";
        if (!ctx.WebSockets.IsWebSocketRequest || req.Host.Value != authority ||
            req.Path != "/" || req.QueryString.HasValue || req.Headers.Origin != "http://" + authority ||
            !Companion.IsClient(settings.Mode, ctx.Connection.RemotePort, settings.Port))
        {
            ctx.Response.StatusCode = 403;
            return;
        }

        using var remote = new ClientWebSocket();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ctx.RequestAborted);
        try
        {
            await Gateway.Open(remote, settings, stop.Token);
            using var local = await ctx.WebSockets.AcceptWebSocketAsync();
            var upstream = Relay(local, remote, stop.Token);
            var downstream = Relay(remote, local, stop.Token);
            var first = await Task.WhenAny(upstream, downstream);
            if (first.IsFaulted) stop.Cancel();
            else stop.CancelAfter(TimeSpan.FromSeconds(3));
            await Task.WhenAll(upstream, downstream);
        }
        catch (Exception e) when (e is WebSocketException or HttpRequestException or IOException or OperationCanceledException)
        {
            if (!ctx.Response.HasStarted) ctx.Response.StatusCode = 502;
            else ctx.Abort();
        }
    }

    private static async Task Relay(WebSocket from, WebSocket to, CancellationToken token)
    {
        var data = new byte[32768].AsMemory();
        while (true)
        {
            var frame = await from.ReceiveAsync(data, token);
            if (frame.MessageType == WebSocketMessageType.Close)
            {
                await to.CloseOutputAsync(from.CloseStatus ?? WebSocketCloseStatus.NormalClosure,
                    from.CloseStatusDescription, token);
                return;
            }
            await to.SendAsync(data[..frame.Count], frame.MessageType, frame.EndOfMessage, token);
        }
    }
}
