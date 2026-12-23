using RemoteAi.Core;
using RemoteAi.Windows;
using Xunit;

namespace RemoteAi.Windows.Tests;

public sealed class RemoteAiAgentTests
{
    [Fact]
    public void StartIsIdempotentAndDisposeCancelsRun()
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
        Assert.True(run!.Wait(TimeSpan.FromSeconds(5)));
    }
}
