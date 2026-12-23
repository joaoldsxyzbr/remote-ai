using RemoteAi.Core;
using Xunit;

namespace RemoteAi.Core.Tests;

public sealed class AllowlistLoaderTests
{
    [Fact]
    public void ParsesValidConfiguration()
    {
        var apps = AllowlistLoader.Parse(TestData.ValidJson);

        Assert.Equal(2, apps.Count);
        Assert.Equal("notepad", apps[0].Id);
        Assert.True(apps[0].RequiresApproval);
        Assert.False(apps[1].RequiresApproval);
    }

    [Fact]
    public void AcceptsEmptyConfigurationAsRestrictive()
    {
        Assert.Empty(AllowlistLoader.Parse("{\"apps\":[]}"));
    }

    [Fact]
    public void RejectsDuplicateIds()
    {
        var json = TestData.ValidJson.Replace("\"id\": \"calc\"", "\"id\": \"notepad\"");

        Assert.Throws<InvalidDataException>(() => AllowlistLoader.Parse(json));
    }

    [Fact]
    public void RejectsRelativeExecutablePath()
    {
        var json = TestData.ValidJson.Replace("\"C:\\\\Windows\\\\System32\\\\notepad.exe\"", "\"notepad.exe\"");

        Assert.Throws<InvalidDataException>(() => AllowlistLoader.Parse(json));
    }

    [Fact]
    public void RejectsParentTraversal()
    {
        var json = TestData.ValidJson.Replace("\"C:\\\\Windows\\\\System32\\\\notepad.exe\"", "\"C:\\\\Windows\\\\..\\\\notepad.exe\"");

        Assert.Throws<InvalidDataException>(() => AllowlistLoader.Parse(json));
    }

    [Fact]
    public void RejectsNonExecutable()
    {
        var json = TestData.ValidJson.Replace("\"C:\\\\Windows\\\\System32\\\\notepad.exe\"", "\"C:\\\\Windows\\\\System32\\\\notepad.txt\"");

        Assert.Throws<InvalidDataException>(() => AllowlistLoader.Parse(json));
    }

    [Fact]
    public void RejectsMissingApprovalSetting()
    {
        var json = TestData.ValidJson.Replace("\"requiresApproval\": true,", "");

        Assert.Throws<InvalidDataException>(() => AllowlistLoader.Parse(json));
    }

    [Fact]
    public void RejectsUnknownFields()
    {
        var json = TestData.ValidJson.Replace("\"enabled\": true", "\"enabled\": true, \"unexpected\": true");

        Assert.Throws<InvalidDataException>(() => AllowlistLoader.Parse(json));
    }

    [Fact]
    public void RejectsInvalidId()
    {
        var json = TestData.ValidJson.Replace("\"id\": \"notepad\"", "\"id\": \"Notepad;;\"");

        Assert.Throws<InvalidDataException>(() => AllowlistLoader.Parse(json));
    }

    [Fact]
    public void RejectsEnvironmentVariables()
    {
        var json = TestData.ValidJson.Replace("\"C:\\\\Windows\\\\System32\\\\notepad.exe\"", "\"%WINDIR%\\\\System32\\\\notepad.exe\"");

        Assert.Throws<InvalidDataException>(() => AllowlistLoader.Parse(json));
    }
}
