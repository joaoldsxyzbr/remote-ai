namespace RemoteAi.Windows;

internal sealed class RemoteAiTrayContext : ApplicationContext
{
    private readonly NotifyIcon _icon = new();
    private readonly ContextMenuStrip _menu = new();
    private readonly RemoteAiAgent _agent;
    private readonly Control _invoker;
    private readonly string _deviceId;
    private string _status = "Iniciando";

    public RemoteAiTrayContext(RemoteAiAgent agent, Control invoker, string deviceId)
    {
        _agent = agent;
        _invoker = invoker;
        _deviceId = deviceId;

        var statusItem = _menu.Items.Add("Status");
        statusItem.Click += (_, _) => ShowStatus();
        var exitItem = _menu.Items.Add("Sair");
        exitItem.Click += (_, _) =>
        {
            _icon.Visible = false;
            ExitThread();
        };

        _icon.Icon = SystemIcons.Application;
        _icon.Text = "Remote AI";
        _icon.ContextMenuStrip = _menu;
        _icon.Visible = true;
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
            _invoker.BeginInvoke(() =>
            {
                _status = status;
                _icon.Text = $"Remote AI: {status}";
            });
        }
        catch (Exception)
        {
        }
    }

    private void ShowStatus()
    {
        MessageBox.Show(
            $"Dispositivo: {_deviceId}\nEstado: {_status}\n\nAções somente são executadas após validação da allowlist e aprovação local quando exigida.",
            "Remote AI",
            MessageBoxButtons.OK,
            MessageBoxIcon.Information);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _agent.StatusChanged -= OnStatusChanged;
            _icon.Visible = false;
            _icon.Dispose();
            _menu.Dispose();
        }

        base.Dispose(disposing);
    }
}
