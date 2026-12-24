using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace RemoteAi.Windows;

internal sealed record AgentCredential(string DeviceId, string DeviceToken, string WorkerWebSocketUrl);

internal sealed class DpapiCredentialStore
{
    private readonly string _path;
    private readonly JsonSerializerOptions _jsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public DpapiCredentialStore(string dataDirectory)
    {
        _path = Path.Combine(dataDirectory, "agent-credential.json");
    }

    public AgentCredential? Load()
    {
        if (!File.Exists(_path))
        {
            return null;
        }

        var file = JsonSerializer.Deserialize<CredentialFile>(File.ReadAllText(_path), _jsonOptions)
            ?? throw new InvalidDataException("Credencial local inválida.");
        var token = ProtectedData.Unprotect(
            Convert.FromBase64String(file.EncryptedToken),
            null,
            DataProtectionScope.CurrentUser);
        return new AgentCredential(file.DeviceId, Encoding.UTF8.GetString(token), file.WorkerWebSocketUrl);
    }

    public void Save(AgentCredential credential)
    {
        var encryptedToken = ProtectedData.Protect(
            Encoding.UTF8.GetBytes(credential.DeviceToken),
            null,
            DataProtectionScope.CurrentUser);
        var file = new CredentialFile
        {
            DeviceId = credential.DeviceId,
            WorkerWebSocketUrl = credential.WorkerWebSocketUrl,
            EncryptedToken = Convert.ToBase64String(encryptedToken)
        };
        File.WriteAllText(_path, JsonSerializer.Serialize(file, _jsonOptions));
    }

    private sealed class CredentialFile
    {
        public string DeviceId { get; set; } = string.Empty;
        public string WorkerWebSocketUrl { get; set; } = string.Empty;
        public string EncryptedToken { get; set; } = string.Empty;
    }
}
