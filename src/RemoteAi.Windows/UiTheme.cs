namespace RemoteAi.Windows;

internal static class UiTheme
{
    public static readonly Color Background = Color.FromArgb(241, 245, 249);
    public static readonly Color Surface = Color.White;
    public static readonly Color Primary = Color.FromArgb(37, 99, 235);
    public static readonly Color Text = Color.FromArgb(15, 23, 42);
    public static readonly Color Muted = Color.FromArgb(100, 116, 139);
    public static readonly Font Regular = new("Segoe UI", 10F);
    public static readonly Font Title = new("Segoe UI", 18F, FontStyle.Bold);
    public static readonly Font Small = new("Segoe UI", 9F);

    public static Button CreatePrimaryButton(string text)
    {
        var button = CreateButton(text);
        button.BackColor = Primary;
        button.ForeColor = Color.White;
        button.FlatAppearance.BorderSize = 0;
        return button;
    }

    public static Button CreateSecondaryButton(string text)
    {
        var button = CreateButton(text);
        button.BackColor = Surface;
        button.ForeColor = Text;
        button.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
        return button;
    }

    private static Button CreateButton(string text)
    {
        return new Button
        {
            Text = text,
            Font = Regular,
            FlatStyle = FlatStyle.Flat,
            Size = new Size(130, 38),
            Cursor = Cursors.Hand,
            Margin = new Padding(8)
        };
    }
}
