using System.ComponentModel;
using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json;
using RemoteAi.Core;

namespace RemoteAi.Windows;

internal sealed class GetSystemInfoHandler : IModuleHandler
{
    public string Operation => "get_system_info";

    public Task<ModuleValidationResult> ValidateAsync(ModuleRequest request, CancellationToken cancellationToken)
    {
        return Task.FromResult(ValidateCount(request, false));
    }

    public Task<ModuleExecutionResult> ExecuteAsync(ModuleRequest request, CancellationToken cancellationToken)
    {
        return Task.FromResult(new ModuleExecutionResult("Sistema consultado.", WindowsSystemInfo.Capture()));
    }

    private static ModuleValidationResult ValidateCount(ModuleRequest request, bool requiresApproval)
    {
        return request.Arguments.Count == 0
            ? new ModuleValidationResult(true, null, requiresApproval, null, "[]")
            : new ModuleValidationResult(false, "A operação não aceita argumentos.", false, null, "[]");
    }
}

internal sealed class ListProcessesHandler : IModuleHandler
{
    public string Operation => "list_processes";

    public Task<ModuleValidationResult> ValidateAsync(ModuleRequest request, CancellationToken cancellationToken)
    {
        return Task.FromResult(request.Arguments.Count == 0
            ? new ModuleValidationResult(true, null, false, null, "[]")
            : new ModuleValidationResult(false, "A operação não aceita argumentos.", false, null, "[]"));
    }

    public Task<ModuleExecutionResult> ExecuteAsync(ModuleRequest request, CancellationToken cancellationToken)
    {
        var processes = new List<ProcessSummary>();
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    processes.Add(new ProcessSummary(process.Id, process.ProcessName, process.SessionId));
                }
                catch (Exception)
                {
                }
            }
        }

        var result = processes
            .OrderBy(item => item.Name)
            .ThenBy(item => item.Id)
            .Take(500)
            .ToArray();
        return Task.FromResult(new ModuleExecutionResult("Processos listados.", new { processes = result, truncated = processes.Count > 500 }));
    }

    private sealed record ProcessSummary(int Id, string Name, int SessionId);
}

internal sealed class StopProcessHandler : IModuleHandler
{
    private static readonly HashSet<string> ProtectedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "system",
        "registry",
        "smss",
        "csrss",
        "wininit",
        "winlogon",
        "lsass",
        "services",
        "svchost",
        "dwm",
        "explorer",
        "remote-ai",
        "remoteai",
        "remoteai.windows"
    };
    private readonly ConditionalWeakTable<ModuleRequest, ProcessIdentity> _identities = new();

    public string Operation => "stop_process";

    public Task<ModuleValidationResult> ValidateAsync(ModuleRequest request, CancellationToken cancellationToken)
    {
        _identities.Remove(request);
        var argument = request.Arguments.Count == 1 ? request.Arguments[0] : null;
        try
        {
            using var process = GetAllowedProcess(argument);
            var identity = new ProcessIdentity(process.Id, process.StartTime.ToUniversalTime());
            _identities.Add(request, identity);
            return Task.FromResult(new ModuleValidationResult(
                true,
                null,
                true,
                new ApprovalRequest(
                    request.RequestId,
                    Operation,
                    $"{process.ProcessName} (PID {process.Id})",
                    new[]
                    {
                        $"Iniciado em {identity.StartTimeUtc:O}.",
                        "Encerramento do processo.",
                        "A ação não encerra a árvore de processos."
                    }),
                JsonSerializer.Serialize(new[] { process.Id.ToString(), identity.StartTimeUtc.ToString("O") })));
        }
        catch (Exception exception) when (IsProcessError(exception))
        {
            return Task.FromResult(new ModuleValidationResult(false, exception.Message, false, null, JsonSerializer.Serialize(new[] { argument })));
        }
    }

    public async Task<ModuleExecutionResult> ExecuteAsync(ModuleRequest request, CancellationToken cancellationToken)
    {
        var argument = request.Arguments.Count == 1 ? request.Arguments[0] : null;
        try
        {
            var process = GetAllowedProcess(argument);
            using (process)
            {
                if (!_identities.TryGetValue(request, out var expected))
                {
                    throw new UnauthorizedAccessException("A identidade do processo não foi validada.");
                }
                EnsureIdentityMatches(expected, new ProcessIdentity(process.Id, process.StartTime.ToUniversalTime()));
                process.Kill();
                await process.WaitForExitAsync(cancellationToken);
                return new ModuleExecutionResult("Processo encerrado.", new { processId = process.Id, stopped = true });
            }
        }
        finally
        {
            _identities.Remove(request);
        }
    }

    internal static void EnsureIdentityMatches(ProcessIdentity expected, ProcessIdentity actual)
    {
        if (expected.Id != actual.Id || expected.StartTimeUtc != actual.StartTimeUtc)
        {
            throw new UnauthorizedAccessException("A identidade do processo mudou após a aprovação.");
        }
    }

    private static Process GetAllowedProcess(string? argument)
    {
        if (!int.TryParse(argument, out var id) || id <= 0)
        {
            throw new InvalidDataException("PID inválido.");
        }

        using var current = Process.GetCurrentProcess();
        Process process;
        try
        {
            process = Process.GetProcessById(id);
        }
        catch (ArgumentException exception)
        {
            throw new InvalidDataException("O processo não está mais disponível.", exception);
        }
        try
        {
            if (process.HasExited)
            {
                throw new InvalidDataException("O processo não está mais em execução.");
            }
            if (id == current.Id || process.SessionId != current.SessionId ||
                ProtectedNames.Contains(process.ProcessName))
            {
                throw new UnauthorizedAccessException("O processo é protegido.");
            }

            return process;
        }
        catch (Exception exception)
        {
            process.Dispose();
            if (exception is InvalidOperationException)
            {
                throw new InvalidDataException("O processo não está mais disponível.", exception);
            }
            throw;
        }
    }

    private static bool IsProcessError(Exception exception)
    {
        return exception is InvalidDataException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or Win32Exception;
    }
}

internal sealed record ProcessIdentity(int Id, DateTime StartTimeUtc);

internal static class WindowsSystemInfo
{
    public static object Capture()
    {
        var memory = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
        if (!GlobalMemoryStatusEx(ref memory))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }

        return new
        {
            machineName = Environment.MachineName,
            osVersion = Environment.OSVersion.VersionString,
            processorCount = Environment.ProcessorCount,
            totalPhysicalBytes = memory.llTotalPhys,
            availablePhysicalBytes = memory.llAvailPhys,
            memoryLoadPercent = memory.dwMemoryLoad,
            networkInterfaces = NetworkInterface.GetAllNetworkInterfaces().Select(item => new
            {
                name = item.Name,
                status = item.OperationalStatus.ToString(),
                speedBps = item.Speed
            }).ToArray()
        };
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong llTotalPhys;
        public ulong llAvailPhys;
        public ulong llTotalPageFile;
        public ulong llAvailPageFile;
        public ulong llTotalVirtual;
        public ulong llAvailVirtual;
        public ulong llAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX buffer);
}
