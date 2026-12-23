using RemoteAi.Core;

namespace RemoteAi.Core.Tests;

internal static class TestData
{
    public const string ValidJson = """
        {
          "apps": [
            {
              "id": "notepad",
              "name": "Bloco de Notas",
              "executablePath": "C:\\Windows\\System32\\notepad.exe",
              "allowedArgumentSets": [[]],
              "requiresApproval": true,
              "enabled": true
            },
            {
              "id": "calc",
              "name": "Calculadora",
              "executablePath": "C:\\Windows\\System32\\calc.exe",
              "allowedArgumentSets": [[]],
              "requiresApproval": false,
              "enabled": true
            }
          ]
        }
        """;

    public static AppCatalog CreateCatalog()
    {
        return new AppCatalog(AllowlistLoader.Parse(ValidJson));
    }

    public static CommandRequest CreateRequest(string requestId = "req-1", string appId = "notepad")
    {
        return new CommandRequest(requestId, appId, Array.Empty<string>());
    }
}
