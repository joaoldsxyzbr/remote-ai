namespace RemoteAi.Windows.Tests;

internal sealed class TemporaryDirectory : IDisposable
{
    public TemporaryDirectory()
    {
        FullName = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(),
            "RemoteAi.Tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(FullName);
    }

    public string FullName { get; }

    public string CreateDirectory(string name)
    {
        var path = System.IO.Path.Combine(FullName, name);
        Directory.CreateDirectory(path);
        return path;
    }

    public void Dispose()
    {
        if (Directory.Exists(FullName))
        {
            Directory.Delete(FullName, true);
        }
    }
}
