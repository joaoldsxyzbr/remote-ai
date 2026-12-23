using System.Text;
using System.Text.Json;
using RemoteAi.Core;
using RemoteAi.Windows;
using Xunit;

namespace RemoteAi.Windows.Tests;

public sealed class FileModuleHandlersTests
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    [Fact]
    public async Task WritesReadsListsAndDeletesRealFile()
    {
        using var temporary = new TemporaryDirectory();
        var data = temporary.CreateDirectory("data");
        var root = temporary.CreateDirectory("root");
        var store = CreateStore(data, root);
        var path = Path.Combine(root, "texto.txt");
        const string content = "Olá 😀";
        var write = new WriteFileHandler(store);
        var writeRequest = Request(path, content);

        var writeValidation = await write.ValidateAsync(writeRequest, CancellationToken.None);
        Assert.True(writeValidation.Success);
        Assert.True(writeValidation.RequiresApproval);
        Assert.NotNull(writeValidation.Approval);
        Assert.DoesNotContain(content, writeValidation.AuditArgumentsJson);
        var written = Data(await write.ExecuteAsync(writeRequest, CancellationToken.None));
        Assert.Equal(Encoding.UTF8.GetByteCount(content), written.GetProperty("sizeBytes").GetInt32());
        Assert.Equal(content, File.ReadAllText(path));

        File.WriteAllText(Path.Combine(root, ".env"), "segredo");
        File.WriteAllText(Path.Combine(root, "chave.pem"), "segredo");
        var read = new ReadFileHandler(store);
        var readRequest = Request(path);
        var readValidation = await read.ValidateAsync(readRequest, CancellationToken.None);
        Assert.True(readValidation.Success);
        Assert.True(readValidation.RequiresApproval);
        var readData = Data(await read.ExecuteAsync(readRequest, CancellationToken.None));
        Assert.Equal(content, readData.GetProperty("content").GetString());

        var list = new ListDirectoryHandler(store);
        var listRequest = Request(root);
        var listValidation = await list.ValidateAsync(listRequest, CancellationToken.None);
        Assert.True(listValidation.Success);
        Assert.False(listValidation.RequiresApproval);
        var listData = Data(await list.ExecuteAsync(listRequest, CancellationToken.None));
        var names = listData.GetProperty("entries").EnumerateArray()
            .Select(entry => entry.GetProperty("name").GetString())
            .ToArray();
        Assert.Contains("texto.txt", names);
        Assert.DoesNotContain(".env", names);
        Assert.DoesNotContain("chave.pem", names);

        var delete = new DeleteFileHandler(store);
        var deleteRequest = Request(path);
        var deleteValidation = await delete.ValidateAsync(deleteRequest, CancellationToken.None);
        Assert.True(deleteValidation.Success);
        Assert.True(deleteValidation.RequiresApproval);
        await delete.ExecuteAsync(deleteRequest, CancellationToken.None);
        Assert.False(File.Exists(path));
    }

    [Fact]
    public async Task WritesAndReadsEmptyFile()
    {
        using var temporary = new TemporaryDirectory();
        var data = temporary.CreateDirectory("data");
        var root = temporary.CreateDirectory("root");
        var store = CreateStore(data, root);
        var path = Path.Combine(root, "vazio.txt");
        var write = new WriteFileHandler(store);
        var writeRequest = Request(path, "");
        Assert.True((await write.ValidateAsync(writeRequest, CancellationToken.None)).Success);

        await write.ExecuteAsync(writeRequest, CancellationToken.None);
        Assert.Equal(0, new FileInfo(path).Length);

        var read = new ReadFileHandler(store);
        var readRequest = Request(path);
        Assert.True((await read.ValidateAsync(readRequest, CancellationToken.None)).Success);
        var result = Data(await read.ExecuteAsync(readRequest, CancellationToken.None));
        Assert.Equal("", result.GetProperty("content").GetString());
    }

    [Fact]
    public async Task EmptyRootsDenyEveryFileOperation()
    {
        using var temporary = new TemporaryDirectory();
        var data = temporary.CreateDirectory("data");
        var root = temporary.CreateDirectory("root");
        var path = Path.Combine(root, "arquivo.txt");
        File.WriteAllText(path, "conteúdo");
        var store = new FileRootStore(data);

        var validations = new[]
        {
            await new ReadFileHandler(store).ValidateAsync(Request(path), CancellationToken.None),
            await new WriteFileHandler(store).ValidateAsync(Request(path, "novo"), CancellationToken.None),
            await new DeleteFileHandler(store).ValidateAsync(Request(path), CancellationToken.None),
            await new ListDirectoryHandler(store).ValidateAsync(Request(root), CancellationToken.None)
        };

        Assert.All(validations, validation =>
        {
            Assert.False(validation.Success);
            Assert.False(validation.RequiresApproval);
        });
        Assert.Equal("conteúdo", File.ReadAllText(path));
    }

    [Fact]
    public async Task EnforcesOneMiBAndStrictUtf8()
    {
        using var temporary = new TemporaryDirectory();
        var data = temporary.CreateDirectory("data");
        var root = temporary.CreateDirectory("root");
        var store = CreateStore(data, root);
        var write = new WriteFileHandler(store);
        var read = new ReadFileHandler(store);
        var exactPath = Path.Combine(root, "exato.txt");
        var exactContent = new string('a', 1048576);
        var exactRequest = Request(exactPath, exactContent);

        Assert.True((await write.ValidateAsync(exactRequest, CancellationToken.None)).Success);
        await write.ExecuteAsync(exactRequest, CancellationToken.None);
        Assert.Equal(1048576, new FileInfo(exactPath).Length);
        var exactRead = Request(exactPath);
        Assert.True((await read.ValidateAsync(exactRead, CancellationToken.None)).Success);
        var exactData = Data(await read.ExecuteAsync(exactRead, CancellationToken.None));
        Assert.Equal(1048576, exactData.GetProperty("content").GetString()!.Length);

        var tooLargeWrite = Request(Path.Combine(root, "grande.txt"), new string('a', 1048577));
        Assert.False((await write.ValidateAsync(tooLargeWrite, CancellationToken.None)).Success);
        var oversizedPath = Path.Combine(root, "oversized.txt");
        File.WriteAllBytes(oversizedPath, new byte[1048577]);
        var oversizedRead = Request(oversizedPath);
        Assert.False((await read.ValidateAsync(oversizedRead, CancellationToken.None)).Success);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => read.ExecuteAsync(oversizedRead, CancellationToken.None));

        var invalidUtf8Path = Path.Combine(root, "invalido.txt");
        File.WriteAllBytes(invalidUtf8Path, new byte[] { 0xF0, 0x28, 0x8C, 0x28 });
        var invalidUtf8Read = Request(invalidUtf8Path);
        Assert.True((await read.ValidateAsync(invalidUtf8Read, CancellationToken.None)).Success);
        await Assert.ThrowsAsync<DecoderFallbackException>(() => read.ExecuteAsync(invalidUtf8Read, CancellationToken.None));
        var invalidUnicodeWrite = Request(Path.Combine(root, "unicode.txt"), "\uD800");
        Assert.False((await write.ValidateAsync(invalidUnicodeWrite, CancellationToken.None)).Success);
    }

    [Fact]
    public async Task ListDirectoryFiltersSensitiveEntriesAndReportsTruncation()
    {
        using var temporary = new TemporaryDirectory();
        var data = temporary.CreateDirectory("data");
        var root = temporary.CreateDirectory("root");
        var store = CreateStore(data, root);
        for (var index = 0; index < 205; index++)
        {
            File.WriteAllText(Path.Combine(root, $"arquivo-{index:D3}.txt"), "x");
        }

        File.WriteAllText(Path.Combine(root, ".env"), "segredo");
        File.WriteAllText(Path.Combine(root, "chave.pem"), "segredo");
        Directory.CreateDirectory(Path.Combine(root, ".git"));
        var list = new ListDirectoryHandler(store);
        var request = Request(root);

        Assert.True((await list.ValidateAsync(request, CancellationToken.None)).Success);
        var result = Data(await list.ExecuteAsync(request, CancellationToken.None));
        var entries = result.GetProperty("entries");
        var names = entries.EnumerateArray().Select(entry => entry.GetProperty("name").GetString()).ToArray();

        Assert.Equal(200, entries.GetArrayLength());
        Assert.True(result.GetProperty("truncated").GetBoolean());
        Assert.DoesNotContain(".env", names);
        Assert.DoesNotContain("chave.pem", names);
        Assert.DoesNotContain(".git", names);
    }

    [Fact]
    public async Task ExecutionRevalidatesRootsAndDeleteNeverRemovesDirectories()
    {
        using var temporary = new TemporaryDirectory();
        var data = temporary.CreateDirectory("data");
        var root = temporary.CreateDirectory("root");
        var store = CreateStore(data, root);
        var path = Path.Combine(root, "arquivo.txt");
        var write = new WriteFileHandler(store);
        var request = Request(path, "conteúdo");

        Assert.True((await write.ValidateAsync(request, CancellationToken.None)).Success);
        store.Remove(root);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => write.ExecuteAsync(request, CancellationToken.None));

        store.Add(root);
        var directory = Directory.CreateDirectory(Path.Combine(root, "pasta")).FullName;
        var delete = new DeleteFileHandler(store);
        var deleteRequest = Request(directory);
        Assert.False((await delete.ValidateAsync(deleteRequest, CancellationToken.None)).Success);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => delete.ExecuteAsync(deleteRequest, CancellationToken.None));
        Assert.True(Directory.Exists(directory));
    }

    [Fact]
    public async Task ListDirectoryRejectsEnumeratorResultOutsideRoot()
    {
        using var temporary = new TemporaryDirectory();
        var data = temporary.CreateDirectory("data");
        var root = temporary.CreateDirectory("root");
        var outside = temporary.CreateDirectory("outside");
        var store = CreateStore(data, root);
        var directory = Directory.CreateDirectory(Path.Combine(root, "pasta")).FullName;
        var outsideFile = Path.Combine(outside, "segredo.txt");
        File.WriteAllText(outsideFile, "segredo");
        var list = new ListDirectoryHandler(store, _ => new[] { outsideFile });
        var request = Request(directory);
        Assert.True((await list.ValidateAsync(request, CancellationToken.None)).Success);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            list.ExecuteAsync(request, CancellationToken.None));
    }

    [Fact]
    public async Task ExecutionRequiresSuccessfulValidation()
    {
        using var temporary = new TemporaryDirectory();
        var data = temporary.CreateDirectory("data");
        var root = temporary.CreateDirectory("root");
        var store = CreateStore(data, root);
        var path = Path.Combine(root, "arquivo.txt");
        File.WriteAllText(path, "conteúdo");
        var read = new ReadFileHandler(store);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            read.ExecuteAsync(Request(path), CancellationToken.None));
        Assert.Equal("conteúdo", File.ReadAllText(path));
    }

    [Fact]
    public async Task ReadRejectsFileRecreatedAfterValidation()
    {
        using var temporary = new TemporaryDirectory();
        var data = temporary.CreateDirectory("data");
        var root = temporary.CreateDirectory("root");
        var store = CreateStore(data, root);
        var path = Path.Combine(root, "arquivo.txt");
        File.WriteAllText(path, "original");
        var read = new ReadFileHandler(store);
        var request = Request(path);
        Assert.True((await read.ValidateAsync(request, CancellationToken.None)).Success);

        File.Delete(path);
        File.WriteAllText(path, "substituto-maior");
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(1));

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => read.ExecuteAsync(request, CancellationToken.None));
        Assert.Equal("substituto-maior", File.ReadAllText(path));
    }

    [Fact]
    public async Task WriteRejectsFileCreatedAfterValidation()
    {
        using var temporary = new TemporaryDirectory();
        var data = temporary.CreateDirectory("data");
        var root = temporary.CreateDirectory("root");
        var store = CreateStore(data, root);
        var path = Path.Combine(root, "novo.txt");
        var write = new WriteFileHandler(store);
        var request = Request(path, "aprovado");
        Assert.True((await write.ValidateAsync(request, CancellationToken.None)).Success);

        File.WriteAllText(path, "externo");

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => write.ExecuteAsync(request, CancellationToken.None));
        Assert.Equal("externo", File.ReadAllText(path));
    }

    [Fact]
    public async Task DeleteRejectsFileRecreatedAfterValidation()
    {
        using var temporary = new TemporaryDirectory();
        var data = temporary.CreateDirectory("data");
        var root = temporary.CreateDirectory("root");
        var store = CreateStore(data, root);
        var path = Path.Combine(root, "arquivo.txt");
        File.WriteAllText(path, "original");
        var delete = new DeleteFileHandler(store);
        var request = Request(path);
        Assert.True((await delete.ValidateAsync(request, CancellationToken.None)).Success);

        File.Delete(path);
        File.WriteAllText(path, "substituto");
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(1));

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => delete.ExecuteAsync(request, CancellationToken.None));
        Assert.Equal("substituto", File.ReadAllText(path));
    }

    private static FileRootStore CreateStore(string data, string root)
    {
        var store = new FileRootStore(data);
        store.Add(root);
        return store;
    }

    private static ModuleRequest Request(params string[] arguments)
    {
        return new ModuleRequest($"req-{Guid.NewGuid():N}", "test_operation", arguments);
    }

    private static JsonElement Data(ModuleExecutionResult result)
    {
        return JsonDocument.Parse(JsonSerializer.Serialize(result.Data, JsonOptions)).RootElement.Clone();
    }
}
