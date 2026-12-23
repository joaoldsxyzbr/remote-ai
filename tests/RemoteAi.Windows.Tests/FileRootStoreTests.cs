using System.Text.Json;
using RemoteAi.Windows;
using Xunit;

namespace RemoteAi.Windows.Tests;

public sealed class FileRootStoreTests
{
    [Fact]
    public void StartsEmptyAndPersistsNormalizedRoots()
    {
        using var temporary = new TemporaryDirectory();
        var data = temporary.CreateDirectory("data");
        var root = temporary.CreateDirectory("root");
        var store = new FileRootStore(data);
        var changes = 0;
        store.Changed += () => changes++;

        Assert.Empty(store.Roots);
        store.Add(root);
        store.Add(root + Path.DirectorySeparatorChar);
        Assert.Equal(1, changes);

        var saved = Assert.Single(store.Roots);
        Assert.Equal(Path.GetFullPath(root), saved);
        Assert.Equal(saved, Assert.Single(new FileRootStore(data).Roots));

        store.Remove(root);
        Assert.Equal(2, changes);
        Assert.Empty(store.Roots);
        Assert.Empty(new FileRootStore(data).Roots);
    }

    [Fact]
    public void InvalidJsonStartsEmptyAndPreservesBackup()
    {
        using var temporary = new TemporaryDirectory();
        var data = temporary.CreateDirectory("data");
        var path = Path.Combine(data, "files.json");
        const string original = "{invalid-json";
        File.WriteAllText(path, original);

        var store = new FileRootStore(data);

        Assert.Empty(store.Roots);
        Assert.NotNull(store.RecoveryWarning);
        var backup = Assert.Single(Directory.GetFiles(data, "files.json.corrupt-*"));
        Assert.Equal(original, File.ReadAllText(backup));
        Assert.Empty(new FileRootStore(data).Roots);
        Assert.Single(Directory.GetFiles(data, "files.json.corrupt-*"));
    }

    [Fact]
    public void InvalidRootStartsEmptyAndPreservesBackup()
    {
        using var temporary = new TemporaryDirectory();
        var data = temporary.CreateDirectory("data");
        var path = Path.Combine(data, "files.json");
        var original = JsonSerializer.Serialize(new { Roots = new[] { Path.GetPathRoot(data)! } });
        File.WriteAllText(path, original);

        var store = new FileRootStore(data);

        Assert.Empty(store.Roots);
        Assert.NotNull(store.RecoveryWarning);
        var backup = Assert.Single(Directory.GetFiles(data, "files.json.corrupt-*"));
        Assert.Equal(original, File.ReadAllText(backup));
        Assert.Empty(new FileRootStore(data).Roots);
    }

    [Fact]
    public void EnforcesTwentyRootLimitWithoutReplacingPreviousConfiguration()
    {
        using var temporary = new TemporaryDirectory();
        var data = temporary.CreateDirectory("data");
        var container = temporary.CreateDirectory("roots");
        var roots = Enumerable.Range(0, 21)
            .Select(index => Directory.CreateDirectory(Path.Combine(container, $"root-{index}")).FullName)
            .ToArray();
        var store = new FileRootStore(data);
        store.Save(roots.Take(20));

        Assert.Throws<InvalidDataException>(() => store.Save(roots));
        Assert.Equal(20, store.Roots.Count);
        Assert.Equal(20, new FileRootStore(data).Roots.Count);
    }
}
