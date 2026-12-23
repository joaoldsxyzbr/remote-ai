using RemoteAi.Windows;
using Xunit;

namespace RemoteAi.Windows.Tests;

public sealed class ProductInfoTests
{
    [Fact]
    public void ExposesVersionFromAssemblyMetadata()
    {
        Assert.Equal("0.2.0", ProductInfo.Version);
        Assert.Contains(ProductInfo.Version, ProductInfo.InformationalVersion, StringComparison.Ordinal);
    }
}
