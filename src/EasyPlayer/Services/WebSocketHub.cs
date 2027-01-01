using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using EasyPlayer.Audio;
using EasyPlayer.Models;

namespace EasyPlayer.Services;

public sealed class WebSocketHub : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private sealed class ClientConnection
    {
        public required WebSocket Socket { get; init; }
        public required bool IsLoopback { get; init; }
        public SemaphoreSlim SendLock { get; } = new(1, 1);
    }

    private readonly ConcurrentDictionary<Guid, ClientConnection> _clients = new();
    private readonly CancellationTokenSource _cts = new();
    private bool _wasPlayingLastTick;

    public async Task HandleClientAsync(HttpContext context, Func<bool, AppStateDto> stateProvider)
    {
        using var socket = await context.WebSockets.AcceptWebSocketAsync();
        var id = Guid.NewGuid();
        var conn = new ClientConnection
        {
            Socket = socket,
            IsLoopback = PinAuthService.IsLoopback(context)
        };
        _clients[id] = conn;

        try
        {
            var initialState = stateProvider(conn.IsLoopback);
            string initialJson = JsonSerializer.Serialize(new { type = "state", data = initialState }, JsonOptions);
            await SendTextAsync(conn, initialJson, _cts.Token);

            var buffer = new byte[1024];
            while (socket.State == WebSocketState.Open && !_cts.IsCancellationRequested)
            {
                var result = await socket.ReceiveAsync(buffer, _cts.Token);
                if (result.MessageType == WebSocketMessageType.Close)
                {
                    break;
                }
            }
        }
        catch
        {
            // Client disconnected or aborted
        }
        finally
        {
            _clients.TryRemove(id, out _);
            conn.SendLock.Dispose();
            if (socket.State is WebSocketState.Open or WebSocketState.CloseReceived)
            {
                try
                {
                    await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "Closed", CancellationToken.None);
                }
                catch
                {
                }
            }
        }
    }

    public void BroadcastState(Func<bool, AppStateDto> stateProvider)
    {
        if (_clients.IsEmpty) return;

        string? loopbackJson = null;
        string? remoteJson = null;

        foreach (var kvp in _clients)
        {
            var conn = kvp.Value;
            if (conn.Socket.State != WebSocketState.Open) continue;

            string json;
            if (conn.IsLoopback)
            {
                loopbackJson ??= JsonSerializer.Serialize(new { type = "state", data = stateProvider(true) }, JsonOptions);
                json = loopbackJson;
            }
            else
            {
                remoteJson ??= JsonSerializer.Serialize(new { type = "state", data = stateProvider(false) }, JsonOptions);
                json = remoteJson;
            }

            _ = SendSafeAsync(kvp.Key, conn, json);
        }
    }

    public void StartTickLoop(AudioEngine engine)
    {
        _ = Task.Run(async () =>
        {
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(200));
            try
            {
                while (await timer.WaitForNextTickAsync(_cts.Token))
                {
                    if (_clients.IsEmpty) continue;

                    bool active = engine.HasActivePlayback;
                    if (!active && !_wasPlayingLastTick)
                        continue;

                    _wasPlayingLastTick = active;
                    var tick = engine.GetTick();
                    string json = JsonSerializer.Serialize(tick, JsonOptions);

                    foreach (var kvp in _clients)
                    {
                        if (kvp.Value.Socket.State == WebSocketState.Open)
                        {
                            _ = SendSafeAsync(kvp.Key, kvp.Value, json);
                        }
                    }
                }
            }
            catch (OperationCanceledException)
            {
            }
        });
    }

    private async Task SendSafeAsync(Guid id, ClientConnection conn, string json)
    {
        try
        {
            await SendTextAsync(conn, json, _cts.Token);
        }
        catch
        {
            _clients.TryRemove(id, out _);
        }
    }

    private static async Task SendTextAsync(ClientConnection conn, string json, CancellationToken ct)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(json);
        await conn.SendLock.WaitAsync(ct);
        try
        {
            if (conn.Socket.State == WebSocketState.Open)
            {
                await conn.Socket.SendAsync(bytes, WebSocketMessageType.Text, true, ct);
            }
        }
        finally
        {
            conn.SendLock.Release();
        }
    }

    public void Dispose()
    {
        _cts.Cancel();
        _cts.Dispose();
    }
}
