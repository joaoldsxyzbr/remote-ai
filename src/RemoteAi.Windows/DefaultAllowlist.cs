using System.Text.Json;

namespace RemoteAi.Windows;

internal static class DefaultAllowlist
{
    public static string CreateJson()
    {
        var windowsDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var notepadPath = Path.Combine(windowsDirectory, "System32", "notepad.exe");
        var document = new
        {
            apps = new[]
            {
                new
                {
                    id = "notepad",
                    name = "Bloco de Notas",
                    executablePath = notepadPath,
                    allowedArgumentSets = new[] { Array.Empty<string>() },
                    requiresApproval = true,
                    enabled = true
                }
            }
        };
        return JsonSerializer.Serialize(document, new JsonSerializerOptions { WriteIndented = true });
    }
}
