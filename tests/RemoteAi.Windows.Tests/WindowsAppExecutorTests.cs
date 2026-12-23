using System.Diagnostics;
using RemoteAi.Core;
using RemoteAi.Windows;
using Xunit;

namespace RemoteAi.Windows.Tests;

public sealed class WindowsAppExecutorTests
{
    [Fact]
    public async Task OpensRealNotepadProcess()
    {
        var app = AllowlistLoader.Parse(DefaultAllowlist.CreateJson()).Single();
        var existingProcesses = NotepadProcessIds();
        var executor = new WindowsAppExecutor();
        Process? process = null;
        try
        {
            await executor.ExecuteAsync(app, Array.Empty<string>(), CancellationToken.None);
            process = await WaitForNewNotepad(existingProcesses);

            Assert.False(process.HasExited);
        }
        finally
        {
            if (process is not null)
            {
                if (!process.HasExited)
                {
                    process.Kill(true);
                    process.WaitForExit(5000);
                }

                process.Dispose();
            }
        }
    }

    [Fact]
    public async Task RejectsMissingExecutable()
    {
        var app = AllowlistLoader.Parse(DefaultAllowlist.CreateJson()).Single() with
        {
            ExecutablePath = @"C:\Windows\System32\remote-ai-inexistente.exe"
        };
        var executor = new WindowsAppExecutor();

        await Assert.ThrowsAsync<FileNotFoundException>(() =>
            executor.ExecuteAsync(app, Array.Empty<string>(), CancellationToken.None));
    }

    private static HashSet<int> NotepadProcessIds()
    {
        var ids = new HashSet<int>();
        foreach (var process in Process.GetProcessesByName("notepad"))
        {
            ids.Add(process.Id);
            process.Dispose();
        }

        return ids;
    }

    private static async Task<Process> WaitForNewNotepad(HashSet<int> existingProcesses)
    {
        for (var attempt = 0; attempt < 50; attempt++)
        {
            foreach (var process in Process.GetProcessesByName("notepad"))
            {
                if (!existingProcesses.Contains(process.Id))
                {
                    return process;
                }

                process.Dispose();
            }

            await Task.Delay(100);
        }

        throw new InvalidOperationException("O Bloco de Notas não foi iniciado.");
    }
}
