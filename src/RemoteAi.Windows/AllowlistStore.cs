using RemoteAi.Core;

namespace RemoteAi.Windows;

internal sealed record AllowlistLoadResult(AppCatalog Catalog, string? RecoveryWarning);

internal static class AllowlistStore
{
    private const string EmptyJson = "{\"apps\":[]}";

    public static AllowlistLoadResult Load(string path)
    {
        var directory = Path.GetDirectoryName(path)
            ?? throw new InvalidDataException("A allowlist não possui diretório válido.");
        Directory.CreateDirectory(directory);
        if (!File.Exists(path))
        {
            File.WriteAllText(path, DefaultAllowlist.CreateJson());
        }

        try
        {
            return new AllowlistLoadResult(new AppCatalog(AllowlistLoader.Load(path)), null);
        }
        catch (Exception exception) when (IsRecoveryError(exception))
        {
            return Recover(path, exception);
        }
    }

    private static AllowlistLoadResult Recover(string path, Exception exception)
    {
        var directory = Path.GetDirectoryName(path)!;
        string backupPath;
        try
        {
            backupPath = Path.Combine(
                directory,
                $"apps.json.corrupt-{DateTimeOffset.UtcNow:yyyyMMddTHHmmssfffZ}-{Guid.NewGuid():N}");
            File.Copy(path, backupPath);
        }
        catch (Exception backupException) when (IsRecoveryError(backupException))
        {
            return new AllowlistLoadResult(
                new AppCatalog([]),
                $"Allowlist inválida e backup falhou: {backupException.Message} Nenhum aplicativo foi liberado.");
        }

        try
        {
            File.WriteAllText(path, EmptyJson);
        }
        catch (Exception saveException) when (IsRecoveryError(saveException))
        {
            return new AllowlistLoadResult(
                new AppCatalog([]),
                $"Allowlist inválida preservada em {Path.GetFileName(backupPath)}, mas a limpeza falhou: {saveException.Message} Nenhum aplicativo foi liberado.");
        }

        return new AllowlistLoadResult(
            new AppCatalog([]),
            $"Allowlist inválida preservada em {Path.GetFileName(backupPath)}; nenhum aplicativo foi liberado. Detalhe: {exception.Message}");
    }

    private static bool IsRecoveryError(Exception exception)
    {
        return exception is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException;
    }
}
