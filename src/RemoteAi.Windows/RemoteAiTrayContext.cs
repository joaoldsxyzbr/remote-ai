using RemoteAi.Core;

namespace RemoteAi.Windows;

internal sealed class RemoteAiTrayContext : ApplicationContext
{
    private readonly NotifyIcon _icon = new();
    private readonly ContextMenuStrip _menu = new();
    private readonly Control _invoker;
    private readonly Func<AgentCredential, RemoteAiAgent> _agentFactory;
    private readonly DpapiCredentialStore _credentialStore;
    private readonly AppCatalog _catalog;
    private readonly FileRootStore _rootStore;
    private readonly string _dataDirectory;
    private readonly Icon _connectedIcon = TrayIconFactory.Create(TrayIconStatus.Connected);
    private readonly Icon _pendingIcon = TrayIconFactory.Create(TrayIconStatus.Pending);
    private readonly Icon _offlineIcon = TrayIconFactory.Create(TrayIconStatus.Offline);
    private RemoteAiAgent _agent;
    private AgentCredential _credential;
    private string _status = "Iniciando";

    public RemoteAiTrayContext(
        RemoteAiAgent agent,
        Func<AgentCredential, RemoteAiAgent> agentFactory,
        DpapiCredentialStore credentialStore,
        AgentCredential credential,
        Control invoker,
        AppCatalog catalog,
        FileRootStore rootStore,
        string dataDirectory)
    {
        _agent = agent;
        _agentFactory = agentFactory;
        _credentialStore = credentialStore;
        _credential = credential;
        _invoker = invoker;
        _catalog = catalog;
        _rootStore = rootStore;
        _dataDirectory = dataDirectory;

        var statusItem = _menu.Items.Add("Status");
        statusItem.Click += (_, _) => ShowStatus();
        var assistantItem = _menu.Items.Add("Assistente de conexão");
        assistantItem.Click += (_, _) => OpenAssistant();
        var configureItem = _menu.Items.Add("Configurar");
        configureItem.Click += (_, _) => Configure();
        var exitItem = _menu.Items.Add("Sair");
        exitItem.Click += (_, _) =>
        {
            _icon.Visible = false;
            ExitThread();
        };

        _icon.Icon = _pendingIcon;
        _icon.Text = "Remote AI";
        _icon.ContextMenuStrip = _menu;
        _icon.Visible = true;
        _rootStore.Changed += OnRootsChanged;
        _agent.StatusChanged += OnStatusChanged;
        _agent.Start();
    }

    private void OnStatusChanged(string status)
    {
        if (!_invoker.IsHandleCreated || _invoker.IsDisposed)
        {
            return;
        }

        try
        {
            _invoker.BeginInvoke(() => UpdateStatus(status));
        }
        catch (Exception)
        {
        }
    }

    private void UpdateStatus(string status)
    {
        _status = status;
        _icon.Text = $"Remote AI: {status}";
        _icon.Icon = status switch
        {
            "Conectado" => _connectedIcon,
            "Desconectado" => _offlineIcon,
            _ => _pendingIcon
        };
    }

    private void OnRootsChanged()
    {
        if (!_invoker.IsHandleCreated || _invoker.IsDisposed)
        {
            return;
        }

        try
        {
            _invoker.BeginInvoke(() => ReconnectAgent());
        }
        catch (Exception)
        {
        }
    }

    private void ShowStatus()
    {
        using var form = new StatusForm(GetSnapshot, _rootStore);
        form.ShowDialog();
    }

    private void OpenAssistant()
    {
        using var form = new SetupWizardForm();
        if (form.ShowDialog() == DialogResult.OK && form.Credential is not null)
        {
            ApplyCredential(form.Credential);
        }
    }

    private void Configure()
    {
        using var form = new AgentConfigForm(_credential);
        if (form.ShowDialog() == DialogResult.OK && form.Credential is not null)
        {
            ApplyCredential(form.Credential);
        }
    }

    private void ApplyCredential(AgentCredential credential)
    {
        _credentialStore.Save(credential);
        _credential = credential;
        ReconnectAgent();
    }

    private void ReconnectAgent()
    {
        _agent.StatusChanged -= OnStatusChanged;
        _agent.Dispose();
        _agent = _agentFactory(_credential);
        _agent.StatusChanged += OnStatusChanged;
        UpdateStatus("Reconectando");
        _agent.Start();
    }

    private StatusSnapshot GetSnapshot()
    {
        return new StatusSnapshot(
            _credential.DeviceId,
            _status,
            WorkerHost(_credential.WorkerWebSocketUrl),
            _catalog.ListEnabled(),
            _dataDirectory);
    }

    private static string WorkerHost(string url)
    {
        return Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.Host : url;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _rootStore.Changed -= OnRootsChanged;
            _agent.StatusChanged -= OnStatusChanged;
            _agent.Dispose();
            _icon.Visible = false;
            _icon.Dispose();
            _menu.Dispose();
            _connectedIcon.Dispose();
            _pendingIcon.Dispose();
            _offlineIcon.Dispose();
        }

        base.Dispose(disposing);
    }
}
