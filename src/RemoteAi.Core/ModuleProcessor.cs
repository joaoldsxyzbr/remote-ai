namespace RemoteAi.Core;

public sealed class ModuleProcessor
{
    private readonly IReadOnlyDictionary<string, IModuleHandler> _handlers;
    private readonly IApprovalService _approval;
    private readonly IAuditLog _audit;
    private readonly TimeSpan _approvalTimeout;
    private readonly RequestCache<CommandResult> _cache;

    public ModuleProcessor(
        IEnumerable<IModuleHandler> handlers,
        IApprovalService approval,
        IAuditLog audit,
        TimeSpan approvalTimeout,
        RequestCache<CommandResult>? cache = null)
    {
        if (approvalTimeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(approvalTimeout));
        }

        _handlers = handlers.ToDictionary(handler => handler.Operation, StringComparer.Ordinal);
        _approval = approval;
        _audit = audit;
        _approvalTimeout = approvalTimeout;
        _cache = cache ?? new RequestCache<CommandResult>();
    }

    public IReadOnlyList<string> Operations => _handlers.Keys.OrderBy(operation => operation, StringComparer.Ordinal).ToArray();

    public bool CanHandle(string operation)
    {
        return _handlers.ContainsKey(operation);
    }

    public Task<CommandResult> ProcessAsync(ModuleRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return _cache.GetOrAdd(
            request.RequestId,
            () => ProcessNewAsync(request, cancellationToken))
            ?? CompleteAsync(
                request,
                CommandStatus.Failed,
                "Limite local de requisições excedido.",
                "[]",
                CancellationToken.None);
    }

    private async Task<CommandResult> ProcessNewAsync(ModuleRequest request, CancellationToken cancellationToken)
    {
        if (!_handlers.TryGetValue(request.Operation, out var handler))
        {
            return await CompleteAsync(request, CommandStatus.Denied, "Operação não permitida.", "[]", cancellationToken);
        }

        ModuleValidationResult validation;
        try
        {
            validation = await handler.ValidateAsync(request, cancellationToken);
        }
        catch (Exception exception)
        {
            return await CompleteAsync(request, CommandStatus.Failed, $"Falha na validação: {exception.Message}", "[]", CancellationToken.None);
        }

        if (!validation.Success)
        {
            return await CompleteAsync(request, CommandStatus.Denied, validation.Error ?? "Operação negada.", validation.AuditArgumentsJson, cancellationToken);
        }

        if (validation.RequiresApproval)
        {
            var approved = false;
            try
            {
                if (validation.Approval is null)
                {
                    throw new InvalidOperationException("Aprovação não configurada.");
                }

                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(_approvalTimeout);
                approved = await _approval.RequestApprovalAsync(validation.Approval, timeout.Token);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception)
            {
            }

            if (!approved)
            {
                return await CompleteAsync(request, CommandStatus.Denied, "Ação não aprovada no Windows.", validation.AuditArgumentsJson, CancellationToken.None);
            }
        }

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var execution = await handler.ExecuteAsync(request, cancellationToken);
            return await CompleteAsync(request, CommandStatus.Succeeded, execution.Message, validation.AuditArgumentsJson, cancellationToken, execution.Data);
        }
        catch (OperationCanceledException)
        {
            return await CompleteAsync(request, CommandStatus.Failed, "Execução cancelada.", validation.AuditArgumentsJson, CancellationToken.None);
        }
        catch (Exception exception)
        {
            return await CompleteAsync(request, CommandStatus.Failed, $"Falha na operação: {exception.Message}", validation.AuditArgumentsJson, CancellationToken.None);
        }
    }

    private async Task<CommandResult> CompleteAsync(
        ModuleRequest request,
        CommandStatus status,
        string message,
        string auditArgumentsJson,
        CancellationToken cancellationToken,
        object? data = null)
    {
        var result = new CommandResult(request.RequestId, status, message, data);
        await _audit.RecordAsync(
            new AuditEntry(
                request.RequestId,
                request.Operation,
                auditArgumentsJson,
                status.ToString(),
                message,
                DateTimeOffset.UtcNow),
            cancellationToken);
        return result;
    }
}
