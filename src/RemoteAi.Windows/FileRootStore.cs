using System.Text.Json;

namespace RemoteAi.Windows;

internal sealed class FileRootStore
{
    private readonly string _dataDirectory;
    private readonly string _path;
    private readonly object _sync = new();
    private readonly JsonSerializerOptions _jsonOptions = new() { WriteIndented = true };
    private IReadOnlyList<string> _roots = [];

    public event Action? Changed;

    public string? RecoveryWarning { get; private set; }

    public FileRootStore(string dataDirectory)
    {
        _dataDirectory = dataDirectory;
        _path = Path.Combine(dataDirectory, "files.json");
        Directory.CreateDirectory(dataDirectory);
        if (!File.Exists(_path))
        {
            return;
        }

        try
        {
            var document = JsonSerializer.Deserialize<RootDocument>(File.ReadAllText(_path))
                ?? throw new InvalidDataException("Configuração de pastas inválida.");
            Save(document.Roots ?? []);
        }
        catch (Exception exception) when (IsRecoveryError(exception))
        {
            Recover(exception);
        }
    }

    public IReadOnlyList<string> Roots
    {
        get
        {
            lock (_sync)
            {
                return _roots;
            }
        }
    }

    public void Add(string path)
    {
        var fullPath = FilePathGuard.ValidateRoot(path, _dataDirectory);
        if (Roots.Contains(fullPath, StringComparer.OrdinalIgnoreCase))
        {
            return;
        }

        Save(Roots.Concat(new[] { fullPath }));
    }

    public void Remove(string path)
    {
        Save(Roots.Where(root => !root.Equals(path, StringComparison.OrdinalIgnoreCase)));
    }

    public void Save(IEnumerable<string> roots)
    {
        var validated = roots
            .Select(root => FilePathGuard.ValidateRoot(root, _dataDirectory))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (validated.Length > 20)
        {
            throw new InvalidDataException("O limite é de 20 pastas liberadas.");
        }

        var temporaryPath = _path + ".tmp";
        File.WriteAllText(temporaryPath, JsonSerializer.Serialize(new RootDocument { Roots = validated }, _jsonOptions));
        File.Move(temporaryPath, _path, true);
        lock (_sync)
        {
            _roots = validated;
        }
        Changed?.Invoke();
    }

    private void Recover(Exception exception)
    {
        string backupPath;
        try
        {
            backupPath = Path.Combine(
                _dataDirectory,
                $"files.json.corrupt-{DateTimeOffset.UtcNow:yyyyMMddTHHmmssfffZ}-{Guid.NewGuid():N}");
            File.Copy(_path, backupPath);
        }
        catch (Exception backupException) when (IsRecoveryError(backupException))
        {
            _roots = [];
            RecoveryWarning = $"Configuração de pastas inválida e backup falhou: {backupException.Message} Nenhuma pasta foi liberada.";
            return;
        }

        try
        {
            Save([]);
            RecoveryWarning = $"Configuração de pastas inválida preservada em {Path.GetFileName(backupPath)}; nenhuma pasta foi liberada. Detalhe: {exception.Message}";
        }
        catch (Exception saveException) when (IsRecoveryError(saveException))
        {
            _roots = [];
            RecoveryWarning = $"Configuração de pastas inválida preservada em {Path.GetFileName(backupPath)}, mas a limpeza falhou: {saveException.Message} Nenhuma pasta foi liberada.";
        }
    }

    private static bool IsRecoveryError(Exception exception)
    {
        return exception is JsonException or InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException;
    }

    private sealed class RootDocument
    {
        public IReadOnlyList<string>? Roots { get; set; }
    }
}
