using System.Net.WebSockets;

namespace RemoteAi.Core;

public sealed class WorkerConnectionTester
{
    public async Task TestAsync(SetupCredentials credentials, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(credentials);
        using var socket = new ClientWebSocket();
        socket.Options.SetRequestHeader("Authorization", $"Bearer {credentials.DeviceToken}");
        socket.Options.SetRequestHeader("X-RemoteAi-Device", credentials.DeviceId);
        await socket.ConnectAsync(new Uri(credentials.Endpoints.WebSocketUrl), cancellationToken);
        if (socket.State != WebSocketState.Open)
        {
            throw new InvalidDataException("O Worker não abriu a conexão WebSocket.");
        }

        await socket.CloseOutputAsync(
            WebSocketCloseStatus.NormalClosure,
            "Teste concluído",
            cancellationToken);
    }
}
