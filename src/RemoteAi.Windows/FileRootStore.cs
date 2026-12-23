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

    public FileRootStore(string dataDirectory)
    {
        _dataDirectory = dataDirectory;
        _path = Path.Combine(dataDirectory, "files.json");
        if (File.Exists(_path))
        {
            var document = JsonSerializer.Deserialize<RootDocument>(File.ReadAllText(_path))
                ?? throw new InvalidDataException("Configuração de pastas inválida.");
            Save(document.Roots ?? []);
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

    private sealed class RootDocument
    {
        public IReadOnlyList<string>? Roots { get; set; }
    }
}
