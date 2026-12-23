namespace RemoteAi.Core;

public sealed class AppCatalog
{
    private readonly Dictionary<string, AppDefinition> _apps;

    public AppCatalog(IEnumerable<AppDefinition> apps)
    {
        _apps = apps.ToDictionary(app => app.Id, StringComparer.OrdinalIgnoreCase);
    }

    public IReadOnlyList<AppSummary> ListEnabled()
    {
        return _apps.Values
            .Where(app => app.Enabled)
            .OrderBy(app => app.Name, StringComparer.OrdinalIgnoreCase)
            .Select(app => new AppSummary(app.Id, app.Name, app.RequiresApproval))
            .ToArray();
    }

    public bool TryGet(string id, out AppDefinition? app)
    {
        return _apps.TryGetValue(id, out app);
    }
}
