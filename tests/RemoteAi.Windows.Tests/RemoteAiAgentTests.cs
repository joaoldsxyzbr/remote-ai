using RemoteAi.Core;
using RemoteAi.Windows;
using Xunit;

namespace RemoteAi.Windows.Tests;

public sealed class RemoteAiAgentTests
{
    [Fact]
    public async Task StartIsIdempotentAndDisposeCancelsRun()
    {
        var agent = new RemoteAiAgent(
            new AgentCredential("pc-teste", new string('a', 64), "wss://127.0.0.1:1/agent"),
            new AppCatalog([]),
            null!);

        agent.Start();
        var run = agent.RunTask;
        agent.Start();

        Assert.NotNull(run);
        Assert.Same(run!, agent.RunTask!);
        agent.Dispose();
        agent.Dispose();
        var completed = await Task.WhenAny(run!, Task.Delay(TimeSpan.FromSeconds(5)));
        Assert.Same(run!, completed);
        await run!;
    }
}
