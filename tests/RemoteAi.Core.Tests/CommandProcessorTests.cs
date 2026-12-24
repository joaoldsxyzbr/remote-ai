using RemoteAi.Core;
using Xunit;

namespace RemoteAi.Core.Tests;

public sealed class CommandProcessorTests
{
    [Fact]
    public async Task ExecutesAutoApprovedApp()
    {
        var approval = new FakeApproval();
        var executor = new FakeExecutor();
        var processor = CreateProcessor(approval, executor, new FakeAudit());

        var result = await processor.ProcessAsync(TestData.CreateRequest(appId: "calc"));

        Assert.Equal(CommandStatus.Succeeded, result.Status);
        Assert.Equal(0, approval.Calls);
        Assert.Equal(1, executor.Calls);
    }

    [Fact]
    public async Task ExecutesApprovedApp()
    {
        var approval = new FakeApproval { Result = true };
        var executor = new FakeExecutor();
        var processor = CreateProcessor(approval, executor, new FakeAudit());

        var result = await processor.ProcessAsync(TestData.CreateRequest());

        Assert.Equal(CommandStatus.Succeeded, result.Status);
        Assert.Equal(1, approval.Calls);
        Assert.Equal(1, executor.Calls);
    }

    [Fact]
    public async Task DeniesRejectedApproval()
    {
        var executor = new FakeExecutor();
        var processor = CreateProcessor(new FakeApproval(), executor, new FakeAudit());

        var result = await processor.ProcessAsync(TestData.CreateRequest());

        Assert.Equal(CommandStatus.Denied, result.Status);
        Assert.Equal(0, executor.Calls);
    }

    [Fact]
    public async Task DeniesApprovalTimeout()
    {
        var approval = new FakeApproval { Exception = new OperationCanceledException() };
        var executor = new FakeExecutor();
        var processor = CreateProcessor(approval, executor, new FakeAudit());

        var result = await processor.ProcessAsync(TestData.CreateRequest());

        Assert.Equal(CommandStatus.Denied, result.Status);
        Assert.Equal(0, executor.Calls);
    }

    [Fact]
    public async Task DeniesApprovalFailure()
    {
        var approval = new FakeApproval { Exception = new InvalidOperationException() };
        var executor = new FakeExecutor();
        var processor = CreateProcessor(approval, executor, new FakeAudit());

        var result = await processor.ProcessAsync(TestData.CreateRequest());

        Assert.Equal(CommandStatus.Denied, result.Status);
        Assert.Equal(0, executor.Calls);
    }

    [Fact]
    public async Task ReturnsFailureWhenExecutorThrows()
    {
        var executor = new FakeExecutor { Exception = new InvalidOperationException("falha") };
        var processor = CreateProcessor(new FakeApproval(), executor, new FakeAudit());

        var result = await processor.ProcessAsync(TestData.CreateRequest(appId: "calc"));

        Assert.Equal(CommandStatus.Failed, result.Status);
        Assert.Contains("falha", result.Message);
    }

    [Fact]
    public async Task ExecutesDuplicateRequestOnlyOnce()
    {
        var executor = new FakeExecutor();
        var processor = CreateProcessor(new FakeApproval(), executor, new FakeAudit());
        var request = TestData.CreateRequest(appId: "calc");

        var first = await processor.ProcessAsync(request);
        var second = await processor.ProcessAsync(request);

        Assert.Same(first, second);
        Assert.Equal(1, executor.Calls);
    }

    [Fact]
    public async Task ExecutesConcurrentDuplicateOnlyOnce()
    {
        var executor = new FakeExecutor { Delay = TimeSpan.FromMilliseconds(50) };
        var processor = CreateProcessor(new FakeApproval(), executor, new FakeAudit());
        var request = TestData.CreateRequest(appId: "calc");

        var results = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => processor.ProcessAsync(request)));

        Assert.All(results, result => Assert.Equal(CommandStatus.Succeeded, result.Status));
        Assert.Equal(1, executor.Calls);
    }

    [Fact]
    public async Task RecordsAuditEntries()
    {
        var audit = new FakeAudit();
        var processor = CreateProcessor(new FakeApproval { Result = true }, new FakeExecutor(), audit);

        await processor.ProcessAsync(TestData.CreateRequest());

        var entry = Assert.Single(audit.Entries);
        Assert.Equal("Succeeded", entry.Decision);
        Assert.Equal("[]", entry.ArgumentsJson);
    }

    [Fact]
    public async Task DoesNotExecuteOutsideAllowlist()
    {
        var executor = new FakeExecutor();
        var audit = new FakeAudit();
        var processor = CreateProcessor(new FakeApproval(), executor, audit);

        var result = await processor.ProcessAsync(TestData.CreateRequest(appId: "cmd"));

        Assert.Equal(CommandStatus.Denied, result.Status);
        Assert.Equal(0, executor.Calls);
        Assert.Equal("Denied", Assert.Single(audit.Entries).Decision);
    }

    [Fact]
    public async Task DeniesDisconnectDuringApproval()
    {
        using var cancellation = new CancellationTokenSource();
        var approval = new FakeApproval { Callback = cancellation.Cancel };
        var executor = new FakeExecutor();
        var audit = new FakeAudit();
        var processor = CreateProcessor(approval, executor, audit);

        var result = await processor.ProcessAsync(TestData.CreateRequest(), cancellation.Token);

        Assert.Equal(CommandStatus.Denied, result.Status);
        Assert.Equal(0, executor.Calls);
        Assert.Equal("Denied", Assert.Single(audit.Entries).Decision);
    }

    [Fact]
    public async Task DoesNotExecuteWhenDisconnectFollowsApproval()
    {
        using var cancellation = new CancellationTokenSource();
        var approval = new FakeApproval { Result = true, Callback = cancellation.Cancel };
        var executor = new FakeExecutor();
        var audit = new FakeAudit();
        var processor = CreateProcessor(approval, executor, audit);

        var result = await processor.ProcessAsync(TestData.CreateRequest(), cancellation.Token);

        Assert.Equal(CommandStatus.Failed, result.Status);
        Assert.Equal(0, executor.Calls);
        Assert.Equal("Failed", Assert.Single(audit.Entries).Decision);
    }

    private static CommandProcessor CreateProcessor(FakeApproval approval, FakeExecutor executor, FakeAudit audit)
    {
        return new CommandProcessor(
            new CommandValidator(TestData.CreateCatalog()),
            approval,
            executor,
            audit,
            TimeSpan.FromMilliseconds(100));
    }

    private sealed class FakeApproval : IApprovalService
    {
        public bool Result { get; init; }
        public Exception? Exception { get; init; }
        public Action? Callback { get; init; }
        public int Calls { get; private set; }

        public Task<bool> RequestApprovalAsync(ApprovalRequest request, CancellationToken cancellationToken)
        {
            Calls++;
            Callback?.Invoke();
            if (Exception is not null)
            {
                throw Exception;
            }

            return Task.FromResult(Result);
        }
    }

    private sealed class FakeExecutor : IAppExecutor
    {
        private int _calls;
        public Exception? Exception { get; init; }
        public TimeSpan Delay { get; init; }
        public int Calls => _calls;

        public async Task ExecuteAsync(AppDefinition app, IReadOnlyList<string> arguments, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _calls);
            if (Delay > TimeSpan.Zero)
            {
                await Task.Delay(Delay, cancellationToken);
            }

            if (Exception is not null)
            {
                throw Exception;
            }
        }
    }

    private sealed class FakeAudit : IAuditLog
    {
        public List<AuditEntry> Entries { get; } = [];

        public Task RecordAsync(AuditEntry entry, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Entries.Add(entry);
            return Task.CompletedTask;
        }
    }
}
