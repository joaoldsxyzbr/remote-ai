using RemoteAi.Core;
using Xunit;

namespace RemoteAi.Core.Tests;

public sealed class ModuleProcessorTests
{
    [Fact]
    public async Task RejectsUnknownOperation()
    {
        var handler = new FakeHandler();
        var processor = CreateProcessor(handler, new FakeApproval(), new FakeAudit());

        var result = await processor.ProcessAsync(new ModuleRequest("req-1", "unknown", Array.Empty<string>()));

        Assert.Equal(CommandStatus.Denied, result.Status);
        Assert.Equal(0, handler.ValidationCalls);
    }

    [Fact]
    public async Task ExecutesReadOnlyOperationWithData()
    {
        var handler = new FakeHandler { Data = new { value = 42 } };
        var approval = new FakeApproval();
        var processor = CreateProcessor(handler, approval, new FakeAudit());

        var result = await processor.ProcessAsync(Request());

        Assert.Equal(CommandStatus.Succeeded, result.Status);
        Assert.NotNull(result.Data);
        Assert.Equal(0, approval.Calls);
        Assert.Equal(1, handler.ExecutionCalls);
    }

    [Fact]
    public async Task DeniesWhenApprovalIsRejected()
    {
        var handler = new FakeHandler { RequiresApproval = true };
        var processor = CreateProcessor(handler, new FakeApproval(), new FakeAudit());

        var result = await processor.ProcessAsync(Request());

        Assert.Equal(CommandStatus.Denied, result.Status);
        Assert.Equal(0, handler.ExecutionCalls);
    }

    [Fact]
    public async Task ExecutesWhenApprovalIsGranted()
    {
        var handler = new FakeHandler { RequiresApproval = true };
        var processor = CreateProcessor(handler, new FakeApproval { Result = true }, new FakeAudit());

        var result = await processor.ProcessAsync(Request());

        Assert.Equal(CommandStatus.Succeeded, result.Status);
        Assert.Equal(1, handler.ExecutionCalls);
    }

    [Fact]
    public async Task DeniesApprovalTimeout()
    {
        var handler = new FakeHandler { RequiresApproval = true };
        var approval = new FakeApproval { Exception = new OperationCanceledException() };
        var processor = CreateProcessor(handler, approval, new FakeAudit());

        var result = await processor.ProcessAsync(Request());

        Assert.Equal(CommandStatus.Denied, result.Status);
        Assert.Equal(0, handler.ExecutionCalls);
    }

    [Fact]
    public async Task ExecutesDuplicateRequestOnlyOnce()
    {
        var handler = new FakeHandler();
        var processor = CreateProcessor(handler, new FakeApproval(), new FakeAudit());
        var request = Request();

        var first = await processor.ProcessAsync(request);
        var second = await processor.ProcessAsync(request);

        Assert.Same(first, second);
        Assert.Equal(1, handler.ExecutionCalls);
    }

    [Fact]
    public async Task AuditUsesSanitizedArguments()
    {
        var handler = new FakeHandler { AuditArgumentsJson = "[\"path.txt\"]" };
        var audit = new FakeAudit();
        var processor = CreateProcessor(handler, new FakeApproval(), audit);
        var request = new ModuleRequest("req-1", "test_operation", new[] { "path.txt", "secret-content" });

        await processor.ProcessAsync(request);

        var entry = Assert.Single(audit.Entries);
        Assert.Equal("[\"path.txt\"]", entry.ArgumentsJson);
        Assert.DoesNotContain("secret-content", entry.ArgumentsJson);
    }

    [Fact]
    public async Task RejectsNewRequestWhenCacheIsFull()
    {
        var cache = new RequestCache<CommandResult>(maxEntries: 1);
        var processor = CreateProcessor(new FakeHandler(), new FakeApproval(), new FakeAudit(), cache);
        await processor.ProcessAsync(Request());

        var result = await processor.ProcessAsync(new ModuleRequest(
            "req-2",
            "test_operation",
            Array.Empty<string>()));

        Assert.Equal(CommandStatus.Failed, result.Status);
        Assert.Contains("Limite", result.Message);
    }

    [Fact]
    public async Task ReturnsFailureWhenHandlerThrows()
    {
        var handler = new FakeHandler { ExecutionException = new InvalidOperationException("falha") };
        var processor = CreateProcessor(handler, new FakeApproval(), new FakeAudit());

        var result = await processor.ProcessAsync(Request());

        Assert.Equal(CommandStatus.Failed, result.Status);
        Assert.Contains("falha", result.Message);
    }

    [Fact]
    public async Task DeniesApprovalFailure()
    {
        var handler = new FakeHandler { RequiresApproval = true };
        var approval = new FakeApproval { Exception = new InvalidOperationException() };
        var processor = CreateProcessor(handler, approval, new FakeAudit());

        var result = await processor.ProcessAsync(Request());

        Assert.Equal(CommandStatus.Denied, result.Status);
        Assert.Equal(0, handler.ExecutionCalls);
    }

    [Fact]
    public async Task ReturnsFailureWhenValidationThrows()
    {
        var handler = new FakeHandler { ValidationException = new InvalidOperationException("validação") };
        var processor = CreateProcessor(handler, new FakeApproval(), new FakeAudit());

        var result = await processor.ProcessAsync(Request());

        Assert.Equal(CommandStatus.Failed, result.Status);
        Assert.Contains("validação", result.Message);
        Assert.Equal(0, handler.ExecutionCalls);
    }

    [Fact]
    public async Task DeniesDisconnectDuringApproval()
    {
        using var cancellation = new CancellationTokenSource();
        var handler = new FakeHandler { RequiresApproval = true };
        var approval = new FakeApproval { Callback = cancellation.Cancel };
        var audit = new FakeAudit();
        var processor = CreateProcessor(handler, approval, audit);

        var result = await processor.ProcessAsync(Request(), cancellation.Token);

        Assert.Equal(CommandStatus.Denied, result.Status);
        Assert.Equal(0, handler.ExecutionCalls);
        Assert.Equal("Denied", Assert.Single(audit.Entries).Decision);
    }

    [Fact]
    public async Task DoesNotExecuteWhenDisconnectFollowsApproval()
    {
        using var cancellation = new CancellationTokenSource();
        var handler = new FakeHandler { RequiresApproval = true };
        var approval = new FakeApproval { Result = true, Callback = cancellation.Cancel };
        var audit = new FakeAudit();
        var processor = CreateProcessor(handler, approval, audit);

        var result = await processor.ProcessAsync(Request(), cancellation.Token);

        Assert.Equal(CommandStatus.Failed, result.Status);
        Assert.Equal(0, handler.ExecutionCalls);
        Assert.Equal("Failed", Assert.Single(audit.Entries).Decision);
    }

    private static ModuleRequest Request()
    {
        return new ModuleRequest("req-1", "test_operation", Array.Empty<string>());
    }

    private static ModuleProcessor CreateProcessor(
        FakeHandler handler,
        FakeApproval approval,
        FakeAudit audit,
        RequestCache<CommandResult>? cache = null)
    {
        return new ModuleProcessor(new[] { handler }, approval, audit, TimeSpan.FromMilliseconds(100), cache);
    }

    private sealed class FakeHandler : IModuleHandler
    {
        public string Operation => "test_operation";
        public bool RequiresApproval { get; init; }
        public string AuditArgumentsJson { get; init; } = "[]";
        public object? Data { get; init; }
        public Exception? ValidationException { get; init; }
        public Exception? ExecutionException { get; init; }
        public int ValidationCalls { get; private set; }
        public int ExecutionCalls { get; private set; }

        public Task<ModuleValidationResult> ValidateAsync(ModuleRequest request, CancellationToken cancellationToken)
        {
            ValidationCalls++;
            if (ValidationException is not null)
            {
                throw ValidationException;
            }
            var approval = RequiresApproval
                ? new ApprovalRequest(request.RequestId, Operation, "teste", Array.Empty<string>())
                : null;
            return Task.FromResult(new ModuleValidationResult(true, null, RequiresApproval, approval, AuditArgumentsJson));
        }

        public Task<ModuleExecutionResult> ExecuteAsync(ModuleRequest request, CancellationToken cancellationToken)
        {
            ExecutionCalls++;
            if (ExecutionException is not null)
            {
                throw ExecutionException;
            }

            return Task.FromResult(new ModuleExecutionResult("Operação concluída.", Data));
        }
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
