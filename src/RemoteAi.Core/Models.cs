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
    string AppId,
    string AppName,
    string ExecutablePath,
    IReadOnlyList<string> Arguments);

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
    string Message);

public sealed record AuditEntry(
    string RequestId,
    string AppId,
    string ArgumentsJson,
    string Decision,
    string Message,
    DateTimeOffset TimestampUtc);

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
