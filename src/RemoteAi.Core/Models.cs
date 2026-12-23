namespace RemoteAi.Core;

public sealed record AppDefinition(
    string Id,
    string Name,
    string ExecutablePath,
    IReadOnlyList<IReadOnlyList<string>> AllowedArgumentSets,
    bool RequiresApproval,
    bool Enabled);

public sealed record AppSummary(string Id, string Name, bool RequiresApproval);

public sealed record CommandRequest(
    string RequestId,
    string AppId,
    IReadOnlyList<string> Arguments);

public sealed record ApprovalRequest(
    string RequestId,
    string Operation,
    string Subject,
    IReadOnlyList<string> Details);

public enum CommandStatus
{
    Pending,
    Succeeded,
    Denied,
    Failed
}

public sealed record CommandResult(
    string RequestId,
    CommandStatus Status,
    string Message,
    object? Data = null);

public sealed record AuditEntry(
    string RequestId,
    string AppId,
    string ArgumentsJson,
    string Decision,
    string Message,
    DateTimeOffset TimestampUtc);

public sealed record ModuleRequest(
    string RequestId,
    string Operation,
    IReadOnlyList<string> Arguments);

public sealed record ModuleValidationResult(
    bool Success,
    string? Error,
    bool RequiresApproval,
    ApprovalRequest? Approval,
    string AuditArgumentsJson);

public sealed record ModuleExecutionResult(string Message, object? Data);

public interface IAppExecutor
{
    Task ExecuteAsync(AppDefinition app, IReadOnlyList<string> arguments, CancellationToken cancellationToken);
}

public interface IApprovalService
{
    Task<bool> RequestApprovalAsync(ApprovalRequest request, CancellationToken cancellationToken);
}

public interface IAuditLog
{
    Task RecordAsync(AuditEntry entry, CancellationToken cancellationToken);
}

public interface IModuleHandler
{
    string Operation { get; }
    Task<ModuleValidationResult> ValidateAsync(ModuleRequest request, CancellationToken cancellationToken);
    Task<ModuleExecutionResult> ExecuteAsync(ModuleRequest request, CancellationToken cancellationToken);
}
