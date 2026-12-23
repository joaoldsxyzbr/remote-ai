using System.Text;
using System.Text.Json;
using RemoteAi.Core;

namespace RemoteAi.Windows;

internal abstract class FileHandlerBase : IModuleHandler
{
    private readonly FileRootStore _store;

    protected FileHandlerBase(FileRootStore store)
    {
        _store = store;
    }

    public abstract string Operation { get; }
    public abstract Task<ModuleValidationResult> ValidateAsync(ModuleRequest request, CancellationToken cancellationToken);
    public abstract Task<ModuleExecutionResult> ExecuteAsync(ModuleRequest request, CancellationToken cancellationToken);

    protected string Resolve(string path, bool allowRoot = false)
    {
        return FilePathGuard.Resolve(path, _store.Roots, allowRoot);
    }

    protected static string Argument(ModuleRequest request, int index, int expectedCount)
    {
        if (request.Arguments.Count != expectedCount)
        {
            throw new InvalidDataException($"A operação exige {expectedCount} argumento(s).");
        }

        return request.Arguments[index] ?? throw new InvalidDataException("Argumento nulo.");
    }

    protected static ModuleValidationResult Success(
        ModuleRequest request,
        string operation,
        string subject,
        IReadOnlyList<string> details,
        string auditPath,
        bool requiresApproval)
    {
        var approval = requiresApproval
            ? new ApprovalRequest(request.RequestId, operation, subject, details)
            : null;
        return new ModuleValidationResult(true, null, requiresApproval, approval, Audit(auditPath));
    }

    protected static ModuleValidationResult Denied(string error, string path)
    {
        return new ModuleValidationResult(false, error, false, null, Audit(path));
    }

    protected static string Audit(string path)
    {
        return JsonSerializer.Serialize(new[] { path });
    }

    protected static bool IsFileError(Exception exception)
    {
        return exception is UnauthorizedAccessException or InvalidDataException or IOException or ArgumentException or NotSupportedException;
    }
}

internal sealed class ListDirectoryHandler : FileHandlerBase
{
    public ListDirectoryHandler(FileRootStore store) : base(store) { }
    public override string Operation => "list_directory";

    public override Task<ModuleValidationResult> ValidateAsync(ModuleRequest request, CancellationToken cancellationToken)
    {
        var path = Argument(request, 0, 1);
        try
        {
            var fullPath = Resolve(path, true);
            if (!Directory.Exists(fullPath))
            {
                throw new DirectoryNotFoundException("O diretório não existe.");
            }

            return Task.FromResult(Success(request, Operation, fullPath, [], fullPath, false));
        }
        catch (Exception exception) when (IsFileError(exception))
        {
            return Task.FromResult(Denied(exception.Message, path));
        }
    }

    public override Task<ModuleExecutionResult> ExecuteAsync(ModuleRequest request, CancellationToken cancellationToken)
    {
        var fullPath = Resolve(Argument(request, 0, 1), true);
        var entries = Directory.EnumerateFileSystemEntries(fullPath)
            .Where(entry => !FilePathGuard.IsSensitivePath(entry) && !FilePathGuard.IsReparsePoint(entry))
            .Take(201)
            .ToArray();
        var items = entries.Take(200).Select(entry =>
        {
            var isDirectory = Directory.Exists(entry);
            return new
            {
                name = Path.GetFileName(entry),
                type = isDirectory ? "directory" : "file",
                sizeBytes = isDirectory ? 0 : new FileInfo(entry).Length,
                lastWriteTimeUtc = isDirectory ? Directory.GetLastWriteTimeUtc(entry) : File.GetLastWriteTimeUtc(entry)
            };
        }).ToArray();
        return Task.FromResult(new ModuleExecutionResult("Diretório listado.", new
        {
            path = fullPath,
            entries = items,
            truncated = entries.Length > 200
        }));
    }
}

internal sealed class ReadFileHandler : FileHandlerBase
{
    private const int MaximumBytes = 1048576;
    public ReadFileHandler(FileRootStore store) : base(store) { }
    public override string Operation => "read_file";

    public override Task<ModuleValidationResult> ValidateAsync(ModuleRequest request, CancellationToken cancellationToken)
    {
        var path = Argument(request, 0, 1);
        try
        {
            var fullPath = Resolve(path);
            var info = new FileInfo(fullPath);
            if (!info.Exists)
            {
                throw new FileNotFoundException("O arquivo não existe.", fullPath);
            }
            if (info.Length > MaximumBytes)
            {
                throw new InvalidDataException("O limite de leitura é de 1 MiB.");
            }

            return Task.FromResult(Success(
                request,
                Operation,
                fullPath,
                new[] { $"Leitura de {info.Length} bytes.", "O conteúdo será enviado ao Worker após a aprovação." },
                fullPath,
                true));
        }
        catch (Exception exception) when (IsFileError(exception))
        {
            return Task.FromResult(Denied(exception.Message, path));
        }
    }

    public override async Task<ModuleExecutionResult> ExecuteAsync(ModuleRequest request, CancellationToken cancellationToken)
    {
        var fullPath = Resolve(Argument(request, 0, 1));
        var info = new FileInfo(fullPath);
        if (!info.Exists || info.Length > MaximumBytes)
        {
            throw new InvalidDataException("Arquivo inexistente ou acima do limite de 1 MiB.");
        }

        var bytes = await ReadLimitedAsync(fullPath, cancellationToken);
        var content = new UTF8Encoding(false, true).GetString(bytes);
        return new ModuleExecutionResult("Arquivo lido.", new
        {
            path = fullPath,
            sizeBytes = bytes.Length,
            content
        });
    }

    private static async Task<byte[]> ReadLimitedAsync(string path, CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            4096,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        if (stream.Length > MaximumBytes)
        {
            throw new InvalidDataException("O limite de leitura é de 1 MiB.");
        }

        var buffer = new byte[MaximumBytes + 1];
        var total = 0;
        while (total < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(total, buffer.Length - total), cancellationToken);
            if (read == 0)
            {
                break;
            }

            total += read;
        }

        if (total > MaximumBytes)
        {
            throw new InvalidDataException("O limite de leitura é de 1 MiB.");
        }

        Array.Resize(ref buffer, total);
        return buffer;
    }
}

internal sealed class WriteFileHandler : FileHandlerBase
{
    private const int MaximumBytes = 1048576;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    public WriteFileHandler(FileRootStore store) : base(store) { }
    public override string Operation => "write_file";

    public override Task<ModuleValidationResult> ValidateAsync(ModuleRequest request, CancellationToken cancellationToken)
    {
        var path = Argument(request, 0, 2);
        var content = Argument(request, 1, 2);
        try
        {
            var fullPath = Resolve(path);
            var byteCount = StrictUtf8.GetByteCount(content);
            if (byteCount > MaximumBytes)
            {
                throw new InvalidDataException("O limite de escrita é de 1 MiB.");
            }
            if (!Directory.Exists(Path.GetDirectoryName(fullPath)))
            {
                throw new DirectoryNotFoundException("A pasta de destino não existe.");
            }
            if (Directory.Exists(fullPath))
            {
                throw new InvalidDataException("O destino é um diretório.");
            }

            return Task.FromResult(Success(
                request,
                Operation,
                fullPath,
                new[] { $"Escrita de {byteCount} bytes.", "O conteúdo não será registrado na auditoria." },
                fullPath,
                true));
        }
        catch (Exception exception) when (IsFileError(exception))
        {
            return Task.FromResult(Denied(exception.Message, path));
        }
    }

    public override async Task<ModuleExecutionResult> ExecuteAsync(ModuleRequest request, CancellationToken cancellationToken)
    {
        var fullPath = Resolve(Argument(request, 0, 2));
        var content = Argument(request, 1, 2);
        var byteCount = StrictUtf8.GetByteCount(content);
        if (byteCount > MaximumBytes || !Directory.Exists(Path.GetDirectoryName(fullPath)) || Directory.Exists(fullPath))
        {
            throw new InvalidDataException("Destino ou conteúdo inválido.");
        }

        await File.WriteAllTextAsync(fullPath, content, StrictUtf8, cancellationToken);
        return new ModuleExecutionResult("Arquivo gravado.", new { path = fullPath, sizeBytes = byteCount });
    }
}

internal sealed class DeleteFileHandler : FileHandlerBase
{
    public DeleteFileHandler(FileRootStore store) : base(store) { }
    public override string Operation => "delete_file";

    public override Task<ModuleValidationResult> ValidateAsync(ModuleRequest request, CancellationToken cancellationToken)
    {
        var path = Argument(request, 0, 1);
        try
        {
            var fullPath = Resolve(path);
            if (!File.Exists(fullPath))
            {
                throw new FileNotFoundException("O arquivo não existe.", fullPath);
            }

            return Task.FromResult(Success(
                request,
                Operation,
                fullPath,
                new[] { "Exclusão permanente.", "Somente o arquivo indicado; nenhuma exclusão recursiva." },
                fullPath,
                true));
        }
        catch (Exception exception) when (IsFileError(exception))
        {
            return Task.FromResult(Denied(exception.Message, path));
        }
    }

    public override Task<ModuleExecutionResult> ExecuteAsync(ModuleRequest request, CancellationToken cancellationToken)
    {
        var fullPath = Resolve(Argument(request, 0, 1));
        if (!File.Exists(fullPath))
        {
            throw new FileNotFoundException("O arquivo não existe.", fullPath);
        }

        File.Delete(fullPath);
        return Task.FromResult(new ModuleExecutionResult("Arquivo excluído.", new { path = fullPath, deleted = true }));
    }
}
