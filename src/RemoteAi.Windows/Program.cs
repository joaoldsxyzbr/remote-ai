using RemoteAi.Core;

namespace RemoteAi.Windows;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        var dataDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "RemoteAi");
        Directory.CreateDirectory(dataDirectory);
        SqliteAuditLog? audit = null;
        try
        {
            var allowlistPath = Path.Combine(dataDirectory, "apps.json");
            var allowlist = AllowlistStore.Load(allowlistPath);
            var catalog = allowlist.Catalog;
            var rootStore = new FileRootStore(dataDirectory);
            var warnings = new[] { allowlist.RecoveryWarning, rootStore.RecoveryWarning }
                .Where(warning => !string.IsNullOrWhiteSpace(warning))
                .Select(warning => warning!)
                .ToArray();
            if (warnings.Length > 0)
            {
                MessageBox.Show(
                    string.Join(Environment.NewLine, warnings),
                    "Remote AI — recuperação segura",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }
            audit = new SqliteAuditLog($"Data Source={Path.Combine(dataDirectory, "audit.db")}");
            audit.InitializeAsync().GetAwaiter().GetResult();
            var credentialStore = new DpapiCredentialStore(dataDirectory);
            var credential = credentialStore.Load();
            if (credential is null)
            {
                using var form = new AgentConfigForm();
                if (form.ShowDialog() != DialogResult.OK || form.Credential is null)
                {
                    return;
                }

                credential = form.Credential;
                credentialStore.Save(credential);
            }

            using var invoker = new Control();
            _ = invoker.Handle;
            var approval = new WindowsApprovalService(invoker);
            var processor = new CommandProcessor(
                new CommandValidator(catalog),
                approval,
                new WindowsAppExecutor(),
                audit,
                TimeSpan.FromSeconds(65));
            var modules = new ModuleProcessor(
                new IModuleHandler[]
                {
                    new GetSystemInfoHandler(),
                    new ListProcessesHandler(),
                    new StopProcessHandler(),
                    new ListDirectoryHandler(rootStore),
                    new ReadFileHandler(rootStore),
                    new WriteFileHandler(rootStore),
                    new DeleteFileHandler(rootStore)
                },
                approval,
                audit,
                TimeSpan.FromSeconds(65));
            RemoteAiAgent CreateAgent(AgentCredential current) => new(current, catalog, processor, modules, rootStore);
            var agent = CreateAgent(credential);
            using var tray = new RemoteAiTrayContext(
                agent,
                CreateAgent,
                credentialStore,
                credential,
                invoker,
                catalog,
                rootStore,
                dataDirectory);
            Application.Run(tray);
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                $"Não foi possível iniciar o Remote AI: {exception.Message}",
                "Remote AI",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
        finally
        {
            audit?.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }
}
