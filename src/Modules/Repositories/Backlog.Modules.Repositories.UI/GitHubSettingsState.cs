using Backlog.Infrastructure.GitHub;
using Backlog.UI.Components.Settings;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Repositories.UI;

/// <summary>
/// What the settings pages know about GitHub on this machine, held by the Settings screen for as
/// long as it is open and passed to every page it draws: who this machine reaches GitHub as,
/// which logins the GitHub CLI holds, and whether the GitHub integration is on. A page that
/// changes one redraws every page that reads it.
/// </summary>
/// <remarks>Decision: local ADR 0085 §5</remarks>
public sealed class GitHubSettingsState
{
    private readonly GitHubIntegration _gitHub;
    private readonly Func<bool> _integrationEnabled;
    private readonly Action _redraw;

    /// <param name="gitHub">The registry and the accounts, and how GitHub is reached.</param>
    /// <param name="integrationEnabled">Whether the GitHub integration feature is on now; the
    /// key is Work's, so the screen that sees every context answers it.</param>
    /// <param name="redraw">Redraws the screen and every page it holds.</param>
    public GitHubSettingsState(GitHubIntegration gitHub, Func<bool> integrationEnabled, Action redraw)
    {
        ArgumentNullException.ThrowIfNull(gitHub);
        ArgumentNullException.ThrowIfNull(integrationEnabled);
        ArgumentNullException.ThrowIfNull(redraw);

        _gitHub = gitHub;
        _integrationEnabled = integrationEnabled;
        _redraw = redraw;
    }

    /// <summary>The state over the host's GitHub registry and accounts, so the screen that
    /// holds it names no GitHub type (local ADR 0085 §5).</summary>
    /// <param name="services">The host's services, which hold the GitHub integration.</param>
    /// <param name="integrationEnabled">Whether the GitHub integration feature is on now.</param>
    /// <param name="redraw">Redraws the screen and every page it holds.</param>
    public static GitHubSettingsState From(IServiceProvider services, Func<bool> integrationEnabled, Action redraw)
    {
        ArgumentNullException.ThrowIfNull(services);
        return new GitHubSettingsState(services.GetRequiredService<GitHubIntegration>(), integrationEnabled, redraw);
    }

    /// <summary>How many repositories are registered, for the menu's badge.</summary>
    public int RepositoryCount => _gitHub.Repositories.Count;

    /// <summary>How many GitHub accounts are configured, for the menu's badge.</summary>
    public int AccountCount => _gitHub.Settings.Current.Accounts.Count;

    /// <summary>Raised after the GitHub settings file changed: the registry or the accounts.</summary>
    public event Action? SettingsChanged
    {
        add => _gitHub.Settings.Changed += value;
        remove => _gitHub.Settings.Changed -= value;
    }

    /// <summary>The API usage metrics call as this machine's signed-in identity.</summary>
    public string UsageApiEndpoint => _gitHub.Settings.Current.ApiEndpoint;

    /// <summary>Whether that is github.com's, rather than a GitHub Enterprise Server's.</summary>
    public bool UsesDefaultUsageApiEndpoint =>
        string.Equals(UsageApiEndpoint, GitHubSettings.DefaultApiEndpoint, StringComparison.OrdinalIgnoreCase);

    /// <summary>Changes the API usage metrics call. Null when it was saved, else why not.</summary>
    public string? SetUsageApiEndpoint(string? apiEndpoint) => _gitHub.Settings.SetApiEndpoint(apiEndpoint).Refusal();

    /// <summary>The configured accounts as the AI page's usage card lists them: whose usage is
    /// read, and at which endpoint.</summary>
    public IReadOnlyList<GitHubUsageAccount> UsageAccounts =>
        [.. ConfiguredAccounts.Select(account => new GitHubUsageAccount(account.Login, account.ApiEndpoint))];

    /// <summary>Tests what usage is read as: asks GitHub again how this machine reaches it, and
    /// reports the answer to every page as <see cref="ReportConnection"/> does, then whether each
    /// configured account's credential is that account's. One line per question; a call that
    /// throws ends the test with a line saying so.</summary>
    public async Task<IReadOnlyList<GitHubUsageCheckLine>> TestUsageAsync()
    {
        var lines = new List<GitHubUsageCheckLine>();
        try
        {
            var connection = await _gitHub.DescribeConnectionAsync();
            ReportConnection(connection);
            lines.Add(new GitHubUsageCheckLine("This machine", connection.IsConnected, connection.Summary));

            foreach (var account in ConfiguredAccounts)
            {
                var check = await _gitHub.CheckAccountAsync(account);
                lines.Add(new GitHubUsageCheckLine(account.Login, check.Passed, check.Summary));
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            lines.Add(new GitHubUsageCheckLine("GitHub", false, $"Couldn't ask GitHub: {ex.Message}"));
        }

        return lines;
    }

    /// <summary>Whether the GitHub integration feature is on.</summary>
    public bool IntegrationEnabled => _integrationEnabled();

    /// <summary>Raised after a feature was switched on the Features page, once the screen has
    /// settled which pages it offers.</summary>
    public event Action? FeaturesChanged;

    /// <summary>Tells the pages a feature was switched; the Settings screen calls it.</summary>
    public void NotifyFeaturesChanged() => FeaturesChanged?.Invoke();

    /// <summary>How this machine reaches GitHub, or null until it has first been asked. A
    /// re-check keeps the previous answer until the new one arrives, so the AI page's figures
    /// and the menu badge do not dip while it runs.</summary>
    public GitHubConnection? Connection { get; private set; }

    /// <summary>Whether this machine reached GitHub when it was last asked; false until it has
    /// been. What a screen that names no GitHub type reads (local ADR 0085 §5).</summary>
    public bool IsConnected => Connection?.IsConnected == true;

    /// <summary>True while <see cref="CheckConnectionAsync"/> is waiting on an answer.</summary>
    public bool IsCheckingConnection { get; private set; }

    /// <summary>An answer about the connection that a page got for itself.</summary>
    public void ReportConnection(GitHubConnection connection)
    {
        Connection = connection;
        _redraw();
    }

    /// <summary>What the <c>gh</c> CLI last said it is signed in to. Empty until the screen has
    /// rendered once, and empty for good on a machine without <c>gh</c>, which degrades the
    /// picker to typing a login rather than blocking the panel.</summary>
    public IReadOnlyList<GhCliAccount> CliAccounts { get; private set; } = [];

    /// <summary>Asks again how this machine reaches GitHub. The previous answer stands until
    /// the new one arrives; <see cref="IsCheckingConnection"/> says a check is under way.</summary>
    public async Task CheckConnectionAsync()
    {
        IsCheckingConnection = true;
        _redraw();

        try
        {
            Connection = await _gitHub.DescribeConnectionAsync();
        }
        catch (Exception)
        {
            Connection = new GitHubConnection(false, "Couldn't work out how to reach GitHub from this machine.");
        }
        finally
        {
            IsCheckingConnection = false;
        }

        _redraw();
    }

    /// <summary>
    /// Reads the logins <c>gh</c> is signed in to. The screen calls it after its first render:
    /// it is a subprocess, and Settings should not wait on one to open.
    /// </summary>
    public async Task LoadCliAccountsAsync()
    {
        IsLoadingCliAccounts = true;

        try
        {
            CliAccounts = await _gitHub.ListCliAccountsAsync();
        }
        catch (Exception)
        {
            // No gh, or a gh too old to answer: the picker degrades to manual entry.
            CliAccounts = [];
        }
        finally
        {
            IsLoadingCliAccounts = false;
        }

        _redraw();
    }

    /// <summary>True while the CLI's logins are being read again: from the press of
    /// <see cref="RefreshCliAccountsAsync"/> to its last answer, and while
    /// <see cref="LoadCliAccountsAsync"/> waits on <c>gh</c>.</summary>
    public bool IsLoadingCliAccounts { get; private set; }

    /// <summary>Asks again, so a <c>gh auth login</c> in another window is noticed without
    /// restarting the app. The connection probe is what forgets the CLI's previous answer, so it
    /// is re-asked first. Ignored while the logins are already being read.</summary>
    public async Task RefreshCliAccountsAsync()
    {
        if (IsLoadingCliAccounts) return;

        // Set before the probe, so the button is busy for the whole round trip.
        IsLoadingCliAccounts = true;

        try
        {
            await CheckConnectionAsync();
            await LoadCliAccountsAsync();
        }
        finally
        {
            IsLoadingCliAccounts = false;
        }
    }

    /// <summary>
    /// What stands between this account and a call going out as it, or null when nothing does.
    /// The CLI case is judged against the list this screen already read, and only when that list
    /// said something: an empty list means "no gh here to ask", not "gh is not signed in as this".
    /// </summary>
    public string? AccountProblem(GitHubAccount account)
    {
        if (account.Credential is GitHubCredentialKind.PersonalAccessToken && !account.HasToken)
        {
            return $"No personal access token has been pasted for '{account.Login}', so nothing worked as it can reach GitHub.";
        }

        if (account.Credential is GitHubCredentialKind.GhCli
            && CliAccounts.Count > 0
            && !CliAccounts.Any(candidate => GitHubAccount.IsSameLogin(candidate.Login, account.Login)))
        {
            return $"The GitHub CLI on this machine is not signed in as '{account.Login}'. Sign in with `gh auth login`, or give this account a personal access token instead.";
        }

        return null;
    }

    /// <summary>The accounts configured on this machine: listed on the Accounts page, offered
    /// to every repository on the Repositories page, and read by the AI page's usage card.</summary>
    public IReadOnlyList<GitHubAccount> ConfiguredAccounts => _gitHub.Settings.Current.Accounts;

    /// <summary>The identity one repository's calls actually leave as, worked out the way the
    /// transport works it out: by asking the settings for the path.</summary>
    public GitHubAccountChoice RepositoryBinding(GitHubRepositoryRef repository) =>
        _gitHub.Settings.Current.AccountForPath($"repos/{repository.Owner}/{repository.Name}");

    /// <summary>A binding this machine cannot meet, said with both halves somebody needs: what
    /// was being reached for, which the choice carries as its subject, and which account it was
    /// to be reached as.</summary>
    public static string BindingProblem(GitHubAccountChoice binding) => binding.Account is null
        ? $"{binding.Subject} is worked as '{binding.Login}', and this machine has no account for that login. Add it on the Accounts tab, or pick another one here."
        : $"{binding.Subject} is worked as '{binding.Login}', and no personal access token has been pasted for it.";
}

/// <summary>One configured account as the AI page's usage card lists it.</summary>
/// <param name="Login">The GitHub login usage is read as.</param>
/// <param name="ApiEndpoint">The account's own endpoint, or null for the install-wide one.</param>
public sealed record GitHubUsageAccount(string Login, string? ApiEndpoint);

/// <summary>One line of the GitHub usage card's test: whose answer it is, and what GitHub said.</summary>
public sealed record GitHubUsageCheckLine(string Subject, bool Passed, string Detail);
