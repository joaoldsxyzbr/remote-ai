using RemoteAi.Windows;
using Xunit;

namespace RemoteAi.Windows.Tests;

public sealed class DpapiCredentialStoreTests
{
    [Fact]
    public void RoundTripDoesNotStorePlainToken()
    {
        var directory = Path.Combine(Path.GetTempPath(), "RemoteAi.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var store = new DpapiCredentialStore(directory);
            var credential = new AgentCredential(
                "pc-teste",
                new string('a', 64),
                "wss://127.0.0.1:8787/agent");

            store.Save(credential);
            var json = File.ReadAllText(Path.Combine(directory, "agent-credential.json"));
            var loaded = store.Load();

            Assert.DoesNotContain(credential.DeviceToken, json);
            Assert.NotNull(loaded);
            Assert.Equal(credential, loaded);
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }
}
