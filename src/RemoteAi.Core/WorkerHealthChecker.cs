using System.Text;
using System.Text.Json;

namespace RemoteAi.Core;

public sealed class WorkerHealthChecker
{
    private const int MaxHealthBytes = 4096;
    private readonly HttpClient _client;

    public WorkerHealthChecker(HttpClient client)
    {
        _client = client ?? throw new ArgumentNullException(nameof(client));
    }

    public async Task CheckAsync(WorkerEndpoints endpoints, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        using var request = new HttpRequestMessage(HttpMethod.Get, endpoints.HealthUrl);
        using var response = await _client.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidDataException($"O Worker respondeu HTTP {(int)response.StatusCode}.");
        }

        if (response.Content.Headers.ContentLength > MaxHealthBytes)
        {
            throw new InvalidDataException("A resposta de health excede o limite.");
        }

        using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var memory = new MemoryStream();
        var buffer = new byte[MaxHealthBytes];
        int read;
        while ((read = await stream.ReadAsync(buffer, cancellationToken)) > 0)
        {
            if (memory.Length + read > MaxHealthBytes)
            {
                throw new InvalidDataException("A resposta de health excede o limite.");
            }

            memory.Write(buffer, 0, read);
        }

        try
        {
            using var document = JsonDocument.Parse(Encoding.UTF8.GetString(memory.ToArray()));
            var root = document.RootElement;
            if (root.ValueKind == JsonValueKind.Object &&
                root.TryGetProperty("ok", out var ok) &&
                ok.ValueKind == JsonValueKind.True &&
                root.TryGetProperty("service", out var service) &&
                service.ValueKind == JsonValueKind.String &&
                service.GetString() == "remote-ai")
            {
                return;
            }
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("O Worker retornou um health inválido.", exception);
        }

        throw new InvalidDataException("O endpoint não pertence a um Worker Remote AI.");
    }
}
