using System.Text.RegularExpressions;

namespace RemoteAi.Core;

public sealed partial class CommandValidator
{
    private readonly AppCatalog _catalog;

    public CommandValidator(AppCatalog catalog)
    {
        _catalog = catalog;
    }

    public CommandValidation Validate(CommandRequest? request)
    {
        if (request is null)
        {
            return new CommandValidation(false, null, "Requisição nula.");
        }

        if (string.IsNullOrEmpty(request.RequestId) || !RequestIdRegex().IsMatch(request.RequestId))
        {
            return new CommandValidation(false, null, "Identificador de requisição inválido.");
        }

        if (string.IsNullOrWhiteSpace(request.AppId) || request.Arguments is null)
        {
            return new CommandValidation(false, null, "Aplicativo ou argumentos inválidos.");
        }

        if (!_catalog.TryGet(request.AppId, out var app) || app is null)
        {
            return new CommandValidation(false, null, "Aplicativo fora da allowlist.");
        }

        if (!app.Enabled)
        {
            return new CommandValidation(false, null, "Aplicativo desabilitado.");
        }

        var allowed = app.AllowedArgumentSets.Any(set =>
            set.Count == request.Arguments.Count &&
            set.SequenceEqual(request.Arguments, StringComparer.Ordinal));
        if (!allowed)
        {
            return new CommandValidation(false, null, "Argumentos fora da allowlist.");
        }

        return new CommandValidation(true, app, null);
    }

    [GeneratedRegex("^[A-Za-z0-9-]{1,128}$", RegexOptions.CultureInvariant)]
    private static partial Regex RequestIdRegex();
}

public sealed record CommandValidation(bool Success, AppDefinition? App, string? Error);
