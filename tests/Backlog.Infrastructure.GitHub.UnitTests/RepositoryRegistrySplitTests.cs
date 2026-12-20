using Backlog.Infrastructure.GitHub;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Infrastructure.GitHub.UnitTests;

/// <summary>
/// The two files a repository is configured in, and the one façade over both.
/// <para>
/// Identity — the <c>owner/name</c> an entry files itself against, the alias
/// somebody types, the hue it wears — is workspace data and lives in the backlog
/// folder, which is the thing that gets synced. The clone directory and the
/// token are machine data and stay in the per-user file. Asserted against the
/// files themselves rather than only through <c>Current</c>, because "which file
/// is this in" is the whole subject: a store that composed the right answer
/// while writing the token into the synced folder would pass every test that
/// only read it back.
/// </para>
/// <para>
/// An install is a per-user file plus a workspace root, so a second install is
/// modelled as a second per-user file over the same root. That is exactly the
/// arrangement the split exists for.
/// </para>
/// </summary>
public class RepositoryRegistrySplitTests : IDisposable
{
    private const string RegistryUnreadable =
        "The repository registry couldn't be read, so repositories can't be changed right now.";

    private const string SaveFailed = "Changed, but the choice couldn't be saved for next time.";

    private readonly TemporaryDirectory _temp = new("repository-registry-split-tests");

    private string WorkspaceRoot => _temp.Combine("workspace");

    private string LocalPath(string install = "install-1") => _temp.Combine(install, "github.json");

    private GitHubSettingsStore Store(string install = "install-1", TimeProvider? clock = null) =>
        new(LocalPath(install), () => WorkspaceRoot, clock);

    private static GitHubRepositoryRef Repository(string alias, string name) => new(alias, "JSdotNet", name);

    // --- The split itself -----------------------------------------------------

    [Fact]
    public void The_registry_holds_identity_and_the_local_file_holds_the_machine_half()
    {
        var store = Store();
        Assert.IsType<Ok>(store.SetRepositories([Repository("backlog", "Backlog")]).Value);
        Assert.IsType<Ok>(store.SetRepositoryColour("backlog", 3).Value);
        Assert.IsType<Ok>(store.SetRepositoryToken("backlog", "ghp_secret").Value);
        Assert.IsType<Ok>(store.SetCloneDirectory("backlog", _temp.Combine("clone")).Value);

        var registry = File.ReadAllText(store.RegistryPath);
        Assert.Contains("\"id\": \"JSdotNet/Backlog\"", registry, StringComparison.Ordinal);
        Assert.Contains("\"alias\": \"backlog\"", registry, StringComparison.Ordinal);
        Assert.Contains("\"colour\": 3", registry, StringComparison.Ordinal);

        // The two things that must never travel with a synced folder: a secret,
        // and a path off this machine's drive letters.
        Assert.DoesNotContain("ghp_secret", registry, StringComparison.Ordinal);
        Assert.DoesNotContain("cloneDirectory", registry, StringComparison.Ordinal);

        var local = File.ReadAllText(store.SettingsPath);
        Assert.Contains("\"id\": \"JSdotNet/Backlog\"", local, StringComparison.Ordinal);
        Assert.Contains("\"token\"", local, StringComparison.Ordinal);
        Assert.Contains("cloneDirectory", local, StringComparison.Ordinal);

        // The token is in this file, sealed rather than in the clear (local ADR 0102 §7).
        if (OperatingSystem.IsWindows()) Assert.DoesNotContain("ghp_secret", local, StringComparison.Ordinal);
        Assert.Equal("ghp_secret", Store().Current.Find("backlog")!.Token);

        // And the identity is stated once, in the file that is the authority on it.
        Assert.DoesNotContain("\"alias\"", local, StringComparison.Ordinal);
        Assert.DoesNotContain("\"owner\"", local, StringComparison.Ordinal);
        Assert.DoesNotContain("\"colour\"", local, StringComparison.Ordinal);
    }

    /// <summary>
    /// The alias is a display label now, so renaming it is an ordinary thing to
    /// do — and it must not orphan the machine half. The overlay keys on the id,
    /// so it survives by definition rather than by the luck of an
    /// alias-or-full-name fallback.
    /// </summary>
    [Fact]
    public void A_clone_directory_survives_the_alias_being_renamed()
    {
        var clone = _temp.Combine("clone");

        var store = Store();
        Assert.IsType<Ok>(store.SetRepositories([Repository("backlog", "Backlog")]).Value);
        Assert.IsType<Ok>(store.SetCloneDirectory("backlog", clone).Value);
        Assert.IsType<Ok>(store.SetRepositoryToken("backlog", "ghp_secret").Value);

        // What Settings does when somebody retypes the text box with a new label.
        var (repositories, errors) = GitHubSettings.ParseText("bl = JSdotNet/Backlog");
        Assert.Empty(errors);
        Assert.IsType<Ok>(store.SetRepositories(repositories).Value);

        // Read through a restart, which is what makes this a test of the file and
        // not of the list that happened to be in memory.
        // The old alias resolves through the move the relabel recorded (local ADR
        // 0102 §3) to the row it became, rather than to nothing.
        var reopened = Store();
        Assert.Equal("bl", reopened.Current.Find("backlog")!.Alias);
        Assert.Equal(clone, reopened.Current.Find("bl")!.CloneDirectory);
        Assert.Equal("ghp_secret", reopened.Current.Find("bl")!.Token);
    }

    /// <summary>
    /// The other rename: the coordinate moves, which is what a repository renamed
    /// on GitHub looks like, and an alias that was the old name follows it (local
    /// ADR 0102 §3), leaving an alias move behind. Asked for by name rather than
    /// typed into the list. Everything the row held — both halves — is under the
    /// new id afterwards, the old id is a row in neither file, and the registry
    /// remembers the move so nothing is left for a later pass to mistake for a
    /// second repository.
    /// </summary>
    [Fact]
    public void Renaming_a_repository_carries_everything_and_records_the_move()
    {
        var clone = _temp.Combine("clone");
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 9, 18, 10, 0, 0, TimeSpan.Zero));

        var store = Store(clock: clock);
        Assert.IsType<Ok>(store.SetRepositories([Repository("backlog", "Backlog")]).Value);
        Assert.IsType<Ok>(store.SetCloneDirectory("backlog", clone).Value);
        Assert.IsType<Ok>(store.SetRepositoryToken("backlog", "ghp_secret").Value);
        Assert.IsType<Ok>(store.SetRepositoryColour("backlog", 3).Value);
        Assert.IsType<Ok>(store.SetDevbookSource("backlog", "docs", useLocalFolder: false).Value);

        Assert.IsType<Ok>(store.RenameRepository("backlog", "JSdotNet/Backlog-renamed", out var rename).Value);

        Assert.NotNull(rename);
        Assert.Equal(("JSdotNet/Backlog", "JSdotNet/Backlog-renamed", clock.GetUtcNow()), (rename.OldId, rename.NewId, rename.At));

        var reopened = Store();
        var renamed = Assert.Single(reopened.Current.Repositories);
        Assert.Equal("JSdotNet/Backlog-renamed", renamed.FullName);
        Assert.Equal("backlog-renamed", renamed.Alias);
        Assert.Equal(clone, renamed.CloneDirectory);
        Assert.Equal("ghp_secret", renamed.Token);
        Assert.Equal(3, renamed.Colour);
        Assert.Equal("docs", renamed.DevbookBranch);

        Assert.Equal([rename], reopened.Current.Renames);
        Assert.Equal(new AliasMove("backlog", "backlog-renamed", "JSdotNet/Backlog-renamed", rename.At), Assert.Single(reopened.Current.AliasMoves));
        Assert.DoesNotContain("\"id\": \"JSdotNet/Backlog\"", File.ReadAllText(store.RegistryPath), StringComparison.Ordinal);
        Assert.DoesNotContain("JSdotNet/Backlog\"", File.ReadAllText(store.SettingsPath), StringComparison.Ordinal);
    }

    /// <summary>
    /// The record is what lets the old coordinate keep resolving: an entry that
    /// still names it — on this install, or on one the registry reached before
    /// the entries did — finds the repository it became, through as many renames
    /// as it has been through. A row always wins over a record, so a repository
    /// re-created under a retired name is that repository, and the spent record
    /// is dropped on the save that re-created it.
    /// </summary>
    [Fact]
    public void An_old_id_resolves_to_the_repository_it_became_until_the_name_is_configured_again()
    {
        var store = Store();
        Assert.IsType<Ok>(store.SetRepositories([Repository("backlog", "Backlog")]).Value);
        Assert.IsType<Ok>(store.RenameRepository("backlog", "JSdotNet/Backlog-2", out _).Value);
        Assert.IsType<Ok>(store.RenameRepository("backlog", "Someone/Backlog-3", out _).Value);

        Assert.Equal("Someone/Backlog-3", store.Current.Find("JSdotNet/Backlog")!.FullName);
        Assert.Equal("Someone/Backlog-3", store.Current.Find("jsdotnet/backlog-2")!.FullName);
        Assert.Equal("Someone/Backlog-3", Store().Current.Find("JSdotNet/Backlog")!.FullName);

        var (repositories, _) = GitHubSettings.ParseText("backlog3 = Someone/Backlog-3\nJSdotNet/Backlog");
        Assert.IsType<Ok>(store.SetRepositories(repositories).Value);

        Assert.Equal("JSdotNet/Backlog", store.Current.Find("JSdotNet/Backlog")!.FullName);
        var kept = Assert.Single(store.Current.Renames);
        Assert.Equal(("JSdotNet/Backlog-2", "Someone/Backlog-3"), (kept.OldId, kept.NewId));
    }

    [Fact]
    public void A_rename_is_refused_for_a_non_coordinate_or_the_same_name()
    {
        var store = Store();
        Assert.IsType<Ok>(store.SetRepositories([Repository("backlog", "Backlog"), Repository("docs", "Docs")]).Value);

        Assert.Equal(
            Error.Validation("repositories.rename_not_a_coordinate", "Write the new name as owner/repo."),
            Assert.IsType<Failure>(store.RenameRepository("backlog", "just-a-name", out var rename).Value).Error);
        Assert.Null(rename);
        Assert.Equal(
            Error.Validation("repositories.rename_unchanged", "That is already the repository's name."),
            Assert.IsType<Failure>(store.RenameRepository("backlog", "jsdotnet/backlog", out _).Value).Error);
        Assert.Equal(
            Error.NotFound("repositories.not_configured", "That repository is no longer configured."),
            Assert.IsType<Failure>(store.RenameRepository("nobody", "JSdotNet/Other", out _).Value).Error);

        Assert.Empty(store.Current.Renames);
        Assert.Equal("JSdotNet/Backlog", store.Current.Find("backlog")!.FullName);
    }

    /// <summary>
    /// Renaming onto a repository that is already configured folds the renamed
    /// one into it. The case this exists for is a placeholder a plan import
    /// registered — <c>finance/finance</c> — standing beside the real
    /// <c>JSdotNet/finance</c>: the placeholder's row goes, the real one is left
    /// exactly as somebody configured it, and the record makes the old id
    /// resolve to it, so the entries that name it can follow.
    /// </summary>
    [Fact]
    public void A_rename_onto_a_configured_repository_merges_into_it()
    {
        var clone = _temp.Combine("finance");

        var store = Store();
        Assert.IsType<Ok>(store.SetRepositories(
        [
            new GitHubRepositoryRef("finance", "JSdotNet", "finance"),
            new GitHubRepositoryRef("finance-finance", "finance", "finance")
        ]).Value);
        Assert.IsType<Ok>(store.SetCloneDirectory("finance", clone).Value);
        Assert.IsType<Ok>(store.SetRepositoryColour("finance", 3).Value);

        Assert.IsType<Ok>(store.RenameRepository("finance-finance", "jsdotnet/Finance", out var rename).Value);

        Assert.Equal(("finance/finance", "JSdotNet/finance"), (rename!.OldId, rename.NewId));
        var kept = Assert.Single(store.Current.Repositories);
        Assert.Equal(("finance", "JSdotNet/finance", clone, 3), (kept.Alias, kept.FullName, kept.CloneDirectory, kept.Colour));
        Assert.Equal("JSdotNet/finance", Store().Current.Find("finance/finance")!.FullName);
    }

    // --- Removal is remembered ------------------------------------------------

    /// <summary>
    /// Entries that still name a removed repository must not bring it back. The
    /// start-up reconcile pass registers an id nothing answers to — that is how a
    /// repository registered on another install arrives here — so a removal
    /// that left no trace was undone on the next start. The registry remembers
    /// it, beside the rename record and for the same reason: the entries travel
    /// by a different route than the list.
    /// </summary>
    [Fact]
    public void A_removed_repository_is_remembered_in_the_shared_registry()
    {
        var store = Store();
        Assert.IsType<Ok>(store.SetRepositories([Repository("backlog", "Backlog"), new GitHubRepositoryRef("finance-finance", "finance", "finance")]).Value);

        Assert.IsType<Ok>(store.RemoveRepository("finance-finance").Value);

        Assert.True(store.Current.WasRemoved("Finance/Finance"));
        Assert.True(Store("install-2").Current.WasRemoved("finance/finance"));
        Assert.False(store.Current.WasRemoved("JSdotNet/Backlog"));
    }

    [Fact]
    public void A_line_dropped_from_the_list_is_a_removal_too()
    {
        var store = Store();
        Assert.IsType<Ok>(store.SetRepositories([Repository("backlog", "Backlog"), Repository("docs", "Docs")]).Value);

        var (repositories, _) = GitHubSettings.ParseText("JSdotNet/Backlog");
        Assert.IsType<Ok>(store.SetRepositories(repositories).Value);

        Assert.True(store.Current.WasRemoved("JSdotNet/Docs"));
        Assert.False(store.Current.WasRemoved("JSdotNet/Backlog"));
    }

    /// <summary>A host that seeds a fixed list at start-up replaces whatever the
    /// shared workspace held, and that reset is nobody's removal.</summary>
    [Fact]
    public void A_seeded_list_records_nothing_it_replaces_as_removed()
    {
        var store = Store();
        Assert.IsType<Ok>(store.SetRepositories([Repository("backlog", "Backlog"), Repository("docs", "Docs")]).Value);

        Assert.IsType<Ok>(store.SetRepositories([Repository("backlog", "Backlog")], rememberRemovals: false).Value);

        Assert.Empty(store.Current.Removals);
    }

    /// <summary>A rename is not a removal: the old id is answered by the rename
    /// record, and remembering it as removed as well would be a second, and
    /// wrong, answer to the same question.</summary>
    [Fact]
    public void A_renamed_or_merged_id_is_not_recorded_as_removed()
    {
        var store = Store();
        Assert.IsType<Ok>(store.SetRepositories([Repository("backlog", "Backlog"), Repository("docs", "Docs")]).Value);

        Assert.IsType<Ok>(store.RenameRepository("backlog", "JSdotNet/Backlog-2", out _).Value);
        Assert.IsType<Ok>(store.RenameRepository("docs", "JSdotNet/Backlog-2", out _).Value);

        Assert.Empty(store.Current.Removals);
    }

    /// <summary>Configuring the id again is the person changing their mind,
    /// whether they typed it or a plan import registered it, so the record is
    /// spent on the save that re-created the row.</summary>
    [Fact]
    public void Adding_a_removed_repository_again_forgets_the_removal()
    {
        var store = Store();
        Assert.IsType<Ok>(store.SetRepositories([Repository("backlog", "Backlog"), Repository("docs", "Docs")]).Value);
        Assert.IsType<Ok>(store.RemoveRepository("docs").Value);

        Assert.IsType<Ok>(store.SetRepositories([.. store.Current.Repositories, Repository("docs", "Docs")]).Value);

        Assert.False(store.Current.WasRemoved("JSdotNet/Docs"));
        Assert.Empty(Store().Current.Removals);
    }

    [Fact]
    public void The_removal_record_is_absent_from_the_file_until_there_is_one()
    {
        var store = Store();
        Assert.IsType<Ok>(store.SetRepositories([Repository("backlog", "Backlog")]).Value);

        Assert.DoesNotContain("removals", File.ReadAllText(store.RegistryPath), StringComparison.OrdinalIgnoreCase);

        Assert.IsType<Ok>(store.RemoveRepository("backlog").Value);
        Assert.Contains("\"removals\"", File.ReadAllText(store.RegistryPath), StringComparison.Ordinal);
    }

    /// <summary>
    /// The text box does not rename. A line that kept its alias and changed its
    /// coordinate is a removed repository beside a new one — because for a line
    /// written without an alias of its own, which is most of them, the alias
    /// <em>is</em> the name and there is nothing to keep. So nothing is carried,
    /// and nothing is recorded: the same edit means the same thing whichever
    /// way the line was written.
    /// </summary>
    [Fact]
    public void A_changed_owner_name_typed_into_the_list_is_a_new_repository_not_a_rename()
    {
        var store = Store();
        Assert.IsType<Ok>(store.SetRepositories([Repository("backlog", "Backlog")]).Value);
        Assert.IsType<Ok>(store.SetCloneDirectory("backlog", _temp.Combine("clone")).Value);

        var (repositories, errors) = GitHubSettings.ParseText("backlog = JSdotNet/Backlog-renamed");
        Assert.Empty(errors);
        Assert.IsType<Ok>(store.SetRepositories(repositories).Value);

        var replaced = Assert.Single(store.Current.Repositories);
        Assert.Equal("JSdotNet/Backlog-renamed", replaced.FullName);
        Assert.Null(replaced.CloneDirectory);
        Assert.Empty(store.Current.Renames);
        Assert.Null(store.Current.Find("JSdotNet/Backlog"));
    }

    /// <summary>Two lines that swap labels are two relabels: each old id is
    /// still in the list under the other alias, so both rows keep their own
    /// machine half.</summary>
    [Fact]
    public void Swapping_two_aliases_relabels_and_each_row_keeps_its_own_clone()
    {
        var backlogClone = _temp.Combine("backlog");
        var docsClone = _temp.Combine("docs");

        var store = Store();
        Assert.IsType<Ok>(store.SetRepositories([Repository("backlog", "Backlog"), Repository("docs", "Docs")]).Value);
        Assert.IsType<Ok>(store.SetCloneDirectory("backlog", backlogClone).Value);
        Assert.IsType<Ok>(store.SetCloneDirectory("docs", docsClone).Value);

        var (repositories, _) = GitHubSettings.ParseText("docs = JSdotNet/Backlog\nbacklog = JSdotNet/Docs");
        Assert.IsType<Ok>(store.SetRepositories(repositories).Value);

        Assert.Equal(backlogClone, store.Current.Find("docs")!.CloneDirectory);
        Assert.Equal(docsClone, store.Current.Find("backlog")!.CloneDirectory);
    }

    /// <summary>A registry written before renames existed reads exactly as it
    /// did, and one nobody has renamed anything in is written exactly as it
    /// was: the record appears in the file only once there is one.</summary>
    [Fact]
    public void The_record_is_absent_from_the_file_until_there_is_one()
    {
        var store = Store();
        Assert.IsType<Ok>(store.SetRepositories([Repository("backlog", "Backlog")]).Value);

        Assert.DoesNotContain("renames", File.ReadAllText(store.RegistryPath), StringComparison.OrdinalIgnoreCase);
        Assert.Empty(Store().Current.Renames);

        Assert.IsType<Ok>(store.RenameRepository("backlog", "JSdotNet/Backlog-2", out _).Value);
        Assert.Contains("\"renames\"", File.ReadAllText(store.RegistryPath), StringComparison.Ordinal);
    }

    [Fact]
    public void A_token_never_reaches_the_shared_registry()
    {
        var store = Store();
        Assert.IsType<Ok>(store.SetRepositories([Repository("backlog", "Backlog")]).Value);
        Assert.IsType<Ok>(store.SetRepositoryToken("backlog", "ghp_secret").Value);

        Assert.DoesNotContain("ghp_secret", File.ReadAllText(store.RegistryPath), StringComparison.Ordinal);

        // Still remembered, though — local is where it belongs, not where it is
        // forgotten.
        Assert.Equal("ghp_secret", Store().Current.Find("backlog")!.Token);

        // And a second install over the same workspace never sees it.
        Assert.Null(Store("install-2").Current.Find("backlog")!.Token);
    }

    /// <summary>A token is a secret. Leaving one behind after "remove" is worse
    /// than losing the clone path beside it, so the overlay row goes with the
    /// registry row.</summary>
    [Fact]
    public void Removing_a_repository_takes_its_token_with_it()
    {
        var store = Store();
        Assert.IsType<Ok>(store.SetRepositories([Repository("backlog", "Backlog"), Repository("docs", "Docs")]).Value);
        Assert.IsType<Ok>(store.SetRepositoryToken("docs", "ghp_docs").Value);

        Assert.IsType<Ok>(store.RemoveRepository("docs").Value);

        Assert.DoesNotContain("ghp_docs", File.ReadAllText(store.SettingsPath), StringComparison.Ordinal);
        Assert.DoesNotContain("JSdotNet/Docs", File.ReadAllText(store.SettingsPath), StringComparison.Ordinal);

        // The registry keeps the id only as a removal record, never as a row.
        var reread = Store("install-2").Current;
        Assert.Null(reread.Find("JSdotNet/Docs"));
        Assert.True(reread.WasRemoved("JSdotNet/Docs"));
    }

    /// <summary>The same pruning for the other way a repository leaves the list:
    /// somebody retypes the text box without its line.</summary>
    [Fact]
    public void Retyping_the_list_without_a_line_prunes_its_overlay_row()
    {
        var store = Store();
        Assert.IsType<Ok>(store.SetRepositories([Repository("backlog", "Backlog"), Repository("docs", "Docs")]).Value);
        Assert.IsType<Ok>(store.SetRepositoryToken("docs", "ghp_docs").Value);

        var (repositories, errors) = GitHubSettings.ParseText("backlog = JSdotNet/Backlog");
        Assert.Empty(errors);
        Assert.IsType<Ok>(store.SetRepositories(repositories).Value);

        Assert.DoesNotContain("ghp_docs", File.ReadAllText(store.SettingsPath), StringComparison.Ordinal);
        Assert.Equal(["backlog"], Store().Current.Repositories.Select(r => r.Alias));
    }

    // --- Degraded registry ----------------------------------------------------

    /// <summary>
    /// A corrupt shared file must never stop the app from opening — the rule the
    /// local file has always followed. Every write that would touch the shared
    /// file is refused with the honest reason, because the list it would act on
    /// is exactly the file that could not be read.
    /// </summary>
    [Fact]
    public void A_corrupt_registry_still_opens_the_app_and_refuses_repository_writes()
    {
        WriteRegistryFile("{ this is not json");

        var store = Store();

        Assert.Equal(RegistryUnreadable, store.RegistryError);
        Assert.Empty(store.Current.Repositories);

        Assert.Equal(RegistryUnreadable, Assert.IsType<Failure>(store.SetRepositories([Repository("other", "Other")]).Value).Error.Message);
        Assert.Equal(RegistryUnreadable, Assert.IsType<Failure>(store.SetRepositoryColour("backlog", 2).Value).Error.Message);
        Assert.Equal(RegistryUnreadable, Assert.IsType<Failure>(store.RemoveRepository("backlog").Value).Error.Message);

        // Refused, not applied-and-reported: the in-memory list is untouched.
        Assert.Empty(store.Current.Repositories);

        // And nothing wrote over the file that could not be read, so whatever it
        // holds is still there to be repaired by hand.
        Assert.Equal("{ this is not json", File.ReadAllText(store.RegistryPath));
    }

    /// <summary>
    /// An install that already went through the split states no identity locally,
    /// so a corrupt registry leaves it with an empty list. That must not be read
    /// as "these repositories are gone, prune their machine half" — the tokens
    /// and clone paths belong to repositories that are perfectly fine, and the
    /// list that says so is exactly the file that could not be read.
    /// </summary>
    [Fact]
    public void A_corrupt_registry_never_prunes_the_overlay()
    {
        WriteLocalFile(
            """
            {
              "repositories": [
                { "id": "JSdotNet/Backlog", "token": "ghp_one" },
                { "id": "JSdotNet/Docs", "token": "ghp_two" }
              ],
              "apiEndpoint": "https://api.github.com"
            }
            """);
        WriteRegistryFile("{ this is not json");

        var store = Store();
        Assert.Empty(store.Current.Repositories);

        // An already-migrated install has no legacy fields to fall back on, so the
        // list is genuinely empty — which is why the reason has to be readable
        // straight away rather than only after somebody tries to write. Settings
        // renders this on load; without it an intact-but-unparseable file reads as
        // "nobody has configured a repository yet".
        Assert.Equal(RegistryUnreadable, store.RegistryError);

        // A local-only write is still allowed — it is not a statement about which
        // repositories exist.
        Assert.IsType<Ok>(store.SetApiEndpoint("https://github.example/api/v3").Value);

        // Both tokens are still there, sealed by the read that found them in the
        // clear (local ADR 0102 §7), so a restart reads them back.
        var local = File.ReadAllText(store.SettingsPath);
        if (OperatingSystem.IsWindows())
        {
            Assert.DoesNotContain("ghp_one", local, StringComparison.Ordinal);
            Assert.DoesNotContain("ghp_two", local, StringComparison.Ordinal);
        }

        WriteRegistryFile("""
            { "repositories": [ { "id": "JSdotNet/Backlog", "alias": "backlog" }, { "id": "JSdotNet/Docs", "alias": "docs" } ] }
            """);
        var repaired = Store();
        Assert.Equal("ghp_one", repaired.Current.Find("backlog")!.Token);
        Assert.Equal("ghp_two", repaired.Current.Find("docs")!.Token);
    }

    /// <summary>Today's contract, verbatim: the change takes effect for this
    /// session and the person is told it may not survive a restart. A registry
    /// that cannot be written is not a reason to refuse the change.</summary>
    [Fact]
    public void An_unwritable_registry_changes_the_session_and_says_so()
    {
        // A folder where the file should be. Nothing can write that path, and
        // nothing reads it as an existing file either, so this is the "missing but
        // unwritable" case rather than the corrupt one.
        Directory.CreateDirectory(Path.Combine(WorkspaceRoot, "config", "repos.json"));

        var store = Store();

        Assert.Equal(SaveFailed, Assert.IsType<Failure>(store.SetRepositories([Repository("backlog", "Backlog")]).Value).Error.Message);
        Assert.Equal("backlog", Assert.Single(store.Current.Repositories).Alias);
    }

    // --- Carry-over -----------------------------------------------------------

    // --- Reading the registry -------------------------------------------------

    /// <summary>The same tolerance the local file has always had for a row
    /// missing its owner or name: the row is dropped and the ones around it still
    /// take effect. The id is one string in the file because the registry is the
    /// authority on the value <c>repo_ids</c> stores — so a value that is not a
    /// coordinate is not a repository.</summary>
    [Fact]
    public void A_registry_row_whose_id_is_not_owner_slash_name_is_dropped_on_read()
    {
        WriteRegistryFile("""
            {
              "repositories": [
                { "id": "JSdotNet/Backlog", "alias": "backlog" },
                { "id": "", "alias": "blank" },
                { "id": "lonely", "alias": "lonely" },
                { "id": "too/many/parts", "alias": "deep" },
                { "id": "/leading", "alias": "leading" },
                { "id": "trailing/", "alias": "trailing" }
              ]
            }
            """);

        var store = Store();

        Assert.Equal(["backlog"], store.Current.Repositories.Select(r => r.Alias));
    }

    /// <summary>The registry is the authority on casing, so both spellings of one
    /// coordinate reach the one row and both read back the way GitHub spells it.
    /// That is what makes an id safe to store: two casings are one target, written
    /// down once.</summary>
    [Fact]
    public void Two_casings_of_one_id_resolve_to_the_registrys_casing()
    {
        var store = Store();
        Assert.IsType<Ok>(store.SetRepositories([Repository("backlog", "Backlog")]).Value);

        Assert.Equal("JSdotNet/Backlog", store.Current.Find("jsdotnet/backlog")!.FullName);
        Assert.Equal("JSdotNet/Backlog", store.Current.Find("JSDOTNET/BACKLOG")!.FullName);

        // And the alias branch answers with the same row, so a caller never has to
        // know which branch it took.
        Assert.Equal("JSdotNet/Backlog", store.Current.Find("backlog")!.FullName);
    }

    // --- Following the workspace ----------------------------------------------

    /// <summary>
    /// The registry lives under the backlog folder, so moving that folder moves
    /// the registry with it — exactly as it moves the task database and the
    /// roadmap plan. The repositories on screen have to become the new
    /// workspace's, which is why the hosts wire <c>RootChanged</c> to
    /// <c>Reload</c> rather than leaving the old list in memory.
    /// </summary>
    [Fact]
    public void Moving_the_workspace_root_reloads_the_registry()
    {
        var root = _temp.Combine("workspace-one");
        var store = new GitHubSettingsStore(LocalPath(), () => root);

        // Deliberately nothing machine-local, so this install has no overlay row
        // to carry into the workspace it moves to.
        Assert.IsType<Ok>(store.SetRepositories([Repository("backlog", "Backlog")]).Value);
        Assert.Equal(["backlog"], store.Current.Repositories.Select(r => r.Alias));

        var moved = _temp.Combine("workspace-two");
        Directory.CreateDirectory(Path.Combine(moved, "config"));
        File.WriteAllText(
            Path.Combine(moved, "config", "repos.json"),
            """{ "repositories": [ { "id": "Someone/Else", "alias": "else" } ] }""");

        var announced = 0;
        store.Changed += () => announced++;

        root = moved;
        store.Reload();

        Assert.Equal(["else"], store.Current.Repositories.Select(r => r.Alias));

        // Announced like any other change, because every surface reading the list
        // is already on screen when the folder moves.
        Assert.Equal(1, announced);
    }

    // --- Helpers --------------------------------------------------------------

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

    public void Dispose()
    {
        _temp.Dispose();
        GC.SuppressFinalize(this);
    }
}
