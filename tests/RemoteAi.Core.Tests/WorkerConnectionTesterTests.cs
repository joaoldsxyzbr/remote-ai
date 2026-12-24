using System.Net;
using System.Net.WebSockets;
using RemoteAi.Core;
using Xunit;

namespace RemoteAi.Core.Tests;

public sealed class WorkerConnectionTesterTests
{
    [Fact]
    public async Task TestAsyncConnectsWithAuthenticatedDeviceHeaders()
    {
        var port = FreePort();
        using var listener = new HttpListener();
        listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        listener.Start();
        var endpoints = SetupAssistant.ParseWorkerUrl($"http://127.0.0.1:{port}");
        var credentials = SetupAssistant.Generate(endpoints);
        var server = Task.Run(async () =>
        {
            var context = await listener.GetContextAsync();
            Assert.True(context.Request.IsWebSocketRequest);
            Assert.Equal(credentials.DeviceId, context.Request.Headers["X-RemoteAi-Device"]);
            Assert.Equal($"Bearer {credentials.DeviceToken}", context.Request.Headers["Authorization"]);
            var webSocketContext = await context.AcceptWebSocketAsync(null);
            using var socket = webSocketContext.WebSocket;
            var buffer = new byte[1];
            var received = await socket.ReceiveAsync(buffer, CancellationToken.None);
            Assert.Equal(WebSocketMessageType.Close, received.MessageType);
            await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "Teste concluído", CancellationToken.None);
        });

        try
        {
            await new WorkerConnectionTester().TestAsync(credentials, CancellationToken.None);
            await server.WaitAsync(TimeSpan.FromSeconds(5));
        }
        finally
        {
            listener.Stop();
        }
    }

    [Fact]
    public async Task TestAsyncRejectsUnauthorizedWorker()
    {
        var port = FreePort();
        using var listener = new HttpListener();
        listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        listener.Start();
        var endpoints = SetupAssistant.ParseWorkerUrl($"http://127.0.0.1:{port}");
        var credentials = SetupAssistant.Generate(endpoints);
        var server = Task.Run(async () =>
        {
            var context = await listener.GetContextAsync();
            context.Response.StatusCode = (int)HttpStatusCode.Unauthorized;
            context.Response.Close();
        });

        try
        {
            await Assert.ThrowsAsync<WebSocketException>(() =>
                new WorkerConnectionTester().TestAsync(credentials, CancellationToken.None));
            await server.WaitAsync(TimeSpan.FromSeconds(5));
        }
        finally
        {
            listener.Stop();
        }
    }

    private static int FreePort()
    {
        var listener = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }
}
