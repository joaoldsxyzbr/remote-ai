using System.Text.RegularExpressions;

namespace RemoteAi.Windows;

internal sealed class AgentConfigForm : Form
{
    private readonly TextBox _url = new() { Dock = DockStyle.Fill };
    private readonly TextBox _deviceId = new() { Dock = DockStyle.Fill };
    private readonly TextBox _token = new() { Dock = DockStyle.Fill, UseSystemPasswordChar = true };

    public AgentConfigForm()
    {
        Text = "Configurar Remote AI";
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ClientSize = new Size(520, 220);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 4,
            Padding = new Padding(16)
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.Controls.Add(new Label { Text = "URL WebSocket", Anchor = AnchorStyles.Left, AutoSize = true }, 0, 0);
        layout.Controls.Add(_url, 1, 0);
        layout.Controls.Add(new Label { Text = "ID do dispositivo", Anchor = AnchorStyles.Left, AutoSize = true }, 0, 1);
        layout.Controls.Add(_deviceId, 1, 1);
        layout.Controls.Add(new Label { Text = "Token do dispositivo", Anchor = AnchorStyles.Left, AutoSize = true }, 0, 2);
        layout.Controls.Add(_token, 1, 2);

        var accept = new Button { Text = "Salvar", DialogResult = DialogResult.None, Anchor = AnchorStyles.Right };
        var cancel = new Button { Text = "Cancelar", DialogResult = DialogResult.Cancel, Anchor = AnchorStyles.Right };
        accept.Click += AcceptClick;
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(accept);
        layout.Controls.Add(buttons, 1, 3);
        Controls.Add(layout);
        CancelButton = cancel;
    }

    public AgentCredential? Credential { get; private set; }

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

        if (_token.Text.Length < 32)
        {
            MessageBox.Show(this, "O token deve ter ao menos 32 caracteres.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        Credential = new AgentCredential(deviceId, _token.Text, uri.ToString());
        DialogResult = DialogResult.OK;
        Close();
    }
}
