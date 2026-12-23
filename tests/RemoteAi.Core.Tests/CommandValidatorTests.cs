using RemoteAi.Core;
using Xunit;

namespace RemoteAi.Core.Tests;

public sealed class CommandValidatorTests
{
    private readonly CommandValidator _validator = new(TestData.CreateCatalog());

    [Fact]
    public void AcceptsAllowedRequest()
    {
        var result = _validator.Validate(TestData.CreateRequest());

        Assert.True(result.Success);
        Assert.Equal("notepad", result.App?.Id);
    }

    [Fact]
    public void RejectsUnknownApp()
    {
        var result = _validator.Validate(TestData.CreateRequest(appId: "cmd"));

        Assert.False(result.Success);
        Assert.Contains("allowlist", result.Error);
    }

    [Fact]
    public void RejectsDisabledApp()
    {
        var json = TestData.ValidJson.Replace("\"enabled\": true", "\"enabled\": false");
        var validator = new CommandValidator(new AppCatalog(AllowlistLoader.Parse(json)));

        var result = validator.Validate(TestData.CreateRequest());

        Assert.False(result.Success);
        Assert.Contains("desabilitado", result.Error);
    }

    [Fact]
    public void RejectsArgumentsOutsideAllowlist()
    {
        var request = new CommandRequest("req-1", "notepad", new[] { "C:\\temp\\arquivo.txt" });

        var result = _validator.Validate(request);

        Assert.False(result.Success);
        Assert.Contains("Argumentos", result.Error);
    }

    [Fact]
    public void RejectsMalformedRequestId()
    {
        var request = new CommandRequest("../req", "notepad", Array.Empty<string>());

        var result = _validator.Validate(request);

        Assert.False(result.Success);
    }

    [Fact]
    public void RejectsNullArguments()
    {
        var request = new CommandRequest("req-1", "notepad", null!);

        var result = _validator.Validate(request);

        Assert.False(result.Success);
    }
}
