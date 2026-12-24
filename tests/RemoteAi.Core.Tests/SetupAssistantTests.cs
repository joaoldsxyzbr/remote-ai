using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using RemoteAi.Core;
using Xunit;

namespace RemoteAi.Core.Tests;

public sealed class SetupAssistantTests
{
    [Fact]
    public void ParseWorkerUrlAcceptsHttpsBaseAndCreatesEndpoints()
    {
        var endpoints = SetupAssistant.ParseWorkerUrl("https://remote-ai.conta.workers.dev");

        Assert.Equal("https://remote-ai.conta.workers.dev", endpoints.BaseUrl);
        Assert.Equal("https://remote-ai.conta.workers.dev/health", endpoints.HealthUrl);
        Assert.Equal("wss://remote-ai.conta.workers.dev/agent", endpoints.WebSocketUrl);
        Assert.Equal("https://remote-ai.conta.workers.dev/mcp", endpoints.McpUrl);
    }

    [Theory]
    [InlineData("http://remote-ai.conta.workers.dev")]
    [InlineData("https://remote-ai.conta.workers.dev/agent")]
    [InlineData("https://remote-ai.conta.workers.dev/?next=/mcp")]
    [InlineData("https://usuario@remote-ai.conta.workers.dev")]
    public void ParseWorkerUrlRejectsInsecureOrAmbiguousUrls(string value)
    {
        Assert.Throws<ArgumentException>(() => SetupAssistant.ParseWorkerUrl(value));
    }

    [Fact]
    public void ParseWorkerUrlAllowsLoopbackHttpForLocalTests()
    {
        var endpoints = SetupAssistant.ParseWorkerUrl("http://127.0.0.1:8787");

        Assert.Equal("http://127.0.0.1:8787/health", endpoints.HealthUrl);
        Assert.Equal("ws://127.0.0.1:8787/agent", endpoints.WebSocketUrl);
        Assert.Equal("http://127.0.0.1:8787/mcp", endpoints.McpUrl);
    }

    [Fact]
    public void GenerateCreatesDistinctTokensAndOnlyHashesInCloudflareSecrets()
    {
        var endpoints = SetupAssistant.ParseWorkerUrl("https://remote-ai.conta.workers.dev");

        var credentials = SetupAssistant.Generate(endpoints);

        Assert.Matches("^pc-[a-f0-9]{16}$", credentials.DeviceId);
        Assert.Matches("^[a-f0-9]{64}$", credentials.DeviceToken);
        Assert.Matches("^[a-f0-9]{64}$", credentials.McpToken);
        Assert.NotEqual(credentials.DeviceToken, credentials.McpToken);
        Assert.Equal(endpoints, credentials.Endpoints);
        Assert.DoesNotContain(credentials.DeviceToken, credentials.DeviceTokensJson);
        Assert.DoesNotContain(credentials.McpToken, credentials.McpTokensJson);

        using var mcpJson = JsonDocument.Parse(credentials.McpTokensJson);
        var mcpProperty = Assert.Single(mcpJson.RootElement.EnumerateObject());
        Assert.Equal(Sha256(credentials.McpToken), mcpProperty.Name);
        Assert.Equal(credentials.DeviceId, mcpProperty.Value.GetString());

        using var deviceJson = JsonDocument.Parse(credentials.DeviceTokensJson);
        var deviceProperty = Assert.Single(deviceJson.RootElement.EnumerateObject());
        Assert.Equal(credentials.DeviceId, deviceProperty.Name);
        Assert.Equal(Sha256(credentials.DeviceToken), deviceProperty.Value.GetString());
    }

    private static string Sha256(string value)
    {
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();
    }
}
