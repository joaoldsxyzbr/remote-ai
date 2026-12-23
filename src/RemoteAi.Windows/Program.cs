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
            if (!File.Exists(allowlistPath))
            {
                File.WriteAllText(allowlistPath, DefaultAllowlist.CreateJson());
            }

            var catalog = new AppCatalog(AllowlistLoader.Load(allowlistPath));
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
            var processor = new CommandProcessor(
                new CommandValidator(catalog),
                new WindowsApprovalService(invoker),
                new WindowsAppExecutor(),
                audit,
                TimeSpan.FromSeconds(65));
            RemoteAiAgent CreateAgent(AgentCredential current) => new(current, catalog, processor);
            var agent = CreateAgent(credential);
            using var tray = new RemoteAiTrayContext(
                agent,
                CreateAgent,
                credentialStore,
                credential,
                invoker,
                catalog,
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
