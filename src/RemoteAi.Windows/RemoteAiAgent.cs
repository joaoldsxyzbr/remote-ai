using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using RemoteAi.Core;

namespace RemoteAi.Windows;

internal sealed class RemoteAiAgent : IDisposable
{
    private const int MaxMessageBytes = 6 * 1048576 + 65536;
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly AgentCredential _credential;
    private readonly AppCatalog _catalog;
    private readonly CommandProcessor _processor;
    private readonly ModuleProcessor? _modules;
    private readonly FileRootStore? _rootStore;
    private readonly CancellationTokenSource _cancellation = new();
    private readonly SemaphoreSlim _sendLock = new(1, 1);
    private readonly object _lifecycleSync = new();
    private Task? _runTask;
    private bool _started;
    private bool _disposed;

    public RemoteAiAgent(
        AgentCredential credential,
        AppCatalog catalog,
        CommandProcessor processor,
        ModuleProcessor? modules = null,
        FileRootStore? rootStore = null)
    {
        _credential = credential;
        _catalog = catalog;
        _processor = processor;
        _modules = modules;
        _rootStore = rootStore;
    }

    public event Action<string>? StatusChanged;

    internal Task? RunTask => _runTask;

    public void Start()
    {
        lock (_lifecycleSync)
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(RemoteAiAgent));
            }
            if (_started)
            {
                return;
            }
            _started = true;
            _runTask = Task.Run(() => RunAsync(_cancellation.Token));
        }
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        var backoffSeconds = 2;
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                StatusChanged?.Invoke("Conectando");
                using var socket = new ClientWebSocket();
                socket.Options.SetRequestHeader("Authorization", $"Bearer {_credential.DeviceToken}");
                socket.Options.SetRequestHeader("X-RemoteAi-Device", _credential.DeviceId);
                await socket.ConnectAsync(new Uri(_credential.WorkerWebSocketUrl), cancellationToken);
                using var connectionCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                await SendAsync(
                    socket,
                    new HelloPayload(
                        "hello",
                        _credential.DeviceId,
                        _catalog.ListEnabled(),
                        new[] { "open_app" }
                            .Concat(_modules?.Operations ?? [])
                            .OrderBy(operation => operation, StringComparer.Ordinal)
                            .ToArray(),
                        _rootStore?.Roots ?? []),
                    connectionCancellation.Token);
                StatusChanged?.Invoke("Conectado");
                var heartbeat = HeartbeatLoopAsync(socket, connectionCancellation.Token);
                try
                {
                    await ReceiveLoopAsync(socket, connectionCancellation.Token);
                }
                finally
                {
                    connectionCancellation.Cancel();
                    try
                    {
                        await heartbeat;
                    }
                    catch (OperationCanceledException)
                    {
                    }
                }

                backoffSeconds = 2;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception)
            {
                StatusChanged?.Invoke("Reconectando");
            }

            try
            {
                await Task.Delay(TimeSpan.FromSeconds(backoffSeconds), cancellationToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            backoffSeconds = Math.Min(backoffSeconds * 2, 30);
        }

        StatusChanged?.Invoke("Desconectado");
    }

    private async Task ReceiveLoopAsync(ClientWebSocket socket, CancellationToken cancellationToken)
    {
        var buffer = new byte[8192];
        using var message = new MemoryStream();
        while (socket.State == WebSocketState.Open && !cancellationToken.IsCancellationRequested)
        {
            var received = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), cancellationToken);
            if (received.MessageType == WebSocketMessageType.Close)
            {
                await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "Encerrando", cancellationToken);
                return;
            }

            if (received.MessageType != WebSocketMessageType.Text)
            {
                throw new InvalidDataException("Somente mensagens de texto são aceitas.");
            }

            message.Write(buffer, 0, received.Count);
            if (message.Length > MaxMessageBytes)
            {
                throw new InvalidDataException("Mensagem acima do limite permitido.");
            }

            if (!received.EndOfMessage)
            {
                continue;
            }

            var json = Encoding.UTF8.GetString(message.GetBuffer(), 0, checked((int)message.Length));
            message.SetLength(0);
            await HandleMessageAsync(socket, json, cancellationToken);
        }
    }

    private async Task HandleMessageAsync(ClientWebSocket socket, string json, CancellationToken cancellationToken)
    {
        using var document = JsonDocument.Parse(json);
        var type = document.RootElement.GetProperty("type").GetString();
        if (type == "ping")
        {
            await SendAsync(socket, new { type = "pong" }, cancellationToken);
            return;
        }

        if (type != "command")
        {
            return;
        }

        var payload = document.RootElement.Deserialize<CommandPayload>(JsonOptions)
            ?? throw new InvalidDataException("Comando inválido.");
        if (payload.Arguments is null)
        {
            throw new InvalidDataException("Argumentos nulos.");
        }

        if (_modules is not null && _modules.CanHandle(payload.AppId))
        {
            var moduleResult = await _modules.ProcessAsync(
                new ModuleRequest(payload.RequestId, payload.AppId, payload.Arguments),
                cancellationToken);
            await SendAsync(
                socket,
                new ResultPayload(
                    "commandResult",
                    moduleResult.RequestId,
                    moduleResult.Status.ToString().ToLowerInvariant(),
                    moduleResult.Message,
                    moduleResult.Data),
                cancellationToken);
            return;
        }

        var result = await _processor.ProcessAsync(
            new CommandRequest(payload.RequestId, payload.AppId, payload.Arguments),
            cancellationToken);
        await SendAsync(
            socket,
            new ResultPayload(
                "commandResult",
                result.RequestId,
                result.Status.ToString().ToLowerInvariant(),
                result.Message),
            cancellationToken);
    }

    private async Task HeartbeatLoopAsync(ClientWebSocket socket, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            await Task.Delay(TimeSpan.FromSeconds(20), cancellationToken);
            await SendAsync(socket, new { type = "heartbeat" }, cancellationToken);
        }
    }

    private async Task SendAsync<T>(ClientWebSocket socket, T payload, CancellationToken cancellationToken)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(payload, JsonOptions);
        await _sendLock.WaitAsync(cancellationToken);
        try
        {
            await socket.SendAsync(
                new ArraySegment<byte>(bytes),
                WebSocketMessageType.Text,
                true,
                cancellationToken);
        }
        finally
        {
            _sendLock.Release();
        }
    }

    public void Dispose()
    {
        Task? runTask;
        lock (_lifecycleSync)
        {
            if (_disposed)
            {
                return;
            }
            _disposed = true;
            _cancellation.Cancel();
            runTask = _runTask;
        }

        if (runTask is null)
        {
            _cancellation.Dispose();
            _sendLock.Dispose();
            return;
        }

        try
        {
            runTask.Wait(TimeSpan.FromSeconds(2));
        }
        catch (AggregateException)
        {
        }
        catch (OperationCanceledException)
        {
        }

        _ = runTask.ContinueWith(
            _ =>
            {
                _cancellation.Dispose();
                _sendLock.Dispose();
            },
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    private sealed record HelloPayload(
        string Type,
        string DeviceId,
        IReadOnlyList<AppSummary> Apps,
        IReadOnlyList<string> Operations,
        IReadOnlyList<string> FileRoots);
    private sealed record CommandPayload(string RequestId, string AppId, IReadOnlyList<string> Arguments);
    private sealed record ResultPayload(string Type, string RequestId, string Status, string Message, object? Data = null);
}
