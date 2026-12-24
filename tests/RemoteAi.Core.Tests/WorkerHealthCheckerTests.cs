using System.Net;
using RemoteAi.Core;
using Xunit;

namespace RemoteAi.Core.Tests;

public sealed class WorkerHealthCheckerTests
{
    [Fact]
    public async Task CheckAsyncAcceptsExpectedHealthPayload()
    {
        var handler = new StubHandler(HttpStatusCode.OK, "{\"ok\":true,\"service\":\"remote-ai\"}");
        using var client = new HttpClient(handler);
        var checker = new WorkerHealthChecker(client);
        var endpoints = SetupAssistant.ParseWorkerUrl("https://remote-ai.conta.workers.dev");

        await checker.CheckAsync(endpoints, CancellationToken.None);

        Assert.Equal(new Uri(endpoints.HealthUrl), handler.RequestUri);
        Assert.Equal(HttpMethod.Get, handler.Method);
    }

    [Fact]
    public async Task CheckAsyncRejectsUnexpectedService()
    {
        var handler = new StubHandler(HttpStatusCode.OK, "{\"ok\":true,\"service\":\"outro\"}");
        using var client = new HttpClient(handler);
        var checker = new WorkerHealthChecker(client);
        var endpoints = SetupAssistant.ParseWorkerUrl("https://remote-ai.conta.workers.dev");

        await Assert.ThrowsAsync<InvalidDataException>(() => checker.CheckAsync(endpoints, CancellationToken.None));
    }

    [Fact]
    public async Task CheckAsyncRejectsHttpError()
    {
        var handler = new StubHandler(HttpStatusCode.BadGateway, "indisponível");
        using var client = new HttpClient(handler);
        var checker = new WorkerHealthChecker(client);
        var endpoints = SetupAssistant.ParseWorkerUrl("https://remote-ai.conta.workers.dev");

        await Assert.ThrowsAsync<InvalidDataException>(() => checker.CheckAsync(endpoints, CancellationToken.None));
    }

    [Fact]
    public async Task CheckAsyncRejectsOversizedResponse()
    {
        var handler = new StubHandler(HttpStatusCode.OK, new string('a', 4097));
        using var client = new HttpClient(handler);
        var checker = new WorkerHealthChecker(client);
        var endpoints = SetupAssistant.ParseWorkerUrl("https://remote-ai.conta.workers.dev");

        await Assert.ThrowsAsync<InvalidDataException>(() => checker.CheckAsync(endpoints, CancellationToken.None));
    }

    private sealed class StubHandler(HttpStatusCode statusCode, string content) : HttpMessageHandler
    {
        public Uri? RequestUri { get; private set; }
        public HttpMethod? Method { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestUri = request.RequestUri;
            Method = request.Method;
            return Task.FromResult(new HttpResponseMessage(statusCode)
            {
                Content = new StringContent(content)
            });
        }
    }
}
