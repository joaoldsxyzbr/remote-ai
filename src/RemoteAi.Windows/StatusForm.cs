using System.Diagnostics;
using RemoteAi.Core;

namespace RemoteAi.Windows;

internal sealed record StatusSnapshot(
    string DeviceId,
    string Status,
    string WorkerHost,
    IReadOnlyList<AppSummary> Apps,
    string DataDirectory);

internal sealed class StatusForm : Form
{
    private readonly Func<StatusSnapshot> _snapshotProvider;
    private readonly FileRootStore _rootStore;
    private readonly Label _statusValue = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, ForeColor = Color.White };
    private readonly TextBox _deviceValue = CreateReadOnlyTextBox();
    private readonly TextBox _workerValue = CreateReadOnlyTextBox();
    private readonly TextBox _dataValue = CreateReadOnlyTextBox();
    private readonly TextBox _rootsValue = CreateReadOnlyTextBox();
    private readonly ListBox _appsList = new() { Dock = DockStyle.Fill, BorderStyle = BorderStyle.FixedSingle, BackColor = UiTheme.Surface, Font = UiTheme.Regular };
    private readonly Label _feedback = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = UiTheme.Muted };
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 1000 };
    private StatusSnapshot _snapshot;
    private string _appsSignature = string.Empty;

    public StatusForm(Func<StatusSnapshot> snapshotProvider, FileRootStore rootStore)
    {
        _snapshotProvider = snapshotProvider;
        _rootStore = rootStore;
        _snapshot = snapshotProvider();
        Text = "Remote AI — Status";
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ClientSize = new Size(780, 540);
        Font = UiTheme.Regular;
        BackColor = UiTheme.Background;
        ForeColor = UiTheme.Text;

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4 };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 80));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 66));
        layout.Controls.Add(CreateHeader(), 0, 0);
        layout.Controls.Add(CreateContent(), 0, 1);
        layout.Controls.Add(_feedback, 0, 2);
        layout.Controls.Add(CreateButtons(), 0, 3);
        Controls.Add(layout);
        _feedback.Padding = new Padding(24, 0, 0, 0);
        _feedback.Text = "Reinicie o aplicativo após editar apps.json.";
        _timer.Tick += (_, _) => RefreshSnapshot();
        _timer.Start();
        RefreshSnapshot();
    }

    private Control CreateHeader()
    {
        var panel = new Panel { Dock = DockStyle.Fill, BackColor = UiTheme.Primary };
        var title = new Label
        {
            Text = $"Remote AI {ProductInfo.Version}",
            Font = UiTheme.Title,
            ForeColor = Color.White,
            Dock = DockStyle.Left,
            Width = 300,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(24, 0, 0, 0)
        };
        _statusValue.Width = 190;
        _statusValue.Dock = DockStyle.Right;
        _statusValue.Font = UiTheme.Regular;
        panel.Controls.Add(title);
        panel.Controls.Add(_statusValue);
        return panel;
    }

    private Control CreateContent()
    {
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 5,
            Padding = new Padding(24, 18, 24, 18),
            BackColor = UiTheme.Surface
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 160));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
        layout.Controls.Add(CreateLabel("Dispositivo"), 0, 0);
        layout.Controls.Add(_deviceValue, 1, 0);
        layout.Controls.Add(CreateLabel("Worker"), 0, 1);
        layout.Controls.Add(_workerValue, 1, 1);
        layout.Controls.Add(CreateLabel("Aplicativos"), 0, 2);
        layout.Controls.Add(_appsList, 1, 2);
        layout.Controls.Add(CreateLabel("Pastas de arquivos"), 0, 3);
        layout.Controls.Add(_rootsValue, 1, 3);
        layout.Controls.Add(CreateLabel("Dados locais"), 0, 4);
        layout.Controls.Add(_dataValue, 1, 4);
        return layout;
    }

    private Control CreateButtons()
    {
        var copy = UiTheme.CreateSecondaryButton("Copiar ID");
        copy.Click += (_, _) =>
        {
            try
            {
                Clipboard.SetText(_snapshot.DeviceId);
                _feedback.Text = "ID do dispositivo copiado.";
            }
            catch (Exception exception)
            {
                _feedback.Text = $"Não foi possível copiar o ID: {exception.Message}";
            }
        };
        var open = UiTheme.CreateSecondaryButton("Abrir pasta de dados");
        open.Width = 180;
        open.Click += (_, _) => OpenDataDirectory();
        var manageRoots = UiTheme.CreateSecondaryButton("Gerenciar pastas");
        manageRoots.Width = 160;
        manageRoots.Click += (_, _) =>
        {
            using var form = new FileRootsForm(_rootStore);
            form.ShowDialog();
            RefreshSnapshot();
        };
        var close = UiTheme.CreatePrimaryButton("Fechar");
        close.DialogResult = DialogResult.OK;
        var panel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(16, 10, 16, 10),
            BackColor = UiTheme.Background
        };
        panel.Controls.Add(close);
        panel.Controls.Add(manageRoots);
        panel.Controls.Add(open);
        panel.Controls.Add(copy);
        AcceptButton = close;
        CancelButton = close;
        return panel;
    }

    private void RefreshSnapshot()
    {
        _snapshot = _snapshotProvider();
        _statusValue.Text = _snapshot.Status;
        _statusValue.BackColor = StatusColor(_snapshot.Status);
        _deviceValue.Text = _snapshot.DeviceId;
        _workerValue.Text = _snapshot.WorkerHost;
        _dataValue.Text = _snapshot.DataDirectory;
        _rootsValue.Text = _rootStore.Roots.Count == 0
            ? "Nenhuma — operações de arquivo bloqueadas"
            : string.Join("; ", _rootStore.Roots);
        var signature = string.Join("|", _snapshot.Apps.Select(app => $"{app.Id}:{app.RequiresApproval}"));
        if (signature == _appsSignature)
        {
            return;
        }

        _appsSignature = signature;
        _appsList.Items.Clear();
        foreach (var app in _snapshot.Apps)
        {
            _appsList.Items.Add($"{app.Name} — {(app.RequiresApproval ? "aprovação manual" : "aprovação automática")}");
        }
    }

    private void OpenDataDirectory()
    {
        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = "explorer.exe",
                UseShellExecute = true
            };
            startInfo.ArgumentList.Add(_snapshot.DataDirectory);
            Process.Start(startInfo);
            _feedback.Text = "Pasta de dados aberta no Explorer.";
        }
        catch (Exception exception)
        {
            _feedback.Text = $"Não foi possível abrir a pasta: {exception.Message}";
        }
    }

    private static Color StatusColor(string status)
    {
        return status switch
        {
            "Conectado" => Color.FromArgb(22, 163, 74),
            "Desconectado" => Color.FromArgb(220, 38, 38),
            _ => Color.FromArgb(217, 119, 6)
        };
    }

    private static Label CreateLabel(string text)
    {
        return new Label
        {
            Text = text,
            ForeColor = UiTheme.Muted,
            Anchor = AnchorStyles.Left,
            AutoSize = true
        };
    }

    private static TextBox CreateReadOnlyTextBox()
    {
        return new TextBox
        {
            ReadOnly = true,
            BorderStyle = BorderStyle.FixedSingle,
            BackColor = UiTheme.Background,
            ForeColor = UiTheme.Text,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 7, 0, 7)
        };
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _timer.Stop();
        _timer.Dispose();
        base.OnFormClosed(e);
    }
}
