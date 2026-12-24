using System.Text.Json;

namespace RemoteAi.Core;

public sealed class CommandProcessor
{
    private readonly CommandValidator _validator;
    private readonly IApprovalService _approval;
    private readonly IAppExecutor _executor;
    private readonly IAuditLog _audit;
    private readonly TimeSpan _approvalTimeout;
    private readonly RequestCache<CommandResult> _cache;

    public CommandProcessor(
        CommandValidator validator,
        IApprovalService approval,
        IAppExecutor executor,
        IAuditLog audit,
        TimeSpan approvalTimeout,
        RequestCache<CommandResult>? cache = null)
    {
        if (approvalTimeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(approvalTimeout));
        }

        _validator = validator;
        _approval = approval;
        _executor = executor;
        _audit = audit;
        _approvalTimeout = approvalTimeout;
        _cache = cache ?? new RequestCache<CommandResult>();
    }

    public Task<CommandResult> ProcessAsync(CommandRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return _cache.GetOrAdd(
            request.RequestId,
            () => ProcessNewAsync(request, cancellationToken))
            ?? CompleteAsync(
                request,
                CommandStatus.Failed,
                "Limite local de requisições excedido.",
                CancellationToken.None);
    }

    private async Task<CommandResult> ProcessNewAsync(CommandRequest request, CancellationToken cancellationToken)
    {
        var validation = _validator.Validate(request);
        if (!validation.Success)
        {
            return await CompleteAsync(request, CommandStatus.Denied, validation.Error!, cancellationToken);
        }

        var app = validation.App!;
        if (app.RequiresApproval)
        {
            var approved = false;
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(_approvalTimeout);
                approved = await _approval.RequestApprovalAsync(
                    new ApprovalRequest(
                        request.RequestId,
                        "Abrir aplicativo",
                        app.Name,
                        new[] { app.ExecutablePath }.Concat(request.Arguments).ToArray()),
                    timeout.Token);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception)
            {
            }

            if (!approved)
            {
                return await CompleteAsync(request, CommandStatus.Denied, "Ação não aprovada no Windows.", CancellationToken.None);
            }
        }

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            await _executor.ExecuteAsync(app, request.Arguments, cancellationToken);
            return await CompleteAsync(request, CommandStatus.Succeeded, "Aplicativo aberto.", cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return await CompleteAsync(request, CommandStatus.Failed, "Execução cancelada.", CancellationToken.None);
        }
        catch (Exception exception)
        {
            return await CompleteAsync(request, CommandStatus.Failed, $"Falha ao abrir aplicativo: {exception.Message}", CancellationToken.None);
        }
    }

    private async Task<CommandResult> CompleteAsync(
        CommandRequest request,
        CommandStatus status,
        string message,
        CancellationToken cancellationToken)
    {
        var result = new CommandResult(request.RequestId, status, message);
        await _audit.RecordAsync(
            new AuditEntry(
                request.RequestId,
                request.AppId,
                JsonSerializer.Serialize(request.Arguments),
                status.ToString(),
                message,
                DateTimeOffset.UtcNow),
            cancellationToken);
        return result;
    }
}
