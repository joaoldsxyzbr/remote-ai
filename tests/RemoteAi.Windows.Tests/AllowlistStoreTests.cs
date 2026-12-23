using RemoteAi.Core;
using RemoteAi.Windows;
using Xunit;

namespace RemoteAi.Windows.Tests;

public sealed class AllowlistStoreTests
{
    [Fact]
    public void MissingFileCreatesDefaultAllowlist()
    {
        using var temporary = new TemporaryDirectory();
        var path = Path.Combine(temporary.FullName, "apps.json");

        var result = AllowlistStore.Load(path);

        Assert.Null(result.RecoveryWarning);
        Assert.Equal("notepad", Assert.Single(result.Catalog.ListEnabled()).Id);
    }

    [Fact]
    public void InvalidJsonStartsRestrictiveAndPreservesBackup()
    {
        using var temporary = new TemporaryDirectory();
        var path = Path.Combine(temporary.FullName, "apps.json");
        const string original = "{invalid-json";
        File.WriteAllText(path, original);

        var result = AllowlistStore.Load(path);

        Assert.Empty(result.Catalog.ListEnabled());
        Assert.NotNull(result.RecoveryWarning);
        var backup = Assert.Single(Directory.GetFiles(temporary.FullName, "apps.json.corrupt-*"));
        Assert.Equal(original, File.ReadAllText(backup));
        Assert.Empty(AllowlistLoader.Load(path));
        Assert.Null(AllowlistStore.Load(path).RecoveryWarning);
    }

    [Fact]
    public void InvalidDefinitionStartsRestrictiveAndPreservesBackup()
    {
        using var temporary = new TemporaryDirectory();
        var path = Path.Combine(temporary.FullName, "apps.json");
        const string original = "{\"apps\":[{\"id\":\"notepad\"}]}";
        File.WriteAllText(path, original);

        var result = AllowlistStore.Load(path);

        Assert.Empty(result.Catalog.ListEnabled());
        Assert.NotNull(result.RecoveryWarning);
        var backup = Assert.Single(Directory.GetFiles(temporary.FullName, "apps.json.corrupt-*"));
        Assert.Equal(original, File.ReadAllText(backup));
        Assert.Empty(AllowlistLoader.Load(path));
    }
}
