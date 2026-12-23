using System.Diagnostics;
using System.Text.Json;
using RemoteAi.Core;
using RemoteAi.Windows;
using Xunit;

namespace RemoteAi.Windows.Tests;

public sealed class SystemModuleHandlersTests
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    [Fact]
    public async Task CapturesSystemInfoWithoutApproval()
    {
        var handler = new GetSystemInfoHandler();
        var request = Request();
        var validation = await handler.ValidateAsync(request, CancellationToken.None);

        Assert.True(validation.Success);
        Assert.False(validation.RequiresApproval);
        var data = Data(await handler.ExecuteAsync(request, CancellationToken.None));
        Assert.False(string.IsNullOrWhiteSpace(data.GetProperty("machineName").GetString()));
        Assert.True(data.GetProperty("processorCount").GetInt32() > 0);
        Assert.True(data.GetProperty("totalPhysicalBytes").GetUInt64() > 0);
        Assert.Equal(JsonValueKind.Array, data.GetProperty("networkInterfaces").ValueKind);
    }

    [Fact]
    public async Task ListsProcessesWithoutCommandLines()
    {
        var handler = new ListProcessesHandler();
        var request = Request();
        var validation = await handler.ValidateAsync(request, CancellationToken.None);

        Assert.True(validation.Success);
        Assert.False(validation.RequiresApproval);
        var data = Data(await handler.ExecuteAsync(request, CancellationToken.None));
        var processes = data.GetProperty("processes");
        Assert.True(processes.GetArrayLength() > 0);
        Assert.True(processes.GetArrayLength() <= 500);
        foreach (var process in processes.EnumerateArray())
        {
            Assert.True(process.GetProperty("id").GetInt32() >= 0);
            Assert.False(string.IsNullOrWhiteSpace(process.GetProperty("name").GetString()));
            Assert.False(process.TryGetProperty("commandLine", out _));
        }
        Assert.Contains(processes.EnumerateArray(), process => process.GetProperty("id").GetInt32() > 0);
    }

    [Fact]
    public async Task StopProcessRejectsInvalidCurrentAndProtectedProcesses()
    {
        var handler = new StopProcessHandler();
        Assert.False((await handler.ValidateAsync(Request("invalido"), CancellationToken.None)).Success);
        var current = Request(Environment.ProcessId.ToString());
        Assert.False((await handler.ValidateAsync(current, CancellationToken.None)).Success);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => handler.ExecuteAsync(current, CancellationToken.None));

        var protectedProcesses = Process.GetProcessesByName("svchost");
        try
        {
            Assert.NotEmpty(protectedProcesses);
            var protectedRequest = Request(protectedProcesses[0].Id.ToString());
            Assert.False((await handler.ValidateAsync(protectedRequest, CancellationToken.None)).Success);
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
                handler.ExecuteAsync(protectedRequest, CancellationToken.None));
        }
        finally
        {
            foreach (var process in protectedProcesses)
            {
                process.Dispose();
            }
        }
    }

    [Fact]
    public async Task StopProcessHandlesProcessThatAlreadyExited()
    {
        var startInfo = new ProcessStartInfo("cmd.exe")
        {
            CreateNoWindow = true,
            UseShellExecute = false
        };
        startInfo.ArgumentList.Add("/d");
        startInfo.ArgumentList.Add("/c");
        startInfo.ArgumentList.Add("exit");
        startInfo.ArgumentList.Add("0");
        using var process = Process.Start(startInfo)!;
        await process.WaitForExitAsync();
        var handler = new StopProcessHandler();
        var request = Request(process.Id.ToString());

        Assert.False((await handler.ValidateAsync(request, CancellationToken.None)).Success);
        await Assert.ThrowsAsync<InvalidDataException>(() => handler.ExecuteAsync(request, CancellationToken.None));
    }

    [Fact]
    public void StopProcessRejectsChangedProcessIdentity()
    {
        var expected = new ProcessIdentity(123, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));

        StopProcessHandler.EnsureIdentityMatches(expected, expected);
        Assert.Throws<UnauthorizedAccessException>(() => StopProcessHandler.EnsureIdentityMatches(
            expected,
            expected with { StartTimeUtc = expected.StartTimeUtc.AddTicks(1) }));
        Assert.Throws<UnauthorizedAccessException>(() => StopProcessHandler.EnsureIdentityMatches(
            expected,
            expected with { Id = 456 }));
    }

    [Fact]
    public async Task StopProcessRequiresApprovalAndStopsRealNotepad()
    {
        var handler = new StopProcessHandler();
        var notepadPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "notepad.exe");
        using var process = Process.Start(new ProcessStartInfo(notepadPath) { UseShellExecute = false })!;
        try
        {
            var unvalidatedRequest = Request(process.Id.ToString());
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
                handler.ExecuteAsync(unvalidatedRequest, CancellationToken.None));
            Assert.False(process.HasExited);

            var request = Request(process.Id.ToString());
            var validation = await handler.ValidateAsync(request, CancellationToken.None);
            Assert.True(validation.Success);
            Assert.True(validation.RequiresApproval);
            Assert.NotNull(validation.Approval);
            Assert.Contains(process.Id.ToString(), validation.Approval!.Subject);

            var result = Data(await handler.ExecuteAsync(request, CancellationToken.None));
            Assert.True(result.GetProperty("stopped").GetBoolean());
            Assert.Equal(process.Id, result.GetProperty("processId").GetInt32());
            Assert.True(process.HasExited);
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(true);
                process.WaitForExit(5000);
            }
        }
    }

    private static ModuleRequest Request(params string[] arguments)
    {
        return new ModuleRequest($"req-{Guid.NewGuid():N}", "test_operation", arguments);
    }

    private static JsonElement Data(ModuleExecutionResult result)
    {
        return JsonDocument.Parse(JsonSerializer.Serialize(result.Data, JsonOptions)).RootElement.Clone();
    }
}
