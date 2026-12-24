using RemoteAi.Core;
using RemoteAi.Windows;

namespace RemoteAi.AgentHarness;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        if (args.Length == 1 && args[0] == "--sleep")
        {
            await Task.Delay(TimeSpan.FromSeconds(60));
            return 0;
        }

        try
        {
            var options = HarnessOptions.Parse(args);
            Directory.CreateDirectory(options.DataDirectory);
            Directory.CreateDirectory(options.Root);
            await using var audit = new SqliteAuditLog(
                $"Data Source={Path.Combine(options.DataDirectory, "audit.db")}");
            await audit.InitializeAsync();
            var rootStore = new FileRootStore(options.DataDirectory);
            rootStore.Add(options.Root);
            var catalog = new AppCatalog(new[]
            {
                new AppDefinition(
                    "harness",
                    "Remote AI Agent Harness",
                    options.ExecutablePath,
                    new IReadOnlyList<string>[] { new[] { "--sleep" } },
                    true,
                    true)
            });
            var approval = new SyntheticApprovalService();
            var processor = new CommandProcessor(
                new CommandValidator(catalog),
                approval,
                new WindowsAppExecutor(),
                audit,
                TimeSpan.FromSeconds(65));
            var modules = new ModuleProcessor(
                new IModuleHandler[]
                {
                    new GetSystemInfoHandler(),
                    new ListProcessesHandler(),
                    new StopProcessHandler(),
                    new ListDirectoryHandler(rootStore),
                    new ReadFileHandler(rootStore),
                    new WriteFileHandler(rootStore),
                    new DeleteFileHandler(rootStore)
                },
                approval,
                audit,
                TimeSpan.FromSeconds(65));
            using var agent = new RemoteAiAgent(
                new AgentCredential(options.DeviceId, options.DeviceToken, options.WorkerWebSocketUrl),
                catalog,
                processor,
                modules,
                rootStore);
            agent.StatusChanged += status => Console.WriteLine($"STATUS:{status}");
            var exitRequested = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            Console.CancelKeyPress += (_, eventArgs) =>
            {
                eventArgs.Cancel = true;
                exitRequested.TrySetResult(true);
            };
            agent.Start();
            var input = Task.Run(async () =>
            {
                while (await Console.In.ReadLineAsync() is { } line)
                {
                    if (line.Equals("exit", StringComparison.OrdinalIgnoreCase))
                    {
                        break;
                    }
                }
            });
            await Task.WhenAny(input, exitRequested.Task);
            return 0;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"HARNESS_ERROR:{exception.GetType().Name}:{exception.Message}");
            return 1;
        }
    }

    private sealed class SyntheticApprovalService : IApprovalService
    {
        public Task<bool> RequestApprovalAsync(ApprovalRequest request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(!request.RequestId.StartsWith("deny-", StringComparison.OrdinalIgnoreCase));
        }
    }

    private sealed record HarnessOptions(
        string WorkerWebSocketUrl,
        string DeviceId,
        string DeviceToken,
        string DataDirectory,
        string Root,
        string ExecutablePath)
    {
        public static HarnessOptions Parse(string[] args)
        {
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (var index = 0; index < args.Length; index += 2)
            {
                if (index + 1 >= args.Length || !args[index].StartsWith("--", StringComparison.Ordinal))
                {
                    throw new ArgumentException("Argumentos do harness inválidos.");
                }
                values.Add(args[index][2..], args[index + 1]);
            }

            var url = Get(values, "url");
            var uri = new Uri(url, UriKind.Absolute);
            if ((uri.Scheme != "ws" && uri.Scheme != "wss") || !uri.IsLoopback)
            {
                throw new ArgumentException("O harness só aceita WebSocket em loopback.");
            }

            return new HarnessOptions(
                url,
                Get(values, "device-id"),
                Get(values, "device-token"),
                Path.GetFullPath(Get(values, "data-directory")),
                Path.GetFullPath(Get(values, "root")),
                Path.GetFullPath(Get(values, "executable")));
        }

        private static string Get(IReadOnlyDictionary<string, string> values, string name)
        {
            if (!values.TryGetValue(name, out var value) || string.IsNullOrWhiteSpace(value))
            {
                throw new ArgumentException($"Argumento '--{name}' obrigatório.");
            }
            return value;
        }
    }
}
