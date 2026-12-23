using System.Diagnostics;
using RemoteAi.Windows;
using Xunit;

namespace RemoteAi.Windows.Tests;

public sealed class FilePathGuardTests
{
    [Fact]
    public void ResolveAllowsOnlyApprovedRoots()
    {
        using var temporary = new TemporaryDirectory();
        var root = temporary.CreateDirectory("root");
        var other = temporary.CreateDirectory("other");
        var data = temporary.CreateDirectory("data");
        var file = Path.Combine(root, "arquivo.txt");
        File.WriteAllText(file, "conteúdo");
        var roots = new[] { root };

        Assert.Equal(Path.GetFullPath(file), FilePathGuard.Resolve(file, roots));
        Assert.Equal(Path.GetFullPath(root), FilePathGuard.Resolve(root, roots, true));
        Assert.Throws<UnauthorizedAccessException>(() => FilePathGuard.Resolve(root, roots));
        Assert.Throws<UnauthorizedAccessException>(() =>
            FilePathGuard.Resolve(Path.Combine(other, "arquivo.txt"), roots));
        Assert.Throws<UnauthorizedAccessException>(() =>
            FilePathGuard.Resolve(Path.Combine(root, "..", "other", "arquivo.txt"), roots));
        Assert.Throws<UnauthorizedAccessException>(() =>
            FilePathGuard.Resolve(Path.Combine(root, "arquivo.txt:stream"), roots));
        Assert.Throws<UnauthorizedAccessException>(() => FilePathGuard.ValidateRoot(data, data));
    }

    [Fact]
    public void ResolveRejectsSensitiveNamesInEverySegment()
    {
        using var temporary = new TemporaryDirectory();
        var root = temporary.CreateDirectory("root");
        var data = temporary.CreateDirectory("data");
        var paths = new[]
        {
            ".env",
            ".env.local",
            "id_rsa",
            "id_ed25519",
            "chave.pem",
            "cofre.kdbx",
            ".git/config",
            ".ssh/config",
            Path.Combine("nested", ".env", "arquivo.txt"),
            Path.Combine("nested", "apps.json", "arquivo.txt")
        };

        foreach (var relative in paths)
        {
            var path = Path.Combine(root, relative);
            Assert.Throws<UnauthorizedAccessException>(() => FilePathGuard.Resolve(path, new[] { root }));
        }
    }

    [Fact]
    public void ValidateRootRejectsSystemUncDriveAndMissingPaths()
    {
        using var temporary = new TemporaryDirectory();
        var root = temporary.CreateDirectory("root");
        var data = temporary.CreateDirectory("data");

        Assert.Throws<UnauthorizedAccessException>(() =>
            FilePathGuard.ValidateRoot(Path.GetPathRoot(root)!, data));
        Assert.Throws<UnauthorizedAccessException>(() =>
            FilePathGuard.ValidateRoot(@"\\127.0.0.1\share", data));
        Assert.Throws<UnauthorizedAccessException>(() =>
            FilePathGuard.ValidateRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows), data));
        Assert.Throws<UnauthorizedAccessException>(() =>
            FilePathGuard.ValidateRoot(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), data));
        Assert.Throws<UnauthorizedAccessException>(() =>
            FilePathGuard.ValidateRoot(Path.Combine(data, "interno"), data));
        Assert.Throws<DirectoryNotFoundException>(() =>
            FilePathGuard.ValidateRoot(Path.Combine(temporary.FullName, "inexistente"), data));
    }

    [Fact]
    public async Task ResolveRejectsReparsePointsDuringResolution()
    {
        using var temporary = new TemporaryDirectory();
        var root = temporary.CreateDirectory("root");
        var outside = temporary.CreateDirectory("outside");
        var data = temporary.CreateDirectory("data");
        var link = Path.Combine(root, "link");
        var startInfo = new ProcessStartInfo("cmd.exe")
        {
            CreateNoWindow = true,
            UseShellExecute = false
        };
        startInfo.ArgumentList.Add("/d");
        startInfo.ArgumentList.Add("/c");
        startInfo.ArgumentList.Add("mklink");
        startInfo.ArgumentList.Add("/J");
        startInfo.ArgumentList.Add(link);
        startInfo.ArgumentList.Add(outside);
        using var process = Process.Start(startInfo)!;
        await process.WaitForExitAsync();

        try
        {
            Assert.Equal(0, process.ExitCode);
            Assert.True(FilePathGuard.IsReparsePoint(link));
            Assert.Throws<UnauthorizedAccessException>(() =>
                FilePathGuard.Resolve(Path.Combine(link, "segredo.txt"), new[] { root }));
            Assert.Throws<UnauthorizedAccessException>(() => FilePathGuard.ValidateRoot(link, data));
        }
        finally
        {
            if (Directory.Exists(link))
            {
                Directory.Delete(link);
            }
        }
    }

    [Theory]
    [InlineData(".env ")]
    [InlineData("id_rsa.")]
    [InlineData("chave.pem ")]
    [InlineData(@".ssh \config")]
    [InlineData(@"pasta.\arquivo.txt")]
    [InlineData("normal.txt ")]
    public void ResolveRejectsAmbiguousWindowsNames(string relativePath)
    {
        using var temporary = new TemporaryDirectory();
        var root = temporary.CreateDirectory("root");
        var path = Path.Combine(root, relativePath);

        Assert.Throws<UnauthorizedAccessException>(() => FilePathGuard.Resolve(path, new[] { root }));
    }

    [Fact]
    public void ResolveFuzzingNeverReturnsOutsideRootOrUnexpectedException()
    {
        using var temporary = new TemporaryDirectory();
        var root = temporary.CreateDirectory("root");
        var random = new Random(0x52e107e);
        const string characters = "abZ09 .\\/: *?\"'\0";

        for (var index = 0; index < 750; index++)
        {
            var length = random.Next(0, 65);
            var value = new string(Enumerable.Range(0, length)
                .Select(_ => characters[random.Next(characters.Length)])
                .ToArray());
            try
            {
                var path = random.Next(2) == 0 ? Path.Combine(root, value) : value;
                var resolved = FilePathGuard.Resolve(path, new[] { root });
                Assert.True(FilePathGuard.IsWithin(root, resolved));
                Assert.False(FilePathGuard.IsSensitivePath(resolved));
            }
            catch (Exception exception) when (exception is InvalidDataException or UnauthorizedAccessException or
                ArgumentException or NotSupportedException or IOException)
            {
            }
        }
    }
}
