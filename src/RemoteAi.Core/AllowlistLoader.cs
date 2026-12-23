using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace RemoteAi.Core;

public static partial class AllowlistLoader
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = false
    };

    public static IReadOnlyList<AppDefinition> Load(string path)
    {
        return Parse(File.ReadAllText(path));
    }

    public static IReadOnlyList<AppDefinition> Parse(string json)
    {
        AllowlistDocument? document;
        try
        {
            document = JsonSerializer.Deserialize<AllowlistDocument>(json, SerializerOptions);
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("A allowlist contém JSON inválido.", exception);
        }

        if (document?.Apps is null || document.Apps.Count == 0)
        {
            throw new InvalidDataException("A allowlist deve conter ao menos um aplicativo.");
        }

        var apps = new List<AppDefinition>();
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in document.Apps)
        {
            var app = ParseApp(file);
            if (!ids.Add(app.Id))
            {
                throw new InvalidDataException($"Identificador duplicado: {app.Id}.");
            }

            apps.Add(app);
        }

        return apps;
    }

    private static AppDefinition ParseApp(AppDefinitionFile? file)
    {
        if (file is null)
        {
            throw new InvalidDataException("Aplicativo nulo na allowlist.");
        }

        var id = file.Id?.Trim() ?? string.Empty;
        if (!IdRegex().IsMatch(id))
        {
            throw new InvalidDataException("Identificadores devem usar letras minúsculas, números e hífens.");
        }

        if (string.IsNullOrWhiteSpace(file.Name) || file.Name.Length > 200)
        {
            throw new InvalidDataException($"Nome inválido para {id}.");
        }

        ValidateExecutablePath(file.ExecutablePath, id);
        if (file.RequiresApproval is null || file.Enabled is null)
        {
            throw new InvalidDataException($"{id} deve declarar RequiresApproval e Enabled explicitamente.");
        }

        if (file.AllowedArgumentSets is null || file.AllowedArgumentSets.Count > 16)
        {
            throw new InvalidDataException($"Conjuntos de argumentos inválidos para {id}.");
        }

        var argumentSets = new List<IReadOnlyList<string>>();
        foreach (var set in file.AllowedArgumentSets)
        {
            if (set is null || set.Count > 32 || set.Any(argument => argument is null || argument.Length > 1024 || argument.Contains('\0')))
            {
                throw new InvalidDataException($"Argumentos inválidos para {id}.");
            }

            argumentSets.Add(set.ToArray());
        }

        return new AppDefinition(
            id,
            file.Name.Trim(),
            file.ExecutablePath!,
            argumentSets,
            file.RequiresApproval.Value,
            file.Enabled.Value);
    }

    private static void ValidateExecutablePath(string? path, string id)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Length > 32767 || path.Contains('\0') || path.Contains('%'))
        {
            throw new InvalidDataException($"Caminho inválido para {id}.");
        }

        if (!DrivePathRegex().IsMatch(path) || path.EndsWith('\\') || !path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException($"{id} deve usar um caminho completo de arquivo .exe em uma unidade local.");
        }

        var segments = path[3..].Split('\\', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0 || segments.Any(segment =>
                segment is "." or ".." ||
                segment.IndexOfAny(['<', '>', ':', '"', '/', '|', '?', '*']) >= 0))
        {
            throw new InvalidDataException($"Caminho inseguro para {id}.");
        }
    }

    [GeneratedRegex("^[a-z0-9][a-z0-9-]{0,63}$", RegexOptions.CultureInvariant)]
    private static partial Regex IdRegex();

    [GeneratedRegex("^[A-Za-z]:\\\\", RegexOptions.CultureInvariant)]
    private static partial Regex DrivePathRegex();

    private sealed class AllowlistDocument
    {
        public List<AppDefinitionFile?>? Apps { get; set; }
    }

    private sealed class AppDefinitionFile
    {
        public string? Id { get; set; }
        public string? Name { get; set; }
        public string? ExecutablePath { get; set; }
        public List<List<string>?>? AllowedArgumentSets { get; set; }
        public bool? RequiresApproval { get; set; }
        public bool? Enabled { get; set; }
    }
}
