using System.Text.RegularExpressions;

namespace RemoteAi.Windows;

internal sealed class AgentConfigForm : Form
{
    private readonly AgentCredential? _existing;
    private readonly TextBox _url = new() { Dock = DockStyle.Fill };
    private readonly TextBox _deviceId = new() { Dock = DockStyle.Fill };
    private readonly TextBox _token = new() { Dock = DockStyle.Fill, UseSystemPasswordChar = true };

    public AgentConfigForm(AgentCredential? existing = null)
    {
        _existing = existing;
        Text = existing is null ? "Configurar Remote AI" : "Reconectar Remote AI";
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ClientSize = new Size(580, 280);
        Font = UiTheme.Regular;
        BackColor = UiTheme.Background;
        ForeColor = UiTheme.Text;

        var header = new Label
        {
            Text = "Conexão com o Worker",
            Font = UiTheme.Title,
            ForeColor = UiTheme.Text,
            Dock = DockStyle.Top,
            Height = 70,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(24, 0, 0, 0)
        };
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 4,
            Padding = new Padding(24, 0, 24, 20)
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 170));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.Controls.Add(CreateLabel("URL WebSocket"), 0, 0);
        layout.Controls.Add(_url, 1, 0);
        layout.Controls.Add(CreateLabel("ID do dispositivo"), 0, 1);
        layout.Controls.Add(_deviceId, 1, 1);
        layout.Controls.Add(CreateLabel("Token do dispositivo"), 0, 2);
        layout.Controls.Add(_token, 1, 2);
        ConfigureTextBox(_url, "wss://seu-worker.conta.workers.dev/agent");
        ConfigureTextBox(_deviceId, "pc-pessoal");
        ConfigureTextBox(_token, existing is null ? "Ao menos 32 caracteres" : "Em branco para manter o token atual");
        if (existing is not null)
        {
            _url.Text = existing.WorkerWebSocketUrl;
            _deviceId.Text = existing.DeviceId;
        }

        var accept = UiTheme.CreatePrimaryButton(existing is null ? "Salvar e conectar" : "Salvar e reconectar");
        accept.Width = 170;
        accept.DialogResult = DialogResult.None;
        accept.Anchor = AnchorStyles.Right;
        accept.Click += AcceptClick;
        var cancel = UiTheme.CreateSecondaryButton("Cancelar");
        cancel.DialogResult = DialogResult.Cancel;
        cancel.Anchor = AnchorStyles.Right;
        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            BackColor = UiTheme.Background
        };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(accept);
        layout.Controls.Add(buttons, 1, 3);
        Controls.Add(layout);
        Controls.Add(header);
        AcceptButton = accept;
        CancelButton = cancel;
    }

    public AgentCredential? Credential { get; private set; }

    private static Label CreateLabel(string text)
    {
        return new Label
        {
            Text = text,
            Anchor = AnchorStyles.Left,
            AutoSize = true,
            ForeColor = UiTheme.Muted
        };
    }

    private static void ConfigureTextBox(TextBox textBox, string placeholder)
    {
        textBox.Font = UiTheme.Regular;
        textBox.BackColor = UiTheme.Surface;
        textBox.ForeColor = UiTheme.Text;
        textBox.BorderStyle = BorderStyle.FixedSingle;
        textBox.PlaceholderText = placeholder;
        textBox.Margin = new Padding(0, 8, 0, 8);
    }

    private void AcceptClick(object? sender, EventArgs e)
    {
        if (!Uri.TryCreate(_url.Text.Trim(), UriKind.Absolute, out var uri) || uri.Scheme != "wss")
        {
            MessageBox.Show(this, "Use uma URL wss:// válida.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var deviceId = _deviceId.Text.Trim();
        if (!Regex.IsMatch(deviceId, "^[a-z0-9][a-z0-9-]{0,63}$", RegexOptions.CultureInvariant))
        {
            MessageBox.Show(this, "O ID do dispositivo é inválido.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var token = _token.Text.Length == 0 && _existing is not null ? _existing.DeviceToken : _token.Text;
        if (token.Length < 32)
        {
            MessageBox.Show(this, "O token deve ter ao menos 32 caracteres.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        Credential = new AgentCredential(deviceId, token, uri.ToString());
        DialogResult = DialogResult.OK;
        Close();
    }
}
