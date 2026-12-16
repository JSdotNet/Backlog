using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Work.Abstractions.Tasks.Services;

namespace Backlog.Modules.Work.UI.Tasks;

/// <summary>
/// Answers <see cref="IRepositoryDirectory"/> from the repositories already
/// configured in Settings.
/// </summary>
/// <remarks>
/// Reads the store on every access, never a snapshot, so a repository added in
/// Settings while a plan is pasted resolves. Import triggers registration and this
/// performs it (local ADR 0007).
/// </remarks>
internal sealed class SettingsRepositoryDirectory(GitHubSettingsStore settings) : IRepositoryDirectory
{
    private const string RegistrationFailed = "repositories.registration_failed";

    public IReadOnlyList<TasksRepositoryRef> Repositories =>
        [.. settings.Current.Repositories.Select(ToTasks)];

    /// <summary>
    /// <see cref="GitHubSettings.Find"/>'s rule, asked of the store itself: a
    /// name with a <c>/</c> is an id, anything else an alias, and an id the
    /// registry remembers renaming away answers with the repository it became
    /// (local ADR 0060). No bare-name fallback onto <c>Name</c>: an alias-less line
    /// already takes the name as its alias, and a third branch lets two repositories
    /// answer to one word.</summary>
    public TasksRepositoryRef? Resolve(string name)
    {
        var match = Find(name);
        return match is null ? null : ToTasks(match);
    }

    public Result<TasksRepositoryRef> Register(string name)
    {
        // Idempotent by asking the same question Resolve does: a plan naming a
        // repository that already exists is not a request to create a second one.
        // Now that Resolve answers to an id as well, this covers a stored
        // `owner/name` arriving twice, not only an alias.
        if (Resolve(name) is { } existing) return existing;

        // The one grammar the Settings text box reads, reused rather than
        // re-derived. It takes `owner/name`, a browser URL and a `.git` suffix, so
        // a plan or a stored repo_id that states a real coordinate is registered
        // as that coordinate instead of as a placeholder. That is the defect
        // `new GitHubRepositoryRef(alias, alias, alias)` had: it turned `foo/bar`
        // into the full name `foo/bar/foo/bar`.
        var parsed = GitHubRepositoryRef.TryParse(name, out _);

        var registered = parsed is not null
            // TryParse has already derived the alias the way a configured line
            // would: the repository name, lower-cased. `bar` for `foo/bar`, which
            // is what somebody typing `repo:bar` afterwards would expect.
            //
            // Kept distinct from every other repository's alias by the settings'
            // own rule (GitHubSettings.UniqueAlias), which the harness seed uses too.
            ? parsed with { Alias = settings.Current.UniqueAlias(parsed.Alias, parsed) }
            // A bare name states no coordinate, so owner and name stand in as the
            // alias: a syntactically valid coordinate that is plainly not a
            // verified GitHub one, so the repository is usable straight away and
            // obviously wants correcting in Settings — rather than a blank that
            // would have to be special-cased everywhere a repository is drawn.
            : Placeholder(GitHubRepositoryRef.NormalizeAlias(name));

        // Nothing machine-local is stated: no clone directory, no token, knowledge
        // folders left at their defaults. A repository somebody registered on
        // another install arrives here exactly this way, so a directory-less entry
        // is the ordinary shape of a registered repository rather than a lesser
        // one — DevbookFolderSource already answers a blank clone directory with
        // "Add a local clone directory ... in Settings".
        //
        // A save that failed is a registration that failed. AddRepository rather
        // than SetRepositories, because the latter keeps a change whose write did
        // not land in memory for the session: the next Resolve of this name would
        // find that row and the early return above would report success, so a
        // retried import, or the reconcile pass meeting the same id on a second
        // entry, would file entries against a repository gone after a restart.
        // An unreadable registry refuses the change before it reaches memory at
        // all. The store's sentence is the one the Repositories screen shows for
        // the same failure, so it is passed on as it is.
        if (settings.AddRepository(registered) is Failure { Error: var error })
        {
            return new Error(RegistrationFailed, error.Message);
        }

        return ToTasks(registered);
    }

    /// <summary>A configured repository in Work's terms, its archived flag included
    /// (local ADR 0029).</summary>
    private static TasksRepositoryRef ToTasks(GitHubRepositoryRef repository) =>
        new(repository.Alias, repository.Owner, repository.Name) { IsArchived = repository.Archived };

    public bool WasRemoved(string id) => settings.Current.WasRemoved(id);

    private static GitHubRepositoryRef Placeholder(string alias) => new(alias, alias, alias);

    /// <summary>The configured repository a name refers to, matched on shape: a
    /// name containing a <c>/</c> against the <c>owner/name</c> identity without
    /// regard to case, anything else against the alias exactly — both sides of
    /// that comparison having been through the same normalization, the stored one
    /// when it was configured and this one just now. The store's own lookup, so an id
    /// a rename retired still resolves (local ADR 0060).</summary>
    private GitHubRepositoryRef? Find(string name) => settings.Current.Find(name);
}
