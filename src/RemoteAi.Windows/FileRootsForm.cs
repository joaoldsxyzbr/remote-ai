namespace RemoteAi.Windows;

internal sealed class FileRootsForm : Form
{
    private readonly FileRootStore _store;
    private readonly ListBox _roots = new() { Dock = DockStyle.Fill, BorderStyle = BorderStyle.FixedSingle, BackColor = UiTheme.Surface, Font = UiTheme.Regular };
    private readonly Label _feedback = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = UiTheme.Muted };

    public FileRootsForm(FileRootStore store)
    {
        _store = store;
        Text = "Pastas liberadas para arquivos";
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ClientSize = new Size(680, 440);
        Font = UiTheme.Regular;
        BackColor = UiTheme.Background;
        ForeColor = UiTheme.Text;

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4 };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 70));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 66));
        var header = new Label
        {
            Text = "Somente estas pastas podem ser acessadas",
            Font = UiTheme.Title,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(24, 0, 0, 0)
        };
        layout.Controls.Add(header, 0, 0);
        var content = new Panel { Dock = DockStyle.Fill, Padding = new Padding(24, 12, 24, 12), BackColor = UiTheme.Surface };
        content.Controls.Add(_roots);
        layout.Controls.Add(content, 0, 1);
        layout.Controls.Add(_feedback, 0, 2);
        layout.Controls.Add(CreateButtons(), 0, 3);
        Controls.Add(layout);
        _feedback.Padding = new Padding(24, 0, 0, 0);
        _feedback.Text = "Vazio significa que todas as operações de arquivo estão bloqueadas.";
        RefreshRoots();
    }

    private Control CreateButtons()
    {
        var add = UiTheme.CreatePrimaryButton("Adicionar pasta");
        add.Width = 160;
        add.Click += (_, _) => AddRoot();
        var remove = UiTheme.CreateSecondaryButton("Remover selecionada");
        remove.Width = 180;
        remove.Click += (_, _) => RemoveRoot();
        var close = UiTheme.CreateSecondaryButton("Fechar");
        close.DialogResult = DialogResult.OK;
        var panel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(16, 10, 16, 10),
            BackColor = UiTheme.Background
        };
        panel.Controls.Add(close);
        panel.Controls.Add(remove);
        panel.Controls.Add(add);
        AcceptButton = close;
        CancelButton = close;
        return panel;
    }

    private void AddRoot()
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = "Selecione uma pasta para liberar",
            ShowNewFolderButton = true
        };
        if (dialog.ShowDialog() != DialogResult.OK)
        {
            return;
        }

        try
        {
            _store.Add(dialog.SelectedPath);
            _feedback.Text = "Pasta adicionada. O agente será reconectado para anunciar a nova raiz.";
            RefreshRoots();
        }
        catch (Exception exception)
        {
            _feedback.Text = $"Não foi possível adicionar: {exception.Message}";
        }
    }

    private void RemoveRoot()
    {
        if (_roots.SelectedItem is not string path)
        {
            _feedback.Text = "Selecione uma pasta para remover.";
            return;
        }

        if (MessageBox.Show(this, $"Remover o acesso a {path}?", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
        {
            return;
        }

        try
        {
            _store.Remove(path);
            _feedback.Text = "Pasta removida. O acesso será negado e o agente será reconectado.";
            RefreshRoots();
        }
        catch (Exception exception)
        {
            _feedback.Text = $"Não foi possível remover: {exception.Message}";
        }
    }

    private void RefreshRoots()
    {
        _roots.Items.Clear();
        foreach (var root in _store.Roots)
        {
            _roots.Items.Add(root);
        }
    }
}
