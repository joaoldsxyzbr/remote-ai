using System.Net.WebSockets;
using RemoteAi.Core;

namespace RemoteAi.Windows;

internal sealed class SetupWizardForm : Form
{
    private const int ControlWidth = 720;
    private readonly TextBox _workerUrl = CreateTextBox();
    private readonly TextBox _deviceId = CreateTextBox(true);
    private readonly TextBox _mcpTokensJson = CreateTextBox(true, true);
    private readonly TextBox _deviceTokensJson = CreateTextBox(true, true);
    private readonly TextBox _mcpUrl = CreateTextBox(true);
    private readonly TextBox _mcpToken = CreateTextBox(true);
    private readonly Button _testWorker = UiTheme.CreateSecondaryButton("1. Testar Worker");
    private readonly Button _generate = UiTheme.CreateSecondaryButton("2. Gerar acesso");
    private readonly Button _testConnection = UiTheme.CreatePrimaryButton("3. Testar conexão");
    private readonly Button _finish = UiTheme.CreatePrimaryButton("Concluir");
    private readonly Button _cancel = UiTheme.CreateSecondaryButton("Cancelar");
    private readonly Label _feedback = CreateLabel(string.Empty);
    private readonly FlowLayoutPanel _credentialsPanel = new()
    {
        AutoSize = true,
        AutoSizeMode = AutoSizeMode.GrowAndShrink,
        FlowDirection = FlowDirection.TopDown,
        WrapContents = false,
        Visible = false,
        Width = ControlWidth,
        Margin = new Padding(0)
    };
    private WorkerEndpoints? _endpoints;
    private SetupCredentials? _credentials;
    private bool _connectionTested;
    private bool _busy;

    public SetupWizardForm()
    {
        Text = "Remote AI — Assistente de conexão";
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ClientSize = new Size(820, 760);
        Font = UiTheme.Regular;
        BackColor = UiTheme.Background;
        ForeColor = UiTheme.Text;

        _workerUrl.PlaceholderText = "https://remote-ai.conta.workers.dev";
        _workerUrl.TextChanged += WorkerUrlChanged;
        _testWorker.Click += TestWorkerClick;
        _generate.Click += GenerateClick;
        _testConnection.Click += TestConnectionClick;
        _finish.Click += FinishClick;
        _cancel.DialogResult = DialogResult.Cancel;
        _mcpToken.UseSystemPasswordChar = true;

        var content = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = true,
            Padding = new Padding(24, 18, 24, 18),
            BackColor = UiTheme.Background
        };
        content.Controls.Add(CreateLabel("1. Informe somente a URL base do Worker."));
        content.Controls.Add(_workerUrl);
        content.Controls.Add(CreateButtonRow(_testWorker));
        content.Controls.Add(CreateLabel("2. Gere o ID e os tokens. Nenhum valor será enviado por este aplicativo."));
        content.Controls.Add(CreateButtonRow(_generate));
        content.Controls.Add(_credentialsPanel);
        content.Controls.Add(_feedback);

        _credentialsPanel.Controls.Add(CreateLabel("Ao concluir, esta nova credencial substituirá a atual."));
        _credentialsPanel.Controls.Add(CreateLabel("Copie os valores abaixo nos campos indicados."));
        _credentialsPanel.Controls.Add(CreateLabel("ID do dispositivo"));
        _credentialsPanel.Controls.Add(_deviceId);
        _credentialsPanel.Controls.Add(CreateCopyRow("Copiar ID", _deviceId, "ID copiado."));
        _credentialsPanel.Controls.Add(CreateLabel("Cloudflare → Secrets → MCP_TOKENS_JSON"));
        _credentialsPanel.Controls.Add(_mcpTokensJson);
        _credentialsPanel.Controls.Add(CreateCopyRow("Copiar JSON MCP", _mcpTokensJson, "JSON MCP copiado."));
        _credentialsPanel.Controls.Add(CreateLabel("Cloudflare → Secrets → DEVICE_TOKENS_JSON"));
        _credentialsPanel.Controls.Add(_deviceTokensJson);
        _credentialsPanel.Controls.Add(CreateCopyRow("Copiar JSON do PC", _deviceTokensJson, "JSON do PC copiado."));
        _credentialsPanel.Controls.Add(CreateLabel("Vibe Work → Custom MCP Connector → URL"));
        _credentialsPanel.Controls.Add(_mcpUrl);
        _credentialsPanel.Controls.Add(CreateCopyRow("Copiar URL MCP", _mcpUrl, "URL MCP copiada."));
        _credentialsPanel.Controls.Add(CreateLabel("Vibe Work → HTTP Bearer Token (não fica salvo no PC)"));
        _credentialsPanel.Controls.Add(_mcpToken);
        _credentialsPanel.Controls.Add(CreateCopyRow("Copiar token MCP", _mcpToken, "Token MCP copiado. Guarde-o no Vibe Work."));
        _credentialsPanel.Controls.Add(CreateLabel("Depois de salvar os segredos e configurar o Vibe Work:"));
        _credentialsPanel.Controls.Add(CreateButtonRow(_testConnection));

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 70));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 64));
        root.Controls.Add(CreateHeader(), 0, 0);
        root.Controls.Add(content, 0, 1);
        root.Controls.Add(CreateFooter(), 0, 2);
        Controls.Add(root);
        AcceptButton = _testWorker;
        CancelButton = _cancel;
        _feedback.Text = "Comece testando a URL do Worker.";
        UpdateButtons();
    }

    public AgentCredential? Credential { get; private set; }

    private Control CreateHeader()
    {
        var panel = new Panel { Dock = DockStyle.Fill, BackColor = UiTheme.Primary };
        panel.Controls.Add(new Label
        {
            Text = "Assistente de conexão",
            Font = UiTheme.Title,
            ForeColor = Color.White,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(24, 0, 0, 0)
        });
        return panel;
    }

    private Control CreateFooter()
    {
        var panel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(16, 10, 16, 10),
            BackColor = UiTheme.Background
        };
        panel.Controls.Add(_cancel);
        panel.Controls.Add(_finish);
        return panel;
    }

    private async void TestWorkerClick(object? sender, EventArgs e)
    {
        _endpoints = null;
        _credentials = null;
        _connectionTested = false;
        _credentialsPanel.Visible = false;
        ClearGeneratedText();
        await RunBusy(async () =>
        {
            try
            {
                var endpoints = SetupAssistant.ParseWorkerUrl(_workerUrl.Text);
                using var handler = new HttpClientHandler { AllowAutoRedirect = false };
                using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(10) };
                await new WorkerHealthChecker(client).CheckAsync(endpoints, CancellationToken.None);
                _endpoints = endpoints;
                _feedback.Text = "Worker válido. Agora clique em Gerar acesso.";
            }
            catch (Exception exception) when (IsExpectedSetupException(exception))
            {
                _endpoints = null;
                _credentials = null;
                _connectionTested = false;
                _credentialsPanel.Visible = false;
                _feedback.Text = ErrorMessage(exception);
            }
        });
    }

    private void GenerateClick(object? sender, EventArgs e)
    {
        if (_endpoints is null)
        {
            return;
        }

        try
        {
            _credentials = SetupAssistant.Generate(_endpoints);
            _connectionTested = false;
            _deviceId.Text = _credentials.DeviceId;
            _mcpTokensJson.Text = _credentials.McpTokensJson;
            _deviceTokensJson.Text = _credentials.DeviceTokensJson;
            _mcpUrl.Text = _credentials.Endpoints.McpUrl;
            _mcpToken.Text = _credentials.McpToken;
            _credentialsPanel.Visible = true;
            _feedback.Text = "Copie os segredos para a Cloudflare e os dados MCP para o Vibe Work.";
            AcceptButton = _testConnection;
        }
        catch (Exception exception)
        {
            _credentials = null;
            _feedback.Text = $"Não foi possível gerar o acesso: {exception.Message}";
        }

        UpdateButtons();
    }

    private async void TestConnectionClick(object? sender, EventArgs e)
    {
        if (_credentials is null)
        {
            return;
        }

        await RunBusy(async () =>
        {
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                await new WorkerConnectionTester().TestAsync(_credentials, timeout.Token);
                _connectionTested = true;
                _feedback.Text = "Conexão validada. Clique em Concluir para salvar e conectar.";
                AcceptButton = _finish;
            }
            catch (Exception exception) when (IsExpectedSetupException(exception))
            {
                _connectionTested = false;
                _feedback.Text = ErrorMessage(exception);
            }
        });
    }

    private void FinishClick(object? sender, EventArgs e)
    {
        if (!_connectionTested || _credentials is null)
        {
            return;
        }

        Credential = new AgentCredential(
            _credentials.DeviceId,
            _credentials.DeviceToken,
            _credentials.Endpoints.WebSocketUrl);
        DialogResult = DialogResult.OK;
        Close();
    }

    private void WorkerUrlChanged(object? sender, EventArgs e)
    {
        _endpoints = null;
        _credentials = null;
        _connectionTested = false;
        _credentialsPanel.Visible = false;
        ClearGeneratedText();
        _feedback.Text = "Comece testando a URL do Worker.";
        AcceptButton = _testWorker;
        UpdateButtons();
    }

    private async Task RunBusy(Func<Task> action)
    {
        _busy = true;
        UpdateButtons();
        try
        {
            await action();
        }
        catch (Exception exception)
        {
            _feedback.Text = $"Não foi possível concluir: {exception.Message}";
        }
        finally
        {
            _busy = false;
            UpdateButtons();
        }
    }

    private void UpdateButtons()
    {
        _workerUrl.Enabled = !_busy;
        _testWorker.Enabled = !_busy;
        _generate.Enabled = !_busy && _endpoints is not null;
        _testConnection.Enabled = !_busy && _credentials is not null && !_connectionTested;
        _finish.Enabled = !_busy && _connectionTested;
    }

    private void ClearGeneratedText()
    {
        _deviceId.Clear();
        _mcpTokensJson.Clear();
        _deviceTokensJson.Clear();
        _mcpUrl.Clear();
        _mcpToken.Clear();
    }

    private Control CreateCopyRow(string text, TextBox target, string confirmation)
    {
        var button = UiTheme.CreateSecondaryButton("Copiar");
        button.Width = 150;
        button.Click += (_, _) =>
        {
            try
            {
                Clipboard.SetText(target.Text);
                _feedback.Text = confirmation;
            }
            catch (Exception exception)
            {
                _feedback.Text = $"Não foi possível copiar: {exception.Message}";
            }
        };
        var panel = CreateButtonRow(button);
        panel.Controls.Add(CreateLabel(text));
        return panel;
    }

    private static FlowLayoutPanel CreateButtonRow(Control control)
    {
        var panel = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Width = ControlWidth,
            Margin = new Padding(0, 4, 0, 4)
        };
        panel.Controls.Add(control);
        return panel;
    }

    private static TextBox CreateTextBox(bool readOnly = false, bool multiline = false)
    {
        return new TextBox
        {
            Width = ControlWidth,
            ReadOnly = readOnly,
            Multiline = multiline,
            Height = multiline ? 62 : 30,
            BackColor = UiTheme.Surface,
            ForeColor = UiTheme.Text,
            BorderStyle = BorderStyle.FixedSingle,
            Font = UiTheme.Regular,
            Margin = new Padding(0, 4, 0, 4)
        };
    }

    private static Label CreateLabel(string text)
    {
        return new Label
        {
            Text = text,
            AutoSize = true,
            MaximumSize = new Size(ControlWidth, 0),
            ForeColor = UiTheme.Muted,
            Margin = new Padding(0, 8, 0, 4)
        };
    }

    private static bool IsExpectedSetupException(Exception exception)
    {
        return exception is ArgumentException or InvalidDataException or HttpRequestException or
            OperationCanceledException or WebSocketException;
    }

    private static string ErrorMessage(Exception exception)
    {
        return exception is OperationCanceledException
            ? "O teste excedeu o tempo limite."
            : exception.Message;
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        ClearGeneratedText();
        _credentials = null;
        base.OnFormClosed(e);
    }
}
