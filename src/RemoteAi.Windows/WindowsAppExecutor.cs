using System.Diagnostics;
using RemoteAi.Core;

namespace RemoteAi.Windows;

internal sealed class WindowsAppExecutor : IAppExecutor
{
    public Task ExecuteAsync(AppDefinition app, IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        if (!File.Exists(app.ExecutablePath))
        {
            throw new FileNotFoundException("O executável allowlistado não foi encontrado.", app.ExecutablePath);
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = app.ExecutablePath,
            UseShellExecute = false,
            WorkingDirectory = Path.GetDirectoryName(app.ExecutablePath)!,
            CreateNoWindow = false
        };
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException("O Windows não iniciou o processo.");
        return Task.CompletedTask;
    }
}
