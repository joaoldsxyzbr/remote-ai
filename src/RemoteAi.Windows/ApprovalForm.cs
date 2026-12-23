using RemoteAi.Core;

namespace RemoteAi.Windows;

internal sealed class ApprovalForm : Form
{
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 1000 };
    private readonly Label _timeout = new() { Dock = DockStyle.Bottom, Height = 30, TextAlign = ContentAlignment.MiddleLeft };
    private int _remainingSeconds = 60;

    public ApprovalForm(ApprovalRequest request)
    {
        Text = "Aprovar ação do Remote AI";
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        TopMost = true;
        ClientSize = new Size(560, 300);

        var details = new Label
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(20),
            Text = $"Aplicativo: {request.AppName}\nCaminho: {request.ExecutablePath}\nArgumentos: {(request.Arguments.Count == 0 ? "(nenhum)" : string.Join(" ", request.Arguments))}\nRequisição: {request.RequestId}"
        };
        var approve = new Button { Text = "Aprovar", DialogResult = DialogResult.OK, Width = 100 };
        var deny = new Button { Text = "Negar", DialogResult = DialogResult.Cancel, Width = 100 };
        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 50,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(10)
        };
        buttons.Controls.Add(deny);
        buttons.Controls.Add(approve);
        Controls.Add(details);
        Controls.Add(buttons);
        Controls.Add(_timeout);
        CancelButton = deny;
        _timer.Tick += TimerTick;
        _timer.Start();
        UpdateTimeout();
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
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _timer.Stop();
        _timer.Dispose();
        base.OnFormClosed(e);
    }
}
