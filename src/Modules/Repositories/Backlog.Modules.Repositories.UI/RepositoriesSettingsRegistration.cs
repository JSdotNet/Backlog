using Backlog.SharedKernel;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Repositories.UI;

/// <summary>Puts Repositories' two pages on the settings screen: the repositories and the
/// GitHub accounts.</summary>
/// <remarks>
/// An extension method, as whether a host's settings screen carries them is the host's
/// decision. Both sit in Workspace, between Storage &amp; backup and the MCP server.
/// Rule: .devbook/design/settings-pages.md#menu-groups
/// </remarks>
public static class RepositoriesSettingsRegistration
{
    /// <summary>The Repositories page's id, which is also its address.</summary>
    public const string RepositoriesPageId = "repositories";

    /// <summary>The GitHub accounts page's id.</summary>
    public const string AccountsPageId = "accounts";

    /// <summary>The Repositories page's place in Workspace: after Storage &amp; backup (1).</summary>
    public const int RepositoriesOrder = 2;

    /// <summary>The GitHub accounts page's place in Workspace: before the MCP server (4).</summary>
    public const int AccountsOrder = 3;

    /// <summary>The Repositories page as the menu and the search know it.</summary>
    public static SettingsSection RepositoriesPage { get; } = new(
        RepositoriesPageId,
        "Repositories",
        RepositoriesOrder,
        typeof(RepositoriesSettingsPage),
        FeatureKey: null,
        SettingsGroup.Workspace,
        CardTitles: ["Repositories"]);

    /// <summary>The GitHub accounts page as the menu and the search know it.</summary>
    public static SettingsSection AccountsPage { get; } = new(
        AccountsPageId,
        "GitHub accounts",
        AccountsOrder,
        typeof(GitHubAccountsSettingsPage),
        FeatureKey: null,
        SettingsGroup.Workspace,
        CardTitles: ["GitHub accounts", "Signed in with the GitHub CLI", "Add an account by login"]);

    public static IServiceCollection AddRepositoriesSettings(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddSingleton(RepositoriesPage);
        services.AddSingleton(AccountsPage);

        return services;
    }
}
