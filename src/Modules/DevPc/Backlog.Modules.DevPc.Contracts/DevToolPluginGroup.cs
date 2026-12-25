namespace Backlog.Modules.DevPc.Contracts;

/// <summary>
/// The plugins of one source repository, with the marketplaces Claude installs them from: what one
/// Update brings in line with the list, installing and updating what is on and removing what is off.
/// </summary>
/// <param name="Name">The repository as <c>owner/name</c>, or the marketplace's name for plugins that name no source.</param>
/// <param name="Marketplaces">The marketplaces of that repository, in the list's order.</param>
/// <param name="Plugins">Its plugins, in the list's order.</param>
/// <remarks>Rule: .devbook/domain/dev-pc-management/requirements.md#requirement-a-repositorys-update-leaves-its-plugins-as-the-list-has-them</remarks>
public sealed record DevToolPluginGroup(string Name, IReadOnlyList<DevToolInfo> Marketplaces, IReadOnlyList<DevToolInfo> Plugins)
{
    /// <summary>The rows an Update of this repository acts on: the marketplaces first, since its plugins
    /// install from them.</summary>
    public IReadOnlyList<DevToolInfo> Outstanding => [.. Marketplaces.Where(InUpdate), .. Plugins.Where(InUpdate)];

    /// <summary>Whether its repository's Update acts on <paramref name="tool"/>: a marketplace Claude does not
    /// know or has from another source, or a plugin to install, update, switch on or take off a host it is off for.</summary>
    public static bool InUpdate(DevToolInfo tool)
    {
        ArgumentNullException.ThrowIfNull(tool);

        return tool.Kind switch
        {
            DevToolKind.Marketplace => !tool.Installed || tool.MarketplaceMoved,
            DevToolKind.Plugin => tool.CanUpdate || tool.CanInstall || (tool.LeftoverHosts | tool.SwitchedOffHosts) is not DevToolHosts.None,
            _ => false
        };
    }

    /// <summary>The plugins and marketplaces of <paramref name="tools"/> by repository, in the order the
    /// list first names each one.</summary>
    public static IReadOnlyList<DevToolPluginGroup> Of(IEnumerable<DevToolInfo> tools)
    {
        ArgumentNullException.ThrowIfNull(tools);

        var rows = tools.Where(tool => tool.Kind is DevToolKind.Plugin or DevToolKind.Marketplace).ToList();
        var repositories = rows
            .Where(tool => tool.Kind is DevToolKind.Marketplace)
            .GroupBy(tool => tool.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(named => named.Key, named => RepositoryOf(named.First()) ?? named.Key, StringComparer.OrdinalIgnoreCase);

        return
        [
            .. rows
                .GroupBy(NameOf, StringComparer.OrdinalIgnoreCase)
                .Select(group => new DevToolPluginGroup(
                    group.Key,
                    [.. group.Where(tool => tool.Kind is DevToolKind.Marketplace)],
                    [.. group.Where(tool => tool.Kind is DevToolKind.Plugin)]))
        ];

        string NameOf(DevToolInfo tool) => RepositoryOf(tool)
            ?? (tool.Kind is DevToolKind.Marketplace ? tool.Name
                : tool.Marketplace is { } marketplace ? repositories.GetValueOrDefault(marketplace, marketplace)
                : "No repository");
    }

    private static string? RepositoryOf(DevToolInfo tool) =>
        DevToolOutput.ParsePluginSource(tool.Source) is { } source ? $"{source.Owner}/{source.Repository}" : null;
}
