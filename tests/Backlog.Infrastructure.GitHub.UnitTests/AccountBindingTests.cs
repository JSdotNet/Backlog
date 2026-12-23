using Backlog.Infrastructure.GitHub;

namespace Backlog.Infrastructure.GitHub.UnitTests;

/// <summary>
/// Where an account lives, where a binding lives, and what survives.
/// <para>
/// The account concept splits across the same seam the repository already does,
/// and the split falls in a different place than "the account record". Which
/// account a repository is worked as is workspace data — "that is my work
/// repository" is true on every install — so it travels in the shared registry
/// beside the alias and the hue. Whether <em>this</em> machine holds a credential
/// for that login is a fact about this machine, so the account list lives in the
/// per-user file. One row is never split across two files.
/// </para>
/// <para>
/// Asserted against the files themselves rather than only through
/// <c>Current</c>, in the idiom <see cref="RepositoryRegistrySplitTests"/>
/// established: a store that composed the right answer while writing a token into
/// the synced folder would pass every test that only read it back.
/// </para>
/// </summary>
public sealed class AccountBindingTests : IDisposable
{
    private const string RegistryUnreadable =
        "The repository registry couldn't be read, so repositories can't be changed right now.";

    private readonly TemporaryDirectory _temp = new("account-binding-tests");

    // --- The highest-value test in the change ---------------------------------

    /// <summary>
    /// <c>SetRepositories</c> rebuilds every row from parsed text and the grammar
    /// has no account in it, so anything
    /// <c>PreserveExistingRepositorySettings</c> does not carry across is destroyed
    /// the moment somebody edits the repositories text box. For the binding that
    /// would mean silently sending the next call out as the wrong identity — the
    /// exact failure the binding exists to stop — and it would happen with no error
    /// and nothing on screen to notice.
    /// </summary>
    [Fact]
    public void Binding_survives_the_repository_list_being_retyped()
    {
        var store = Store();
        Assert.IsType<Ok>(store.SetAccounts([Account("j-schepers_innobv"), Account("JSdotNet")]).Value);
        Assert.IsType<Ok>(store.SetRepositories([Repository("spec", "innovadis-dev", "spec-manager"), Repository("backlog", "JSdotNet", "Backlog")]).Value);
        Assert.IsType<Ok>(store.SetRepositoryAccount("spec", "j-schepers_innobv").Value);
        Assert.IsType<Ok>(store.SetRepositoryAccount("backlog", "JSdotNet").Value);

        // Exactly what Settings does when somebody retypes the text box — same
        // repositories, freshly parsed, no account anywhere in the text.
        var (repositories, errors) = GitHubSettings.ParseText(
            "spec = innovadis-dev/spec-manager\nbacklog = JSdotNet/Backlog");
        Assert.Empty(errors);
        Assert.IsType<Ok>(store.SetRepositories(repositories).Value);

        Assert.Equal("j-schepers_innobv", store.Current.Find("spec")!.Account);
        Assert.Equal("JSdotNet", store.Current.Find("backlog")!.Account);

        // Read through a restart, which is what makes this a test of the file and
        // not of the list that happened to be in memory.
        var reopened = Store();
        Assert.Equal("j-schepers_innobv", reopened.Current.Find("spec")!.Account);
        Assert.Equal("JSdotNet", reopened.Current.Find("backlog")!.Account);
    }

    /// <summary>The other way a row is rebuilt: the alias is a display label, so
    /// renaming it is an ordinary thing to do and must not orphan the binding. The
    /// registry keys on the id, so it survives by definition.</summary>
    [Fact]
    public void A_binding_survives_the_alias_being_renamed()
    {
        var store = Store();
        Assert.IsType<Ok>(store.SetAccounts([Account("JSdotNet")]).Value);
        Assert.IsType<Ok>(store.SetRepositories([Repository("backlog", "JSdotNet", "Backlog")]).Value);
        Assert.IsType<Ok>(store.SetRepositoryAccount("backlog", "JSdotNet").Value);

        var (repositories, errors) = GitHubSettings.ParseText("bl = JSdotNet/Backlog");
        Assert.Empty(errors);
        Assert.IsType<Ok>(store.SetRepositories(repositories).Value);

        // The old alias no longer labels a row; it resolves through the move the
        // relabel recorded (local ADR 0102 §3) to the row it became.
        var reopened = Store();
        Assert.Equal("bl", reopened.Current.Find("backlog")!.Alias);
        Assert.Equal("JSdotNet", reopened.Current.Find("bl")!.Account);
    }

    /// <summary>And the binding survives every other mutator too, because each one
    /// rebuilds the whole value rather than patching one field.</summary>
    [Fact]
    public void A_binding_and_the_accounts_survive_every_other_setting_being_changed()
    {
        var store = Store();
        Assert.IsType<Ok>(store.SetAccounts([Account("JSdotNet", token: "ghp_account")]).Value);
        Assert.IsType<Ok>(store.SetRepositories([Repository("backlog", "JSdotNet", "Backlog")]).Value);
        Assert.IsType<Ok>(store.SetRepositoryAccount("backlog", "JSdotNet").Value);

        Assert.IsType<Ok>(store.SetRepositoryColour("backlog", 4).Value);
        Assert.IsType<Ok>(store.SetCloneDirectory("backlog", _temp.Combine("clone")).Value);
        Assert.IsType<Ok>(store.SetRepositoryToken("backlog", "ghp_repository").Value);
        Assert.IsType<Ok>(store.SetApiEndpoint("https://ghe.example.internal/api/v3").Value);
        Assert.IsType<Ok>(store.SetShowRepositoryColours(true).Value);
        Assert.IsType<Ok>(store.SetDevbookFolder("backlog", ".domain", enabled: false, path: null).Value);

        var reopened = Store();
        Assert.Equal("JSdotNet", reopened.Current.Find("backlog")!.Account);
        Assert.Equal("ghp_account", Assert.Single(reopened.Current.Accounts).Token);
    }

    // --- Which file holds what ------------------------------------------------

    [Fact]
    public void The_binding_is_registry_data_and_the_credential_is_local()
    {
        var store = Store();
        Assert.IsType<Ok>(store.SetAccounts([Account("JSdotNet", token: "ghp_account")]).Value);
        Assert.IsType<Ok>(store.SetRepositories([Repository("backlog", "JSdotNet", "Backlog")]).Value);
        Assert.IsType<Ok>(store.SetRepositoryAccount("backlog", "JSdotNet").Value);

        // The binding travels: it is a statement about the workspace.
        var registry = File.ReadAllText(store.RegistryPath);
        Assert.Contains("\"account\": \"JSdotNet\"", registry, StringComparison.Ordinal);

        // The credential does not, and nothing about the account list does either:
        // install #2 may have no gh at all, or a different set of logins.
        Assert.DoesNotContain("ghp_account", registry, StringComparison.Ordinal);
        Assert.DoesNotContain("\"accounts\"", registry, StringComparison.Ordinal);
        Assert.DoesNotContain("\"credential\"", registry, StringComparison.Ordinal);

        var local = File.ReadAllText(store.SettingsPath);
        Assert.Contains("\"accounts\"", local, StringComparison.Ordinal);
        Assert.Contains("\"login\": \"JSdotNet\"", local, StringComparison.Ordinal);
        Assert.Contains("\"token\"", local, StringComparison.Ordinal);

        // Local, and sealed rather than in the clear (local ADR 0102 §7).
        if (OperatingSystem.IsWindows()) Assert.DoesNotContain("ghp_account", local, StringComparison.Ordinal);

        // And the binding is stated once, in the file that is the authority on it.
        Assert.DoesNotContain("\"account\":", local, StringComparison.Ordinal);
    }

    /// <summary>The mirror of <c>A_token_never_reaches_the_shared_registry</c>: an
    /// account's pasted token is a secret and has no business travelling with a
    /// synced folder either.</summary>
    [Fact]
    public void An_account_token_never_reaches_the_shared_registry()
    {
        var store = Store();
        Assert.IsType<Ok>(store.SetAccounts([Account("JSdotNet", token: "ghp_account")]).Value);
        Assert.IsType<Ok>(store.SetRepositories([Repository("backlog", "JSdotNet", "Backlog")]).Value);
        Assert.IsType<Ok>(store.SetRepositoryAccount("backlog", "JSdotNet").Value);

        Assert.DoesNotContain("ghp_account", File.ReadAllText(store.RegistryPath), StringComparison.Ordinal);

        // Install #2 over the same workspace sees the binding and no credential —
        // an unsatisfied binding, which is exactly the day-one state of a second
        // machine and is a state with a name rather than a wrong-identity call.
        var second = Store("install-2");
        Assert.Equal("JSdotNet", second.Current.Find("backlog")!.Account);
        Assert.Empty(second.Current.Accounts);
        Assert.True(second.Current.AccountForPath("repos/JSdotNet/Backlog").IsUnsatisfied);
    }

    /// <summary>
    /// The hard rule of the credential design, enforced at the model: a
    /// CLI-backed account stores no token, whatever it is handed.
    /// <para>
    /// A <c>gho_</c> token is an OAuth token <c>gh</c> rotates. One written into
    /// this file would go stale and be used anyway — a correctness regression and a
    /// security one.
    /// </para>
    /// </summary>
    [Fact]
    public void A_gh_backed_account_stores_no_token_at_all()
    {
        var store = Store();
        Assert.IsType<Ok>(store.SetAccounts(
        [
            new GitHubAccount("JSdotNet") { Credential = GitHubCredentialKind.GhCli, Token = "gho_from_the_cli" }
        ]).Value);

        Assert.Null(Assert.Single(store.Current.Accounts).Token);
        Assert.DoesNotContain("gho_from_the_cli", File.ReadAllText(store.SettingsPath), StringComparison.Ordinal);

        // And switching an account back to the CLI forgets the token it used to
        // have, rather than leaving a secret behind that nothing will ever use.
        Assert.IsType<Ok>(store.SetAccounts([Account("octocat", token: "ghp_pasted")]).Value);
        Assert.IsType<Ok>(store.SetAccountCredential("octocat", GitHubCredentialKind.GhCli, "gho_from_the_cli").Value);

        Assert.Null(Assert.Single(store.Current.Accounts).Token);
        Assert.DoesNotContain("ghp_pasted", File.ReadAllText(store.SettingsPath), StringComparison.Ordinal);
    }

    // --- Migration ------------------------------------------------------------

    /// <summary>
    /// A workspace nobody has bound anything in writes the rows today's build
    /// writes, with no account key in them. An install that never opens the
    /// Accounts panel produces no diff in its rows — which is the property that
    /// makes this change safe to ship. The one key beside them is the document's
    /// <c>updatedAt</c> stamp (local ADR 0088 §6 and §7), which every change writes.
    /// </summary>
    [Fact]
    public void An_unbound_workspace_writes_no_account_key_at_all()
    {
        var store = Store();
        Assert.IsType<Ok>(store.SetRepositories([Repository("backlog", "JSdotNet", "Backlog")]).Value);
        Assert.IsType<Ok>(store.SetRepositoryColour("backlog", 3).Value);

        var registry = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(store.RegistryPath))!.AsObject();
        Assert.True(registry.Remove("updatedAt"));

        Assert.Equal(
            """
            {
              "repositories": [
                {
                  "id": "JSdotNet/Backlog",
                  "alias": "backlog",
                  "colour": 3
                }
              ]
            }
            """.ReplaceLineEndings(),
            registry.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }).ReplaceLineEndings());
    }

    /// <summary>A registry written before accounts existed has no <c>account</c>
    /// key, which reads as every repository unbound — today's behaviour, and
    /// nothing to migrate.</summary>
    [Fact]
    public void A_registry_from_before_accounts_reads_as_every_repository_unbound()
    {
        WriteRegistryFile("""
            {
              "repositories": [
                { "id": "JSdotNet/Backlog", "alias": "backlog", "colour": 3 },
                { "id": "innovadis-dev/spec-manager", "alias": "spec" }
              ]
            }
            """);

        var store = Store();

        Assert.All(store.Current.Repositories, r => Assert.Null(r.Account));
        Assert.True(store.Current.AccountForPath("repos/JSdotNet/Backlog").IsDefault);
    }

    /// <summary>
    /// Idempotent by construction, which is the discipline every settings document
    /// in this repository follows and the reason none of them carries a version
    /// field: reading a migrated workspace a second time changes neither file.
    /// </summary>
    [Fact]
    public void Reading_a_migrated_workspace_again_changes_neither_file()
    {
        var store = Store();
        Assert.IsType<Ok>(store.SetAccounts([Account("JSdotNet", token: "ghp_account"), Account("octocat")]).Value);
        Assert.IsType<Ok>(store.SetRepositories([Repository("backlog", "JSdotNet", "Backlog")]).Value);
        Assert.IsType<Ok>(store.SetRepositoryAccount("backlog", "JSdotNet").Value);

        var registry = File.ReadAllText(store.RegistryPath);
        var local = File.ReadAllText(store.SettingsPath);

        // Two more opens, because a migration that is only idempotent once is not
        // idempotent.
        _ = Store();
        _ = Store();

        Assert.Equal(registry, File.ReadAllText(store.RegistryPath));
        Assert.Equal(local, File.ReadAllText(store.SettingsPath));
    }

    // --- The mutators ---------------------------------------------------------

    [Fact]
    public void A_binding_can_be_cleared_back_to_the_default()
    {
        var store = Store();
        Assert.IsType<Ok>(store.SetAccounts([Account("JSdotNet")]).Value);
        Assert.IsType<Ok>(store.SetRepositories([Repository("backlog", "JSdotNet", "Backlog")]).Value);
        Assert.IsType<Ok>(store.SetRepositoryAccount("backlog", "JSdotNet").Value);

        Assert.IsType<Ok>(store.SetRepositoryAccount("backlog", null).Value);

        Assert.Null(store.Current.Find("backlog")!.Account);
        Assert.DoesNotContain("\"account\"", File.ReadAllText(store.RegistryPath), StringComparison.Ordinal);
        Assert.Null(Store().Current.Find("backlog")!.Account);
    }

    /// <summary>A login nobody configured is refused rather than stored, because a
    /// binding to a name this machine cannot resolve is a typo that would surface
    /// as a 404 — which is the class of failure this whole change exists to
    /// remove.</summary>
    [Fact]
    public void Binding_to_a_login_that_names_no_account_is_refused()
    {
        var store = Store();
        Assert.IsType<Ok>(store.SetAccounts([Account("JSdotNet")]).Value);
        Assert.IsType<Ok>(store.SetRepositories([Repository("backlog", "JSdotNet", "Backlog")]).Value);

        Assert.Equal(
            "'JSdotNett' is not a configured account.",
            Assert.IsType<Failure>(store.SetRepositoryAccount("backlog", "JSdotNett").Value).Error.Message);

        Assert.Null(store.Current.Find("backlog")!.Account);
    }

    [Fact]
    public void Binding_a_repository_that_is_no_longer_configured_says_so()
    {
        var store = Store();
        Assert.IsType<Ok>(store.SetAccounts([Account("JSdotNet")]).Value);

        Assert.Equal("That repository is no longer configured.", Assert.IsType<Failure>(store.SetRepositoryAccount("backlog", "JSdotNet").Value).Error.Message);
    }

    /// <summary>The binding is registry data, so it is refused while the registry
    /// cannot be read — exactly like the hue, and for the same reason: the list of
    /// what is configured is the thing that could not be read.</summary>
    [Fact]
    public void Binding_while_the_registry_is_unreadable_is_refused()
    {
        WriteRegistryFile("{ this is not json");

        var store = Store();
        Assert.IsType<Ok>(store.SetAccounts([Account("JSdotNet")]).Value);

        Assert.Equal(RegistryUnreadable, Assert.IsType<Failure>(store.SetRepositoryAccount("backlog", "JSdotNet").Value).Error.Message);

        // Every repository correctly reads as unbound and falls back to the
        // default: degrade, do not fail.
        Assert.True(store.Current.AccountForPath("repos/JSdotNet/Backlog").IsDefault);

        // And the accounts are local, so they survive an unreadable registry — a
        // local write is not a statement about which repositories exist.
        Assert.Equal("JSdotNet", Assert.Single(store.Current.Accounts).Login);
        Assert.Equal("{ this is not json", File.ReadAllText(store.RegistryPath));
    }

    /// <summary>
    /// Removing an account is a machine act and deliberately leaves the workspace's
    /// bindings alone. Rewriting the shared registry because somebody forgot a
    /// local credential would let one install erase the other's configuration; what
    /// it leaves instead is an unsatisfied binding, which has a name.
    /// </summary>
    [Fact]
    public void Removing_an_account_leaves_the_workspaces_bindings_alone()
    {
        var store = Store();
        Assert.IsType<Ok>(store.SetAccounts([Account("JSdotNet", token: "ghp_account")]).Value);
        Assert.IsType<Ok>(store.SetRepositories([Repository("backlog", "JSdotNet", "Backlog")]).Value);
        Assert.IsType<Ok>(store.SetRepositoryAccount("backlog", "JSdotNet").Value);

        Assert.IsType<Ok>(store.RemoveAccount("jsdotnet").Value);

        Assert.Empty(store.Current.Accounts);
        Assert.Equal("JSdotNet", store.Current.Find("backlog")!.Account);
        Assert.True(store.Current.AccountForPath("repos/JSdotNet/Backlog").IsUnsatisfied);

        // And the secret went with it, which is what "remove" owes.
        Assert.DoesNotContain("ghp_account", File.ReadAllText(store.SettingsPath), StringComparison.Ordinal);
    }

    [Fact]
    public void Removing_or_changing_an_account_that_is_not_configured_says_so()
    {
        var store = Store();

        Assert.Equal("'octocat' is not a configured account.", Assert.IsType<Failure>(store.RemoveAccount("octocat").Value).Error.Message);
        Assert.Equal(
            "'octocat' is not a configured account.",
            Assert.IsType<Failure>(store.SetAccountCredential("octocat", GitHubCredentialKind.PersonalAccessToken, "ghp_x").Value).Error.Message);
    }

    [Fact]
    public void Accounts_are_stored_once_per_login_and_blank_logins_are_dropped()
    {
        var store = Store();
        Assert.IsType<Ok>(store.SetAccounts(
        [
            new GitHubAccount("  JSdotNet  "),
            new GitHubAccount("jsdotnet") { DisplayName = "the duplicate" },
            new GitHubAccount("   ")
        ]).Value);

        var account = Assert.Single(store.Current.Accounts);
        Assert.Equal("JSdotNet", account.Login);
        Assert.Null(account.DisplayName);
    }

    /// <summary>The binding is stored with the account's own spelling rather than
    /// whatever was typed, so the shared registry states the login the way its
    /// owner writes it.</summary>
    [Fact]
    public void A_binding_is_stored_with_the_accounts_own_spelling()
    {
        var store = Store();
        Assert.IsType<Ok>(store.SetAccounts([Account("JSdotNet")]).Value);
        Assert.IsType<Ok>(store.SetRepositories([Repository("backlog", "JSdotNet", "Backlog")]).Value);

        Assert.IsType<Ok>(store.SetRepositoryAccount("backlog", "JSDOTNET").Value);

        Assert.Equal("JSdotNet", store.Current.Find("backlog")!.Account);
        Assert.Contains("\"account\": \"JSdotNet\"", File.ReadAllText(store.RegistryPath), StringComparison.Ordinal);
    }

    [Fact]
    public void An_accounts_credential_kind_round_trips_through_the_file()
    {
        var store = Store();
        Assert.IsType<Ok>(store.SetAccounts([Account("JSdotNet"), Account("octocat", token: "ghp_octocat")]).Value);

        var reopened = Store();

        Assert.Equal(GitHubCredentialKind.GhCli, reopened.Current.Account("JSdotNet")!.Credential);
        Assert.Equal(GitHubCredentialKind.PersonalAccessToken, reopened.Current.Account("octocat")!.Credential);
        Assert.Equal("ghp_octocat", reopened.Current.Account("octocat")!.Token);

        // Stored by name, so reordering the enum cannot silently re-point every
        // account at a different kind.
        Assert.Contains("\"credential\": \"GhCli\"", File.ReadAllText(store.SettingsPath), StringComparison.Ordinal);
    }

    /// <summary>
    /// An endpoint is a fact about one account - a login on an Enterprise Server is
    /// a login on a different API - so it is written on that row and nowhere else,
    /// and blank means "follow the install".
    /// </summary>
    [Fact]
    public void An_accounts_api_endpoint_is_stored_per_account_and_blank_follows_the_install()
    {
        var store = Store();
        Assert.IsType<Ok>(store.SetAccounts([Account("JSdotNet"), Account("octocat")]).Value);

        Assert.IsType<Ok>(store.SetAccountApiEndpoint("octocat", " https://ghe.example.internal/api/v3/ ").Value);
        Assert.IsType<Failure>(store.SetAccountApiEndpoint("nobody", "https://ghe.example.internal/api/v3").Value);

        var reopened = Store();

        Assert.Equal("https://ghe.example.internal/api/v3", reopened.Current.Account("octocat")!.ApiEndpoint);
        Assert.Null(reopened.Current.Account("JSdotNet")!.ApiEndpoint);
        Assert.Equal(GitHubSettings.DefaultApiEndpoint, reopened.Current.ApiEndpoint);

        // The binding for a user path carries the endpoint with it, which is how a
        // billing read for that login lands on that host.
        Assert.Equal("https://ghe.example.internal/api/v3", reopened.Current.AccountForPath("users/octocat/settings/billing").ApiEndpoint);

        Assert.IsType<Ok>(store.SetAccountApiEndpoint("octocat", "   ").Value);
        Assert.Null(Store().Current.Account("octocat")!.ApiEndpoint);
    }

    /// <summary>A kind this build has never heard of degrades to "ask gh" rather
    /// than refusing to open the file.</summary>
    [Fact]
    public void An_unknown_credential_kind_reads_as_the_cli()
    {
        WriteLocalFile(
            """
            {
              "repositories": [],
              "accounts": [ { "login": "JSdotNet", "credential": "DeviceFlow" } ],
              "apiEndpoint": "https://api.github.com"
            }
            """);

        Assert.Equal(GitHubCredentialKind.GhCli, Assert.Single(Store().Current.Accounts).Credential);
    }

    // --- Helpers --------------------------------------------------------------

    private string WorkspaceRoot => _temp.Combine("workspace");

    private string LocalPath(string install = "install-1") => _temp.Combine(install, "github.json");

    private GitHubSettingsStore Store(string install = "install-1") => new(LocalPath(install), () => WorkspaceRoot);

    private static GitHubRepositoryRef Repository(string alias, string owner, string name, string? token = null) =>
        new(alias, owner, name) { Token = token };

    private static GitHubAccount Account(string login, string? token = null) =>
        token is null
            ? new GitHubAccount(login)
            : new GitHubAccount(login) { Credential = GitHubCredentialKind.PersonalAccessToken, Token = token };

    private void WriteLocalFile(string json)
    {
        var path = LocalPath();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, json);
    }

    private void WriteRegistryFile(string json)
    {
        var path = Path.Combine(WorkspaceRoot, "config", "repos.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, json);
    }

    public void Dispose() => _temp.Dispose();
}
