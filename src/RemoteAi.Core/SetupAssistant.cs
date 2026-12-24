using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace RemoteAi.Core;

public sealed record WorkerEndpoints(
    string BaseUrl,
    string HealthUrl,
    string WebSocketUrl,
    string McpUrl);

public sealed record SetupCredentials(
    string DeviceId,
    string DeviceToken,
    string McpToken,
    string McpTokensJson,
    string DeviceTokensJson,
    WorkerEndpoints Endpoints);

public static class SetupAssistant
{
    public static WorkerEndpoints ParseWorkerUrl(string value)
    {
        if (string.IsNullOrWhiteSpace(value) ||
            !Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp) ||
            (uri.Scheme == Uri.UriSchemeHttp && !uri.IsLoopback) ||
            !string.IsNullOrEmpty(uri.UserInfo) ||
            !string.IsNullOrEmpty(uri.Query) ||
            !string.IsNullOrEmpty(uri.Fragment) ||
            uri.AbsolutePath != "/")
        {
            throw new ArgumentException("Informe somente a URL base do Worker, usando HTTPS.", nameof(value));
        }

        var baseUri = new Uri(uri.GetLeftPart(UriPartial.Authority));
        var webSocketScheme = uri.Scheme == Uri.UriSchemeHttps ? "wss" : "ws";
        var webSocketUrl = new UriBuilder(baseUri)
        {
            Scheme = webSocketScheme,
            Path = "/agent",
            Query = string.Empty,
            Fragment = string.Empty
        }.Uri.ToString();
        return new WorkerEndpoints(
            baseUri.GetLeftPart(UriPartial.Authority).TrimEnd('/'),
            new Uri(baseUri, "/health").ToString(),
            webSocketUrl,
            new Uri(baseUri, "/mcp").ToString());
    }

    public static SetupCredentials Generate(WorkerEndpoints endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        var deviceId = $"pc-{Hex(RandomNumberGenerator.GetBytes(8))}";
        var deviceToken = Hex(RandomNumberGenerator.GetBytes(32));
        var mcpToken = Hex(RandomNumberGenerator.GetBytes(32));
        var mcpTokensJson = JsonSerializer.Serialize(new Dictionary<string, string>
        {
            [Sha256(mcpToken)] = deviceId
        });
        var deviceTokensJson = JsonSerializer.Serialize(new Dictionary<string, string>
        {
            [deviceId] = Sha256(deviceToken)
        });
        return new SetupCredentials(
            deviceId,
            deviceToken,
            mcpToken,
            mcpTokensJson,
            deviceTokensJson,
            endpoints);
    }

    private static string Sha256(string value)
    {
        return Hex(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    }

    private static string Hex(byte[] value)
    {
        return Convert.ToHexString(value).ToLowerInvariant();
    }
}
