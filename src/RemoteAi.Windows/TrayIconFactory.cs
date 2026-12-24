using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace RemoteAi.Windows;

internal enum TrayIconStatus
{
    Connected,
    Pending,
    Offline
}

internal static class TrayIconFactory
{
    public static Icon Create(TrayIconStatus status)
    {
        using var bitmap = new Bitmap(32, 32);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = RoundedRectangle(new Rectangle(2, 2, 28, 28), 8);
        using var brush = new SolidBrush(ColorFor(status));
        graphics.FillPath(brush, path);
        using var pen = new Pen(Color.White, 3F)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round
        };
        DrawSymbol(graphics, pen, status);
        var handle = bitmap.GetHicon();
        try
        {
            using var icon = Icon.FromHandle(handle);
            return (Icon)icon.Clone();
        }
        finally
        {
            DestroyIcon(handle);
        }
    }

    private static Color ColorFor(TrayIconStatus status)
    {
        return status switch
        {
            TrayIconStatus.Connected => Color.FromArgb(22, 163, 74),
            TrayIconStatus.Pending => Color.FromArgb(217, 119, 6),
            TrayIconStatus.Offline => Color.FromArgb(220, 38, 38),
            _ => UiTheme.Primary
        };
    }

    private static void DrawSymbol(Graphics graphics, Pen pen, TrayIconStatus status)
    {
        switch (status)
        {
            case TrayIconStatus.Connected:
                graphics.DrawLines(pen, new[] { new Point(9, 16), new Point(14, 21), new Point(23, 11) });
                break;
            case TrayIconStatus.Pending:
                graphics.DrawLine(pen, 16, 8, 16, 18);
                graphics.DrawLine(pen, 16, 24, 16, 24);
                break;
            case TrayIconStatus.Offline:
                graphics.DrawLine(pen, 10, 10, 22, 22);
                graphics.DrawLine(pen, 22, 10, 10, 22);
                break;
        }
    }

    private static GraphicsPath RoundedRectangle(Rectangle bounds, int radius)
    {
        var path = new GraphicsPath();
        var diameter = radius * 2;
        path.AddArc(bounds.X, bounds.Y, diameter, diameter, 180, 90);
        path.AddArc(bounds.Right - diameter, bounds.Y, diameter, diameter, 270, 90);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr handle);
}
