using RemoteAi.Core;

namespace RemoteAi.Windows;

internal sealed class ApprovalForm : Form
{
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 1000 };
    private readonly Label _timeout = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
    private readonly ProgressBar _progress = new() { Dock = DockStyle.Fill, Minimum = 0, Maximum = 60, Value = 60 };
    private readonly Button _deny = UiTheme.CreateSecondaryButton("Negar");
    private int _remainingSeconds = 60;

    public ApprovalForm(ApprovalRequest request)
    {
        Text = "Aprovar ação do Remote AI";
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        TopMost = true;
        ShowInTaskbar = true;
        ClientSize = new Size(640, 420);
        Font = UiTheme.Regular;
        BackColor = UiTheme.Background;
        ForeColor = UiTheme.Text;

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 5,
            BackColor = UiTheme.Background
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 80));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 10));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 66));
        layout.Controls.Add(CreateHeader(), 0, 0);
        layout.Controls.Add(CreateDetails(request), 0, 1);
        layout.Controls.Add(_timeout, 0, 2);
        layout.Controls.Add(_progress, 0, 3);
        layout.Controls.Add(CreateButtons(), 0, 4);
        Controls.Add(layout);
        CancelButton = _deny;
        _timeout.Padding = new Padding(24, 0, 0, 0);
        _timeout.ForeColor = UiTheme.Muted;
        _progress.ForeColor = Color.FromArgb(217, 119, 6);
        _progress.Margin = new Padding(24, 0, 24, 0);
        _timer.Tick += TimerTick;
        _timer.Start();
        UpdateTimeout();
    }

    private Control CreateHeader()
    {
        var panel = new Panel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(255, 237, 213) };
        var label = new Label
        {
            Text = "Confirme a ação no Windows",
            Font = UiTheme.Title,
            ForeColor = Color.FromArgb(154, 52, 18),
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(24, 0, 0, 0)
        };
        panel.Controls.Add(label);
        return panel;
    }

    private Control CreateDetails(ApprovalRequest request)
    {
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 5,
            Padding = new Padding(24, 12, 24, 12),
            BackColor = UiTheme.Surface
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (var index = 0; index < 4; index++)
        {
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        }
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.Controls.Add(CreateLabel("Aplicativo"), 0, 0);
        layout.Controls.Add(CreateValue(request.AppName), 1, 0);
        layout.Controls.Add(CreateLabel("Caminho"), 0, 1);
        layout.Controls.Add(CreateValue(request.ExecutablePath), 1, 1);
        layout.Controls.Add(CreateLabel("Argumentos"), 0, 2);
        layout.Controls.Add(CreateValue(request.Arguments.Count == 0 ? "(nenhum)" : string.Join(" ", request.Arguments)), 1, 2);
        layout.Controls.Add(CreateLabel("Requisição"), 0, 3);
        layout.Controls.Add(CreateValue(request.RequestId), 1, 3);
        var warning = new Label
        {
            Text = "Somente aprove se você reconhece esta solicitação.",
            ForeColor = UiTheme.Muted,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft
        };
        layout.Controls.Add(warning, 1, 4);
        return layout;
    }

    private Control CreateButtons()
    {
        var approve = UiTheme.CreatePrimaryButton("Aprovar");
        approve.DialogResult = DialogResult.OK;
        _deny.DialogResult = DialogResult.Cancel;
        var panel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(16, 10, 16, 10),
            BackColor = UiTheme.Background
        };
        panel.Controls.Add(_deny);
        panel.Controls.Add(approve);
        return panel;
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

    private static Control CreateValue(string text)
    {
        return new TextBox
        {
            Text = text,
            ReadOnly = true,
            BorderStyle = BorderStyle.FixedSingle,
            BackColor = UiTheme.Background,
            ForeColor = UiTheme.Text,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 6, 0, 6)
        };
    }

    private void TimerTick(object? sender, EventArgs e)
    {
        _remainingSeconds--;
        UpdateTimeout();
        if (_remainingSeconds <= 0)
        {
            DialogResult = DialogResult.Cancel;
            Close();
        }
    }

    private void UpdateTimeout()
    {
        _timeout.Text = $"Negação automática em {_remainingSeconds}s";
        _progress.Value = Math.Max(0, _remainingSeconds);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        ActiveControl = _deny;
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _timer.Stop();
        _timer.Dispose();
        base.OnFormClosed(e);
    }
}
