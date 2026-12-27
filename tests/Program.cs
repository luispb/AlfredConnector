using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using AlfredConnector;
using Connector = AlfredConnector.Program;

static Settings Sample(string host = "gateway.example.org", int port = 28443, CompanionMode mode = CompanionMode.Store) =>
    new()
    {
        Host = host, Port = port, Mode = mode,
        ClientId = new string('x', 24) + ".access",
        ClientSecret = new string('0', 64)
    };

static void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

foreach (string invalid in new[] { "", "localhost", "127.0.0.1", "https://example.org", "user@example.org",
    "example.org:443", "example.org/path", "example.org?x", "example.org#test", "a..org", "a.org\r\n" })
    Check(Sample(invalid).ValidationError() != null, "Invalid gateway accepted");
Check(Sample(mode: default).ValidationError() != null, "No Companion selected");
Check(Sample(port: 0).ValidationError() != null && Sample(port: 65536).ValidationError() != null, "Invalid port");

var temp = Directory.CreateTempSubdirectory("AlfredConnector-tests-");
try
{
    var path = Path.Combine(temp.FullName, "test.dpapi");
    foreach (var mode in new[] { CompanionMode.Direct, CompanionMode.Store })
    {
        var expected = Sample(mode: mode);
        expected.Save(path);
        var loaded = Settings.Load(path);
        Check(loaded.Host == expected.Host && loaded.Mode == mode && loaded.Port == expected.Port &&
            loaded.ClientId == expected.ClientId && loaded.ClientSecret == expected.ClientSecret, "DPAPI round-trip");
    }
    try
    {
        Sample("other.example.org/path").Save(path);
        throw new InvalidOperationException("Invalid replacement saved");
    }
    catch (InvalidDataException) { }
    Check(Settings.Load(path).Host == Sample().Host, "Invalid replacement changed the saved destination");
}
finally { temp.Delete(recursive: true); }

const string exe = "OpenClaw.Tray.WinUI.exe";
const string family = "OpenClawFoundation.OpenClaw_rfcbke2p71se2";
var direct = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpenClawTray", exe);
Check(Companion.Matches(CompanionMode.Direct, direct), "Direct install not recognized");
Check(!Companion.Matches(CompanionMode.Store, direct), "Store mode accepted direct installation");
Check(!Companion.Matches(CompanionMode.Direct, Path.Combine(Path.GetTempPath(), exe)), "Name alone accepted");
foreach (var platform in new[] { "x64", "arm64" })
{
    string package = $"OpenClawFoundation.OpenClaw_1.0.0.0_{platform}__rfcbke2p71se2";
    string store = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "WindowsApps", package, exe);
    Check(Companion.Matches(CompanionMode.Store, store, family, package), "Versioned Store package not recognized");
    Check(!Companion.Matches(CompanionMode.Direct, store), "Direct mode accepted Store installation");
    Check(!Companion.Matches(CompanionMode.Store, store, "other", package), "Wrong family accepted");
    Check(!Companion.Matches(CompanionMode.Store, store, family, package.Replace("1.0", "2.0")), "Wrong package accepted");
}

// Exercise a non-default port without reading the installed configuration or contacting a gateway.
using var reservation = new TcpListener(IPAddress.Loopback, 0);
reservation.Start();
int port = ((IPEndPoint)reservation.LocalEndpoint).Port;
reservation.Stop();
await using var server = Connector.CreateServer(Sample(port: port, mode: CompanionMode.Direct));
using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
await server.StartAsync(timeout.Token);
try
{
    var local = $"127.0.0.1:{port}";
    Check(server.Urls.Single() == $"http://{local}", "Unexpected listener");
    using var ws = new ClientWebSocket();
    ws.Options.Proxy = null;
    ws.Options.CollectHttpResponseDetails = true;
    ws.Options.SetRequestHeader("Origin", $"http://{local}");
    try
    {
        await ws.ConnectAsync(new Uri($"ws://{local}/"), timeout.Token);
        throw new InvalidOperationException("Non-Companion client accepted");
    }
    catch (WebSocketException) when (ws.HttpStatusCode == HttpStatusCode.Forbidden) { }
}
finally { await server.StopAsync(); }
Console.WriteLine("OK: settings, DPAPI, direct/Store identity, loopback and client rejection.");
