using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using ThermoPulse.Core.Models;

namespace ThermoPulse.Core.Services;

/// <summary>
/// Minimal loopback-only HTTP/1.1 server exposing Prometheus /metrics and JSON /api/v1/snapshot.
/// Uses TcpListener on 127.0.0.1 to avoid elevated Windows HTTP.sys URLACL registration.
/// </summary>
public sealed class MetricsHttpServer : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly object _sync = new();
    private TcpListener? _listener;
    private CancellationTokenSource? _cts;
    private Task? _acceptLoop;
    private ThermalSnapshot? _latestSnapshot;
    private int? _maxCpuPercent;
    private bool _autoGuardActive;

    public int BoundPort { get; private set; }
    public bool IsRunning => _listener is not null;

    public void UpdateState(ThermalSnapshot? snapshot, int? maxCpuPercent, bool autoGuardActive)
    {
        lock (_sync)
        {
            _latestSnapshot = snapshot;
            _maxCpuPercent = maxCpuPercent;
            _autoGuardActive = autoGuardActive;
        }
    }

    public bool Start(int port = 9182)
    {
        Stop();

        int safePort = port == 0 ? 0 : Math.Clamp(port, 1024, 65535);
        try
        {
            var listener = new TcpListener(IPAddress.Loopback, safePort);
            listener.Start();
            BoundPort = ((IPEndPoint)listener.LocalEndpoint).Port;
            _listener = listener;
            _cts = new CancellationTokenSource();
            _acceptLoop = Task.Run(() => AcceptLoopAsync(listener, _cts.Token));
            return true;
        }
        catch
        {
            Stop();
            return false;
        }
    }

    public void Stop()
    {
        _cts?.Cancel();
        try
        {
            _listener?.Stop();
        }
        catch
        {
            // Listener already stopped
        }

        _listener = null;
        BoundPort = 0;

        try
        {
            _acceptLoop?.Wait(500);
        }
        catch
        {
            // Ignore task cancellation on shutdown
        }

        _acceptLoop = null;
        _cts?.Dispose();
        _cts = null;
    }

    private async Task AcceptLoopAsync(TcpListener listener, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            TcpClient? client = null;
            try
            {
                client = await listener.AcceptTcpClientAsync(ct);
                _ = Task.Run(() => HandleClientAsync(client, ct), ct);
            }
            catch (OperationCanceledException)
            {
                client?.Dispose();
                break;
            }
            catch
            {
                client?.Dispose();
                if (ct.IsCancellationRequested)
                {
                    break;
                }
            }
        }
    }

    private async Task HandleClientAsync(TcpClient client, CancellationToken ct)
    {
        using TcpClient ownedClient = client;
        ownedClient.ReceiveTimeout = 2000;
        ownedClient.SendTimeout = 2000;

        try
        {
            await using NetworkStream stream = ownedClient.GetStream();
            byte[] buffer = new byte[4096];
            int bytesRead = await stream.ReadAsync(buffer, ct);
            if (bytesRead <= 0)
            {
                return;
            }

            string requestText = Encoding.ASCII.GetString(buffer, 0, bytesRead);
            int lineEnd = requestText.IndexOf('\n');
            string requestLine = (lineEnd >= 0 ? requestText[..lineEnd] : requestText).Trim();
            string[] parts = requestLine.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2)
            {
                await WriteResponseAsync(stream, 400, "Bad Request", "text/plain; charset=utf-8", "Bad Request", ct);
                return;
            }

            string method = parts[0].ToUpperInvariant();
            string rawPath = parts[1].Split('?', 2)[0];

            if (method != "GET" && method != "HEAD")
            {
                await WriteResponseAsync(stream, 405, "Method Not Allowed", "text/plain; charset=utf-8", "Only GET/HEAD allowed", ct);
                return;
            }

            ThermalSnapshot? snap;
            int? maxCpu;
            bool guardActive;
            lock (_sync)
            {
                snap = _latestSnapshot;
                maxCpu = _maxCpuPercent;
                guardActive = _autoGuardActive;
            }

            switch (rawPath)
            {
                case "/metrics":
                    string prom = OpenMetricsFormatter.Format(snap, maxCpu, guardActive);
                    await WriteResponseAsync(stream, 200, "OK", "text/plain; version=0.0.4; charset=utf-8", method == "HEAD" ? "" : prom, ct);
                    break;

                case "/api/v1/snapshot":
                    string json = JsonSerializer.Serialize(new
                    {
                        status = snap is { SensorAvailable: true } ? "ok" : "unavailable",
                        autoTurboGuardActive = guardActive,
                        maxProcessorStatePercent = maxCpu,
                        snapshot = snap
                    }, JsonOptions);
                    await WriteResponseAsync(stream, 200, "OK", "application/json; charset=utf-8", method == "HEAD" ? "" : json, ct);
                    break;

                case "/healthz":
                    await WriteResponseAsync(stream, 200, "OK", "application/json; charset=utf-8", "{\"status\":\"ok\"}", ct);
                    break;

                default:
                    await WriteResponseAsync(stream, 404, "Not Found", "text/plain; charset=utf-8", "Not Found", ct);
                    break;
            }
        }
        catch
        {
            // Client disconnected prematurely
        }
    }

    private static async Task WriteResponseAsync(
        NetworkStream stream,
        int statusCode,
        string reason,
        string contentType,
        string body,
        CancellationToken ct)
    {
        byte[] bodyBytes = Encoding.UTF8.GetBytes(body);
        string headers =
            $"HTTP/1.1 {statusCode} {reason}\r\n" +
            $"Content-Type: {contentType}\r\n" +
            $"Content-Length: {bodyBytes.Length}\r\n" +
            "Cache-Control: no-store\r\n" +
            "Connection: close\r\n\r\n";

        byte[] headerBytes = Encoding.ASCII.GetBytes(headers);
        await stream.WriteAsync(headerBytes, ct);
        if (bodyBytes.Length > 0)
        {
            await stream.WriteAsync(bodyBytes, ct);
        }
        await stream.FlushAsync(ct);
    }

    public void Dispose() => Stop();
}
