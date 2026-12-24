using RemoteAi.Windows;
using Xunit;

namespace RemoteAi.Windows.Tests;

public sealed class SetupWizardFormTests
{
    [Fact]
    public void WizardStartsWithOnlyTheFirstStepEnabled()
    {
        using var form = new SetupWizardForm();

        Assert.True(FindButton(form, "1. Testar Worker").Enabled);
        Assert.False(FindButton(form, "2. Gerar acesso").Enabled);
        Assert.False(FindButton(form, "3. Testar conexão").Enabled);
        Assert.False(FindButton(form, "Concluir").Enabled);
    }

    private static Button FindButton(Control root, string text)
    {
        foreach (Control control in root.Controls)
        {
            if (control is Button button && button.Text == text)
            {
                return button;
            }

            var nested = FindButtonOrNull(control, text);
            if (nested is not null)
            {
                return nested;
            }
        }

        throw new InvalidOperationException($"Botão não encontrado: {text}");
    }

    private static Button? FindButtonOrNull(Control root, string text)
    {
        foreach (Control control in root.Controls)
        {
            if (control is Button button && button.Text == text)
            {
                return button;
            }

            var nested = FindButtonOrNull(control, text);
            if (nested is not null)
            {
                return nested;
            }
        }

        return null;
    }
}
