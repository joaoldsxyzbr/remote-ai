using RemoteAi.Core;
using RemoteAi.Windows;
using Xunit;

namespace RemoteAi.Windows.Tests;

public sealed class DefaultAllowlistTests
{
    [Fact]
    public void CreatesOnlyNotepadWithApproval()
    {
        var apps = AllowlistLoader.Parse(DefaultAllowlist.CreateJson());

        var app = Assert.Single(apps);
        Assert.Equal("notepad", app.Id);
        Assert.Equal("notepad.exe", Path.GetFileName(app.ExecutablePath).ToLowerInvariant());
        Assert.True(app.RequiresApproval);
        Assert.True(app.Enabled);
        Assert.Empty(Assert.Single(app.AllowedArgumentSets));
    }
}
