using RemoteAi.Windows;
using Xunit;

namespace RemoteAi.Windows.Tests;

public sealed class TrayIconFactoryTests
{
    [Fact]
    public void CreatesIconForEveryStatus()
    {
        foreach (var status in Enum.GetValues<TrayIconStatus>())
        {
            using var icon = TrayIconFactory.Create(status);

            Assert.Equal(32, icon.Width);
            Assert.Equal(32, icon.Height);
            Assert.NotEqual(IntPtr.Zero, icon.Handle);
        }
    }
}
