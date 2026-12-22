using Backlog.UI.Components.Settings;
using Microsoft.AspNetCore.Components;

namespace Backlog.Modules.Repositories.UI;

/// <summary>
/// What each of Repositories' settings pages is given by the Settings screen: the
/// <see cref="GitHubSettingsState"/> it holds, and whether the page is the one on screen. A page
/// not on screen does not redraw, as the screen keeps every opened page alive.
/// </summary>
public abstract class GitHubSettingsPageBase : ComponentBase
{
    /// <summary>The GitHub facts the screen's pages share.</summary>
    [CascadingParameter]
    public GitHubSettingsState Screen { get; set; } = default!;

    /// <summary>Whether this page is the one on screen.</summary>
    [CascadingParameter(Name = SettingsFrame.ActivePageCascade)]
    public bool Active { get; set; }

    protected override bool ShouldRender() => Active;
}
