using Backlog.Modules.Repositories.UI;

// The component's published namespace, not the folder's: see the note at the top
// of Settings.razor for why the two must differ.
namespace Backlog.Desktop.UI.Shell;

/// <summary>
/// What the Settings pages share, owned by the <see cref="Settings"/> screen and
/// handed to each page it mounts.
/// <para>
/// The facts more than one page reads - the GitHub facts in <see cref="GitHub"/>, a feature
/// switched on the Features page - live here once, so a page that changes one redraws every
/// page that reads it. Being a reference-typed parameter, it redraws every page given it
/// whenever the screen redraws.
/// </para>
/// </summary>
public sealed class SettingsScreenContext
{
    private readonly Action _featuresChanged;

    internal SettingsScreenContext(GitHubSettingsState gitHub, Action featuresChanged)
    {
        GitHub = gitHub;
        _featuresChanged = featuresChanged;
    }

    /// <summary>Who this machine reaches GitHub as and which logins the GitHub CLI holds:
    /// Repositories' pages take it by cascade, the AI page and the menu badge from here.</summary>
    public GitHubSettingsState GitHub { get; }

    /// <summary>A feature was switched: the screen re-checks the page it is on, then the
    /// pages that keep state derived from the features hear it.</summary>
    public void NotifyFeaturesChanged()
    {
        _featuresChanged();
        GitHub.NotifyFeaturesChanged();
    }
}
