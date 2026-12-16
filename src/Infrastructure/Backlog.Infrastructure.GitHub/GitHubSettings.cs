using System.Collections.ObjectModel;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

using Backlog.SharedKernel.Devbook;
using Backlog.SharedKernel.Storage;

using JSdotNet.Domain.Rules;

namespace Backlog.Infrastructure.GitHub;

/// <summary>
/// The GitHub half of the app's settings: which repositories may be pushed to,
/// and how to authenticate.
/// <para>
/// Kept in a per-user file next to the backlog pointer rather than inside the
/// backlog folder itself. The backlog folder is meant to be synced or committed;
/// a token has no business travelling with it.
/// </para>
/// </summary>
public sealed class GitHubSettings
{
    public const string DefaultApiEndpoint = "https://api.github.com";

    /// <summary>An endpoint as requests are built on it: trimmed, without a trailing
    /// slash, and the default when blank.</summary>
    internal static string NormalizeApiEndpoint(string? apiEndpoint) =>
        string.IsNullOrWhiteSpace(apiEndpoint) ? DefaultApiEndpoint : apiEndpoint.Trim().TrimEnd('/');

    /// <summary>Whether an endpoint is github.com's own API, blank counting as it.</summary>
    internal static bool IsDefaultApiEndpoint(string? apiEndpoint) =>
        string.Equals(NormalizeApiEndpoint(apiEndpoint), DefaultApiEndpoint, StringComparison.OrdinalIgnoreCase);

    /// <summary>Repositories in the order they were configured.</summary>
    public List<GitHubRepositoryRef> Repositories { get; init; } = [];

    /// <summary>
    /// The GitHub identities this machine can speak as, in the order they were
    /// configured. Empty is what a settings file written before accounts existed
    /// reads as, and is every install's starting point.
    /// </summary>
    public List<GitHubAccount> Accounts { get; init; } = [];

    public string ApiEndpoint { get; init; } = DefaultApiEndpoint;

    public bool HasRepositoryToken => Repositories.Any(r => !string.IsNullOrWhiteSpace(r.Token));

    /// <summary>The repositories that are not <see cref="GitHubRepositoryRef.Archived"/>,
    /// in the order they were configured: the ones Backlog reads from GitHub.</summary>
    public IReadOnlyList<GitHubRepositoryRef> ActiveRepositories => [.. Repositories.Where(r => !r.Archived)];

    /// <summary>
    /// The repository a single-repository setup falls back to: the first one in the
    /// registry's order that is not archived, never an archived one (local ADR 0029).
    /// Null only when nothing is configured: the store refuses every change that would
    /// leave configured repositories with no active one.
    /// </summary>
    public GitHubRepositoryRef? DefaultRepository => Repositories.FirstOrDefault(DefaultRepositoryIsFirstActive.Check);

    /// <summary>
    /// The default repository is the first in the registry's order that is not archived: an
    /// archived repository is never the default (<c>.devbook/domain/repositories/domain.invariants.md</c>,
    /// local ADR 0079). <see cref="DefaultRepository"/> asks it of each row in order.
    /// </summary>
    public static readonly Guard<GitHubRepositoryRef> DefaultRepositoryIsFirstActive =
        Rule.Guard<GitHubRepositoryRef>(
            "repositories.repository-registry.default-repository-is-first-active",
            repository => !repository.Archived,
            repository => $"{repository.FullName} is archived, so it is not the default repository.");

    /// <summary>
    /// Whether the repository identity hues are drawn at all.
    /// <para>
    /// Off unless somebody turned it on, and off is what an older settings file with no
    /// such property reads as. The hues are a layer over a workspace that reads
    /// perfectly well without them — every surface that carries one also carries the
    /// alias in words — so opting in is the honest default rather than opting out.
    /// </para>
    /// </summary>
    public bool ShowRepositoryColours { get; init; }

    /// <summary>
    /// Every rename the registry remembers, oldest first: the coordinates a
    /// configured repository used to be known by.
    /// <para>
    /// Part of the shared registry rather than of this machine, because the
    /// entries that still name an old coordinate are not all on this machine.
    /// The registry travels by the workspace folder and the entries by the sync
    /// service, and nothing orders the two — so a device that receives the
    /// renamed row before the re-pointed entries would, without this record,
    /// read the old id as a repository nobody has and register it back as a
    /// ghost. With it, the old id resolves to the row it became, whichever half
    /// arrives first.
    /// </para>
    /// </summary>
    public List<RepositoryRename> Renames { get; init; } = [];

    /// <summary>
    /// Every alias move the registry remembers, oldest first: the labels a
    /// configured repository used to answer to (local ADR 0060 §2).
    /// <para>
    /// Shared for the reason <see cref="Renames"/> is. An old alias stays written in
    /// places nothing rewrites — a Brain link, a plan's repository list, a session
    /// record — and in stores a lagging device has not re-keyed yet, so it has to
    /// keep resolving on every device. One edit writes its moves with one
    /// <see cref="AliasMove.At"/>, which is what lets a swap be applied as one
    /// mapping.
    /// </para>
    /// </summary>
    public List<AliasMove> AliasMoves { get; init; } = [];

    /// <summary>
    /// Every repository somebody removed, until it is configured again.
    /// <para>
    /// Shared for the reason <see cref="Renames"/> is. Entries that still name a
    /// removed repository outlive it, and the start-up reconcile pass registers
    /// an id nothing answers to, because that is how a repository registered on
    /// another install arrives. Without this record the pass could not tell the
    /// two apart, and a removal was undone on the next start.
    /// </para>
    /// </summary>
    public List<RepositoryRemoval> Removals { get; init; } = [];

    /// <summary>Whether an id is one somebody removed and has not configured
    /// again. Compared without regard to case, as every id is.</summary>
    public bool WasRemoved(string? id) =>
        !string.IsNullOrWhiteSpace(id)
        && Removals.Any(r => string.Equals(r.Id, id.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The repository a name refers to, or null when nothing configured answers
    /// to it.
    /// <para>
    /// Dispatches on shape, and is the single seam every alias lookup in the app
    /// funnels through — <c>GitHubIntegration.ResolveRepository</c> included — so
    /// it carries the same rule <c>IRepositoryDirectory.Resolve</c> applies. A
    /// name containing a <c>/</c> is an <c>owner/name</c> identity and is matched
    /// against <see cref="GitHubRepositoryRef.FullName"/> without regard to case;
    /// anything else is an alias and is matched exactly, both sides having been
    /// through the same normalization.
    /// </para>
    /// <para>
    /// It used to try alias first and fall back to full name for every input.
    /// Dispatching instead of falling back is what stops an alias that happens
    /// to read like half a coordinate from shadowing a real one, and it is the
    /// reason an id can now be stored on an entry: the stored value resolves by
    /// the branch that is about identity rather than by luck.
    /// </para>
    /// <para>
    /// An id no row carries is looked up in <see cref="Renames"/> before it is
    /// given up on: a coordinate the registry remembers renaming answers with the
    /// row it became, through however many renames it has been through since. A
    /// configured row always wins over a record, so a repository re-created under
    /// a name that was once renamed away is that new repository, not the old one.
    /// </para>
    /// <para>
    /// An alias no row carries is followed through <see cref="AliasMoves"/> the same
    /// way (local ADR 0060 §2), and a row that carries it wins over a move for the
    /// same reason. A caller that keys data by the answer keys it by the returned
    /// row's own alias, never by the alias it asked with.
    /// </para></summary>
    public GitHubRepositoryRef? Find(string? alias)
    {
        if (string.IsNullOrWhiteSpace(alias)) return null;

        var trimmed = alias.Trim();

        if (trimmed.Contains('/', StringComparison.Ordinal))
        {
            return ById(trimmed) ?? ById(RenamedTo(trimmed));
        }

        var normalized = GitHubRepositoryRef.NormalizeAlias(trimmed);
        return ByAlias(normalized) ?? ByAlias(AliasMovedTo(normalized));
    }

    /// <summary>
    /// Where an alias ended up after every move the registry remembers, or the
    /// alias itself when no move names it. The latest move of an alias is the one
    /// followed, as <see cref="RenamedTo"/> follows the latest rename; the walk
    /// stops at the first alias a row carries — the alias asked about included, so
    /// after a swap each alias stays with the row that carries it — because a row
    /// wins over a move, and is bounded by the record's length so a cycle cannot
    /// loop.
    /// </summary>
    public string AliasMovedTo(string alias)
    {
        ArgumentNullException.ThrowIfNull(alias);

        var current = GitHubRepositoryRef.NormalizeAlias(alias);

        for (var hops = 0; hops < AliasMoves.Count; hops++)
        {
            if (ByAlias(current) is not null) break;

            var next = AliasMoves.LastOrDefault(m => string.Equals(m.OldAlias, current, StringComparison.Ordinal));
            if (next is null) break;

            current = next.NewAlias;
        }

        return current;
    }

    private GitHubRepositoryRef? ByAlias(string alias) =>
        Repositories.FirstOrDefault(r => string.Equals(r.Alias, alias, StringComparison.Ordinal));

    /// <summary>
    /// Where a coordinate ended up after every rename the registry remembers, or
    /// the coordinate itself when none names it. The latest record for a
    /// coordinate is the one followed, because a name given up twice ended up
    /// where the second rename put it; and the walk is bounded by the record's
    /// length so a rename back to an earlier name — a genuine cycle — cannot loop.
    /// </summary>
    public string RenamedTo(string id)
    {
        var current = id.Trim();

        for (var hops = 0; hops < Renames.Count; hops++)
        {
            var next = Renames.LastOrDefault(r => string.Equals(r.OldId, current, StringComparison.OrdinalIgnoreCase));
            if (next is null) break;

            current = next.NewId;
        }

        return current;
    }

    private GitHubRepositoryRef? ById(string id) =>
        Repositories.FirstOrDefault(r => string.Equals(r.FullName, id, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The alias a repository about to be added may take: the one asked for, or a
    /// distinct one when a <em>different</em> repository already answers to it.
    /// <para>
    /// Aliases have to stay unique for two reasons: a repository list is judged
    /// invalid on a duplicate alias (<see cref="ParseText"/>), and
    /// <c>RepositoryColours.Resolve</c> keys its answer on the alias, so two rows
    /// sharing one would share a hue and a filter selection.
    /// </para>
    /// <para>
    /// Another repository's alias is never taken to make room: that would be the app
    /// changing a label somebody chose for a repository nobody touched. The newcomer
    /// takes the compound <c>owner-name</c> form instead, then a counter. Here rather
    /// than in any caller — a plan import registering a repository, a host seeding
    /// one, a rename relabelling its own repository — so they cannot pick
    /// differently.
    /// </para>
    /// <para>
    /// A repository's own rename may relabel it (local ADR 0060 §1), which is no
    /// longer the orphaning it once was: the registry records the move, and what is
    /// keyed by the old alias follows it.
    /// </para>
    /// </summary>
    public string UniqueAlias(string alias, GitHubRepositoryRef repository)
    {
        ArgumentNullException.ThrowIfNull(repository);

        var normalized = GitHubRepositoryRef.NormalizeAlias(alias);
        if (!IsTaken(normalized, repository)) return normalized;

        var compound = GitHubRepositoryRef.NormalizeAlias($"{repository.Owner}-{repository.Name}");
        if (!IsTaken(compound, repository)) return compound;

        for (var suffix = 2; ; suffix++)
        {
            var candidate = GitHubRepositoryRef.NormalizeAlias($"{compound}-{suffix}");
            if (!IsTaken(candidate, repository)) return candidate;
        }
    }

    /// <summary>Whether a repository <em>other than this one</em> already answers
    /// to the alias. "Other than this one" is judged on the id, because a
    /// repository holding its own alias is not a collision.</summary>
    private bool IsTaken(string alias, GitHubRepositoryRef repository) =>
        Repositories.Any(other =>
            string.Equals(other.Alias, alias, StringComparison.Ordinal)
            && !string.Equals(other.FullName, repository.FullName, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Which identity hue each configured repository wears, keyed by alias.
    /// <para>
    /// Worked out from the whole list rather than per repository, because an
    /// unchosen repository's hue depends on what its neighbours have claimed. Callers
    /// that need one repository's hue ask this and index into it, so every surface is
    /// reading the same answer.
    /// </para>
    /// </summary>
    public IReadOnlyDictionary<string, int> Colours() => RepositoryColours.Resolve(Repositories);

    /// <summary>The hue a repository wears, or null when the alias names no configured
    /// repository.</summary>
    public int? ColourFor(string? alias)
    {
        var repository = Find(alias);
        return repository is null ? null : Colours().GetValueOrDefault(repository.Alias);
    }

    /// <summary>
    /// The hues the surfaces may draw: <see cref="Colours"/> when the visualization is
    /// on, and nothing at all when it is off.
    /// <para>
    /// The gate is here, beside the answer, for the reason the answer is here: a surface
    /// that decided for itself whether to draw its hue would be deciding for itself what
    /// the identity of a repository looks like, and five surfaces deciding separately is
    /// exactly what <c>.devbook/design/color-scheme.md#band-identity-tokens</c> forbids. One
    /// place answers "which hue", so one place answers "and is it shown".
    /// </para>
    /// <para>
    /// Empty rather than a dictionary of nulls, because empty is a shape every caller
    /// already handles: a repository missing from the map is one that gets no mark, which
    /// is precisely the presentation the off state wants.
    /// </para>
    /// </summary>
    public IReadOnlyDictionary<string, int> VisibleColours() =>
        ShowRepositoryColours ? Colours() : ReadOnlyDictionary<string, int>.Empty;

    /// <summary>The hue a surface may draw for one repository, or null when the alias
    /// names nothing configured <em>or</em> the visualization is off. The two reasons
    /// deliberately look the same to a caller: "no mark" is one state on screen, and a
    /// surface that could tell them apart would be a surface that could act on the
    /// difference.</summary>
    public int? VisibleColourFor(string? alias) => ShowRepositoryColours ? ColourFor(alias) : null;

    /// <summary>The configured account one login names, or null when this machine
    /// holds none. Matched without regard to case, the way GitHub compares a
    /// login.</summary>
    public GitHubAccount? Account(string? login) =>
        string.IsNullOrWhiteSpace(login)
            ? null
            : Accounts.FirstOrDefault(a => GitHubAccount.IsSameLogin(a.Login, login));

    /// <summary>
    /// Whether this machine is configured to reach GitHub with a token at all.
    /// <para>
    /// A different question from "which credential authenticates this path", and
    /// keeping the two apart is the whole point. This one is asked once, by the
    /// availability probe, and means "is there any token anywhere". The other is
    /// asked per call by <see cref="AccountForPath"/>, and is never permitted to
    /// borrow a credential across repositories — that borrowing is the defect.
    /// </para>
    /// <para>
    /// Pasted tokens only. Whether <c>gh</c> can produce a token for a CLI-backed
    /// account is a subprocess away and this is a synchronous predicate; a machine
    /// whose only credential is <c>gh</c> is answered by the CLI transport, which
    /// probes it properly.
    /// </para>
    /// </summary>
    public bool HasAnyCredential => HasRepositoryToken || Accounts.Any(a => a.HasToken);

    /// <summary>
    /// Which identity a call on one API path has to go out as.
    /// <para>
    /// Monotone in specificity, evaluated per call:
    /// </para>
    /// <list type="number">
    /// <item>Bound to an account — that account's credential, and no other. A
    /// binding this machine cannot satisfy fails naming it rather than falling
    /// through, because falling through is how a call for one owner's repository
    /// left carrying another owner's credential and came back a 404.</item>
    /// <item>Unbound, and the repository carries a token of its own — that token.
    /// Unchanged from today, and the token control in Settings already calls itself
    /// a fallback.</item>
    /// <item>Anything else — the default: whatever this machine is signed in as.
    /// That is today's behaviour, which is what makes this change invisible to
    /// somebody who never opens the Accounts panel.</item>
    /// </list>
    /// <para>
    /// Handles every path shape the clients actually send, not just <c>repos/</c>:
    /// the organization and user shapes the Copilot and billing clients build used
    /// to fall past the repository lookup entirely and take the arbitrary first
    /// token in the list, and the <c>search/</c> shape names its subject in the
    /// query rather than in the path.
    /// </para>
    /// </summary>
    public GitHubAccountChoice AccountForPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return GitHubAccountChoice.Default;

        // GraphQL is one endpoint for every repository, so its path names nobody
        // by itself; the client appends the repository after a '#' that neither
        // transport sends. Read before the split below, which would take the '#'
        // for part of the first segment.
        if (GitHubGraphQl.IsGraphQl(path))
        {
            return GitHubGraphQl.RepositoryOf(path) is { } repository
                ? ChoiceForRepository(repository.Owner, repository.Name)
                : GitHubAccountChoice.Default;
        }

        var parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0) return GitHubAccountChoice.Default;

        return parts[0].ToLowerInvariant() switch
        {
            "repos" when parts.Length >= 3 => ChoiceForRepository(parts[1], parts[2]),

            // Copilot reports and the organization billing endpoints. There is no
            // repository in the path, so the answer is whatever the repositories
            // under that owner agree on.
            "orgs" or "organizations" when parts.Length >= 2 => ChoiceForOwner(parts[1]),

            // The user billing endpoints name a login outright, which is a stronger
            // statement than any repository could make about them.
            "users" when parts.Length >= 2 => ChoiceForLogin(parts[1]),

            // A search names its subject in the query rather than in the path, so
            // it read as "nothing identifiable" and went out as the default. In a
            // workspace with one account that was invisible; in one with two it is
            // a count for the wrong identity, or a zero for a private repository
            // the default account simply cannot see — and a zero is not an error,
            // so nothing on screen would say so.
            "search" => ChoiceForSearch(path),

            _ => GitHubAccountChoice.Default
        };
    }

    /// <summary>
    /// The token already in hand for one API path, or null.
    /// <para>
    /// It used to hand a path with no token of its own the first token in the list,
    /// wherever in the list that was. That fallback is deleted: it is how a call for
    /// one owner's repository left carrying another owner's credential and came back
    /// a 404, and it was reachable for every path this lookup could not read as a
    /// repository, which was every organization and user path the Copilot and
    /// billing clients send.
    /// </para>
    /// <para>
    /// Null does not mean "no way to authenticate". A CLI-backed account's token
    /// does not exist until somebody goes and fetches it, which is why the transport
    /// asks <see cref="IGitHubCredentialResolver"/> rather than this, and why the
    /// availability probe asks <see cref="HasAnyCredential"/> rather than calling
    /// this with no path.
    /// </para>
    /// </summary>
    public string? TokenForPath(string? path) => AccountForPath(path).Token;

    private GitHubAccountChoice ChoiceForRepository(string owner, string name)
    {
        var repository = Repositories.FirstOrDefault(r =>
            string.Equals(r.Owner, owner, StringComparison.OrdinalIgnoreCase)
            && string.Equals(r.Name, name, StringComparison.OrdinalIgnoreCase));

        if (repository is null) return GitHubAccountChoice.Default;
        if (repository.Account is { } login) return Bind(login, repository.FullName);

        return string.IsNullOrWhiteSpace(repository.Token)
            ? GitHubAccountChoice.Default
            : GitHubAccountChoice.RepositoryToken(repository.Token, repository.FullName);
    }

    /// <summary>
    /// The binding every configured repository under one owner shares.
    /// <para>
    /// Repositories that disagree fall back to the default rather than picking one,
    /// because there is no honest way to choose: an organization report is about all
    /// of them at once. Falling back is safe — it is what happens today — and the
    /// Accounts panel is where a disagreement would be worth naming.
    /// </para>
    /// </summary>
    private GitHubAccountChoice ChoiceForOwner(string owner)
    {
        var bound = Repositories
            .Where(r => string.Equals(r.Owner, owner, StringComparison.OrdinalIgnoreCase) && r.Account is not null)
            .Select(r => r.Account!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        return bound.Count == 1 ? Bind(bound[0], owner) : GitHubAccountChoice.Default;
    }

    /// <summary>
    /// The identity a search has to go out as, taken from the scope qualifier in
    /// its <c>q=</c> parameter.
    /// <para>
    /// The first scope qualifier wins, and there is normally only one: a query
    /// naming repositories under two owners is a query no single credential is
    /// guaranteed to satisfy, which is why the baseline client splits those into
    /// separate queries rather than relying on a rule here.
    /// </para>
    /// <para>
    /// <c>org:</c> and <c>user:</c> both route through <see cref="ChoiceForOwner"/>
    /// rather than <see cref="ChoiceForLogin"/>. In search they name whose
    /// repositories to look in, not whose account the report is about — the
    /// opposite of what <c>users/{login}</c> in a billing path means.
    /// </para>
    /// </summary>
    private GitHubAccountChoice ChoiceForSearch(string path)
    {
        if (QueryValue(path, "q") is not { } query) return GitHubAccountChoice.Default;

        // GitHub separates qualifiers with a space, which travels through a query
        // string as either a space or a '+'.
        foreach (var qualifier in query.Split(['+', ' '], StringSplitOptions.RemoveEmptyEntries))
        {
            if (Qualifier(qualifier, "repo:") is { } full)
            {
                var parts = full.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                if (parts.Length == 2) return ChoiceForRepository(parts[0], parts[1]);
                continue;
            }

            if (Qualifier(qualifier, "org:") is { } organization) return ChoiceForOwner(organization);
            if (Qualifier(qualifier, "user:") is { } user) return ChoiceForOwner(user);
        }

        return GitHubAccountChoice.Default;
    }

    /// <summary>The value of one qualifier, or null when this is a different
    /// one.</summary>
    private static string? Qualifier(string token, string name) =>
        token.StartsWith(name, StringComparison.OrdinalIgnoreCase) && token.Length > name.Length
            ? token[name.Length..]
            : null;

    /// <summary>One named query-string parameter, decoded. Written here rather than
    /// taken from a URI helper because the paths these clients build are relative
    /// and would have to be made absolute first.</summary>
    private static string? QueryValue(string path, string name)
    {
        var mark = path.IndexOf('?', StringComparison.Ordinal);
        if (mark < 0) return null;

        foreach (var pair in path[(mark + 1)..].Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var equals = pair.IndexOf('=', StringComparison.Ordinal);
            if (equals < 0) continue;
            if (!string.Equals(pair[..equals], name, StringComparison.OrdinalIgnoreCase)) continue;

            // Unescaping leaves '+' alone, which is what keeps the qualifier split
            // above working whether the caller escaped the query or not.
            return Uri.UnescapeDataString(pair[(equals + 1)..]);
        }

        return null;
    }

    private GitHubAccountChoice ChoiceForLogin(string login) =>
        Account(login) is { } account
            ? GitHubAccountChoice.Bound(account, login)
            : GitHubAccountChoice.Default;

    /// <summary>A binding, satisfied by this machine's account row or reported as
    /// the unsatisfied binding it is.</summary>
    private GitHubAccountChoice Bind(string login, string subject) =>
        Account(login) is { } account
            ? GitHubAccountChoice.Bound(account, subject)
            : GitHubAccountChoice.Unsatisfied(login, subject);

    /// <summary>The multi-line text shown in Settings, one repository per line.</summary>
    public string ToText() => string.Join('\n', Repositories.Select(r => r.ToLine()));

    /// <summary>Reads the Settings text back. Unparseable lines are reported
    /// rather than thrown on — a half-typed line is an ordinary thing to have in
    /// a text box, and the lines around it should still take effect.</summary>
    public static (List<GitHubRepositoryRef> Repositories, IReadOnlyList<string> Errors) ParseText(string? text)
    {
        var repositories = new List<GitHubRepositoryRef>();
        var errors = new List<string>();

        foreach (var line in (text ?? string.Empty).Replace("\r\n", "\n").Split('\n'))
        {
            var parsed = GitHubRepositoryRef.TryParse(line, out var error);

            if (parsed is null)
            {
                if (error is not null) errors.Add(error);
                continue;
            }

            if (repositories.Any(r => string.Equals(r.Alias, parsed.Alias, StringComparison.Ordinal)))
            {
                errors.Add($"'{parsed.Alias}' is configured twice — an area can only point at one repository.");
                continue;
            }

            repositories.Add(parsed);
        }

        return (repositories, errors);
    }
}

/// <summary>
/// One repository whose <c>owner/name</c> moved — a rename on GitHub, applied in
/// Settings. <see cref="OldId"/> is the coordinate every entry filed itself
/// against until then, <see cref="NewId"/> the one the registry states from
/// there on, and <see cref="At"/> when it was applied. Both ids are registry
/// ids, compared without regard to case wherever they are matched.
/// </summary>
public sealed record RepositoryRename(string OldId, string NewId, DateTimeOffset At);

/// <summary>
/// One relabel of a configured repository (local ADR 0060 §2):
/// <see cref="OldAlias"/> is the label data was keyed by until then,
/// <see cref="NewAlias"/> the one the registry states from there on,
/// <see cref="RepositoryId"/> the row it belongs to, and <see cref="At"/> when.
/// Every move of one edit shares its <see cref="At"/>, so a device applies them
/// together as one mapping. Both aliases are normalized.
/// </summary>
public sealed record AliasMove(string OldAlias, string NewAlias, string RepositoryId, DateTimeOffset At);

/// <summary>
/// One repository somebody removed: the <see cref="Id"/> it had, and
/// <see cref="At"/> when. Kept until that id is configured again.
/// </summary>
public sealed record RepositoryRemoval(string Id, DateTimeOffset At);

/// <summary>
/// Reads and writes <see cref="GitHubSettings"/> across the two files a
/// repository is configured in, and is the single façade over both.
/// <para>
/// A repository has a shared half and a machine half. Its identity — the
/// <c>owner/name</c> an entry files itself against, the alias somebody types and
/// reads, and the identity hue it wears — is workspace data: it belongs in the
/// backlog folder, which is the thing that gets synced, so the same repository
/// means the same thing on every install. Its clone directory and its token are
/// machine data: a path off another machine's <c>D:</c> reads as corruption
/// rather than as difference, and a token has no business travelling with a
/// synced folder.
/// </para>
/// <para>
/// So <c>{RootDirectory}/config/repos.json</c> holds the identity rows, and the
/// per-user <c>github.json</c> holds an overlay keyed on the id plus the two
/// settings that are about this install rather than about any repository — the
/// API endpoint, and whether the hues are drawn at all. Composing them happens
/// here rather than in a second injectable store, because every one of the
/// thirty-odd consumers asks the same question it always did and none of them
/// should have to learn that the answer now comes from two places.
/// </para>
/// <para>
/// The overlay keys on the id and not on the alias, deliberately. The alias is a
/// mutable label now; keying machine data on it would let a rename orphan a
/// clone directory or, worse, re-point a token at a different repository.
/// </para>
/// <para>
/// Follows the house rule of no save button: callers commit a whole value and it
/// is persisted immediately.
/// </para>
/// <para>
/// The registry and the account identities also travel between paired devices as
/// two stamped documents (local ADR 0021); the replica half of this class is in
/// <c>GitHubSettingsStore.Replica.cs</c>.
/// </para>
/// <para>
/// The two secrets <c>github.json</c> holds — an account's pasted personal access
/// token and a repository's token — are bearer credentials that work from
/// anywhere, so they are not written in the clear (local ADR 0030). Each
/// <c>token</c> value is a DPAPI envelope sealed under the signed-in Windows user,
/// and every other field stays legible. A token an earlier release wrote in
/// plaintext is read as it is and sealed on that first read; one this user cannot open reads as no token, which Settings shows as
/// an empty token field to fill in again. The envelope is the local file's alone:
/// neither shared document carries a token in any form, and sealing one is not an
/// identity change, so it never restamps the accounts.
/// </para>
/// </summary>
public sealed partial class GitHubSettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    /// <summary>The message a shared-file write is refused with while the
    /// registry cannot be read. It names the registry rather than the repository
    /// because that is the honest answer: "that repository is no longer
    /// configured" would be a guess, when the list of what is configured is
    /// exactly the thing that could not be read.</summary>
    private const string RegistryUnreadable =
        "The repository registry couldn't be read, so repositories can't be changed right now.";

    private const string SaveFailed = "Changed, but the choice couldn't be saved for next time.";

    private readonly string _path;
    private readonly Func<string> _rootDirectory;

    /// <summary>The local file's repository rows exactly as they were last read
    /// or written, kept so a write while the registry is unreadable can put back
    /// what it does not have the standing to prune.</summary>
    private List<RepositoryDto> _localRows = [];

    /// <summary>The registry's rename record as last read or written. Store
    /// state rather than a field every mutator restates, because every one of
    /// them builds a fresh <see cref="GitHubSettings"/> and a mutator that forgot
    /// to carry the record would silently drop it.</summary>
    private List<RepositoryRename> _renames = [];

    /// <summary>The registry's alias moves (local ADR 0060), held as store state
    /// for the reason <see cref="_renames"/> is.</summary>
    private List<AliasMove> _aliasMoves = [];

    /// <summary>The registry's removal record, held as store state for the
    /// reason <see cref="_renames"/> is.</summary>
    private List<RepositoryRemoval> _removals = [];

    private RegistryState _registryState;

    private readonly TimeProvider _clock;

    /// <summary>Where the per-user file sits when nothing overrides it. Named so
    /// a host can compose the two-argument form without restating the path, and
    /// so the parameterless constructor and that composition cannot drift
    /// apart.</summary>
    public static string DefaultLocalPath => AppDataPaths.Shared("github.json");

    public GitHubSettingsStore()
        : this(DefaultLocalPath)
    {
    }

    /// <summary>
    /// The one-path form, kept exactly as it was: the local file goes where it is
    /// told and the registry goes in a <c>config</c> folder beside it.
    /// <para>
    /// Preserved rather than replaced because every test and the web harness's
    /// local-development store name one path and mean "a whole isolated
    /// configuration, here", and that is still what they get. A host that wants
    /// the registry to follow the workspace root passes the two-argument form.
    /// </para>
    /// </summary>
    public GitHubSettingsStore(string path)
        : this(path, () => Path.GetDirectoryName(path)!)
    {
    }

    /// <summary>
    /// The composed form: a fixed per-user file, and the workspace root the
    /// shared registry sits under, read per call.
    /// <para>
    /// A <see cref="Func{TResult}"/> rather than the workspace store itself, for
    /// the reason the architecture leaves no alternative:
    /// <c>Backlog.Infrastructure.FileSystem</c> references this project, so
    /// taking <c>WorkspaceSettingsStore</c> here would cycle. It is also the
    /// pattern both hosts already use twice for <c>RootedSqliteTaskRepository</c>
    /// and the roadmap plan — read the root per call, so pointing the app at a
    /// different folder takes effect without restarting it.
    /// </para>
    /// </summary>
    /// <param name="clock">What stamps a rename record; the system clock when
    /// nothing else is given, a fixed one in a test that reads the stamp
    /// back.</param>
    public GitHubSettingsStore(string localPath, Func<string> rootDirectory, TimeProvider? clock = null)
    {
        ArgumentNullException.ThrowIfNull(localPath);
        ArgumentNullException.ThrowIfNull(rootDirectory);

        _path = localPath;
        _rootDirectory = rootDirectory;
        _clock = clock ?? TimeProvider.System;
        Directory.CreateDirectory(Path.GetDirectoryName(localPath)!);
        Current = Load();
    }

    /// <summary>Raised after the configuration changes, so open views and any
    /// cached connection can react.</summary>
    public event Action? Changed;

    /// <summary>
    /// Raised after a local edit relabelled one or more repositories and was saved —
    /// a rename, a merge, the list, or <see cref="RelabelRenamedRepositories"/> — with
    /// exactly the moves that edit recorded, all sharing one
    /// <see cref="AliasMove.At"/> (local ADR 0060 §3).
    /// <para>
    /// The device that made the edit is the one that re-keys the replicated
    /// alias-keyed stores, so this is never raised for a registry taken from another
    /// device, nor by <see cref="Reload"/>: those reach a listener as
    /// <see cref="Changed"/> and carry their moves in <see cref="GitHubSettings.AliasMoves"/>.
    /// Not raised either when the save failed: a re-key keyed to an alias the next
    /// start may not know would orphan the data it moved.
    /// </para>
    /// </summary>
    public event Action<IReadOnlyList<AliasMove>>? AliasesMoved;

    public GitHubSettings Current { get; private set; }

    /// <summary>Where the per-user file lives, shown in Settings so it can be
    /// found (and so it is obvious the token is not in the backlog
    /// folder).</summary>
    public string SettingsPath => _path;

    /// <summary>Where the shared registry lives. Shown in Settings when
    /// <see cref="RegistryError"/> says it could not be read, because a file
    /// somebody has to go and look at is worth naming; the ordinary case does not
    /// need the path and does not show it.</summary>
    public string RegistryPath => Path.Combine(_rootDirectory(), RegistryFolderName, RegistryFileName);

    /// <summary>The registry's file name inside <see cref="RegistryFolderName"/>, named so an
    /// agent checkpoint copies the same file. Persisted, so never to be renamed.</summary>
    public const string RegistryFileName = "repos.json";

    /// <summary>The folder under the workspace root the registry lives in,
    /// named so the workspace store can carry it along when the root moves.</summary>
    public const string RegistryFolderName = "config";

    /// <summary>Why the shared registry could not be read, or null when it was
    /// read or is simply not there yet. A workspace whose registry is corrupt
    /// still opens; this is what lets Settings say so, instead of showing an
    /// empty repository list as though somebody had cleared it.</summary>
    public string? RegistryError { get; private set; }

    /// <summary>
    /// Re-reads both files against whatever root the provider now answers with,
    /// and announces the change like any other.
    /// <para>
    /// Wired to the workspace's <c>RootChanged</c> by both hosts. Moving the
    /// backlog folder moves the registry with it, exactly as it moves the task
    /// database and the roadmap plan, so the repositories on screen have to
    /// become the new workspace's repositories rather than stay the old one's.
    /// </para>
    /// </summary>
    public void Reload()
    {
        Current = Load();
        Changed?.Invoke();
    }

    /// <summary>
    /// Replaces the configured repositories. Returns an <see cref="Error"/> when it
    /// was refused or persisting failed; a write that failed still updates the in-memory value
    /// so the session works, while an unreadable registry refuses the change
    /// before it reaches memory at all. <see cref="AddRepository"/> is the form
    /// that keeps nothing it could not save.
    /// <para>
    /// Rows are continued by id and by id alone. A line that kept a configured
    /// alias and changed its <c>owner/name</c> is a new repository beside a
    /// removed one, not a rename — the text box cannot tell a rename from a
    /// replacement, and guessing from the alias went wrong for every line
    /// written without one, whose alias <em>is</em> its name. Renaming is
    /// <see cref="RenameRepository"/>, which is asked for by name.
    /// </para>
    /// </summary>
    /// <param name="rememberRemovals">Whether a repository the new list drops is
    /// remembered as removed. True for a person editing the list; false for a
    /// host that seeds a fixed list at start-up, whose reset is not somebody
    /// removing whatever was there before.</param>
    public Result SetRepositories(IEnumerable<GitHubRepositoryRef> repositories, bool rememberRemovals = true)
    {
        if (_registryState is RegistryState.Unreadable) return RegistryUnreadableError;

        var next = NormalizeRepositories([.. repositories.Select(PreserveExistingRepositorySettings)]);
        if (LastActiveRepositoryStays.Enforce(next) is Failure { Error: var lastActive }) return lastActive;

        // A line dropped from the list is a removal, remembered like one from
        // the card; a line kept or added again is spent by Save.
        if (rememberRemovals) RememberRemoved(Current.Repositories.Where(r => !next.Any(n => IsSame(n, r))));

        // A row continued by id under another alias is a relabel (local ADR 0060
        // §4), recorded as a move. Every move of the one edit shares its time, so
        // a swap is applied as one mapping rather than as two moves in a row.
        var at = _clock.GetUtcNow();
        List<AliasMove> moves =
        [
            .. next
                .Select(n => (Next: n, Was: Current.Repositories.FirstOrDefault(r => IsSame(r, n))))
                .Where(pair => pair.Was is not null && !string.Equals(pair.Was.Alias, pair.Next.Alias, StringComparison.Ordinal))
                .Select(pair => new AliasMove(pair.Was!.Alias, pair.Next.Alias, pair.Next.FullName, at))
        ];

        return SaveMoving(WithRepositories(next), moves);
    }

    /// <summary>
    /// Adds one repository to the configured list, keeping it only if it was
    /// saved. Returns the store's <see cref="Error"/> when it was not, exactly as
    /// <see cref="SetRepositories"/> would.
    /// <para>
    /// The difference from <see cref="SetRepositories"/> is what a failed save
    /// leaves behind. That method keeps the change in memory so the person
    /// editing the list can carry on this session; this one puts the store back
    /// as it was, in memory and, as far as it can, on disk. It exists for a
    /// caller that files other data against the answer (a plan import
    /// registering a repository its entries will name), for which a row that is
    /// gone after a restart is worse than no row: a later lookup would find it
    /// and report it as configured.
    /// </para>
    /// </summary>
    public Result AddRepository(GitHubRepositoryRef repository)
    {
        ArgumentNullException.ThrowIfNull(repository);
        if (_registryState is RegistryState.Unreadable) return RegistryUnreadableError;

        var (current, renames, aliasMoves, removals, localRows) = (Current, _renames, _aliasMoves, _removals, _localRows);

        var error = SetRepositories([.. Current.Repositories, repository]);
        if (error is Ok) return error;

        // Every field Save touches is reassigned rather than mutated, so the
        // references taken above are the state as it was.
        (Current, _renames, _aliasMoves, _removals, _localRows) = (current, renames, aliasMoves, removals, localRows);

        // Best effort: whichever of the two writes did land is put back, so the
        // files do not hold a repository this call reported as not added. A
        // write that fails again leaves nothing worse than the failure already
        // being reported.
        WriteRegistry(current);
        WriteLocal(current);

        Changed?.Invoke();
        return error;
    }

    /// <summary>
    /// Makes sure one repository is configured, leaving every other row alone.
    /// Returns the store's <see cref="Error"/> when a write was refused or failed,
    /// exactly as the method it went through would.
    /// <para>
    /// For a host that seeds a repository at start-up — the web harness seeding its
    /// own checkout. That seed used to be <see cref="SetRepositories"/> with a list
    /// of one, which replaced every row of the shared registry: every other
    /// repository and its account binding went, the registry was restamped, and
    /// the loss travelled to every paired device (local ADR 0021). Upserting is the
    /// only shape that cannot do that, because the other rows are never in the
    /// write's hands.
    /// </para>
    /// <para>
    /// A row with the same id is somebody's configuration, so it keeps its alias,
    /// hue, account, knowledge source and folder choices; only the clone directory
    /// follows the seed, since which checkout this host runs from is the one thing
    /// the seed knows better. And only when it actually moved: a start that finds
    /// the row as it left it writes nothing and announces nothing. The clone
    /// directory is machine data, so even a move is no new version of the
    /// registry.
    /// </para>
    /// <para>
    /// A row that is absent is added through <see cref="AddRepository"/>. When
    /// another repository already answers to the alias asked for, that row keeps
    /// it and this one takes a free alias by <see cref="GitHubSettings.UniqueAlias"/>,
    /// so a caller that needs the alias afterwards reads it off the row, by id.
    /// A repository somebody removed is added again too, and deliberately: the
    /// host needs the row, which is what the seed this replaced did as well.
    /// </para>
    /// </summary>
    public Result EnsureRepository(GitHubRepositoryRef repository)
    {
        ArgumentNullException.ThrowIfNull(repository);

        if (Find(repository.FullName) is not { } existing)
        {
            return AddRepository(repository with { Alias = Current.UniqueAlias(repository.Alias, repository) });
        }

        var cloneDirectory = CleanPath(repository.CloneDirectory);
        if (cloneDirectory is null || string.Equals(cloneDirectory, existing.CloneDirectory, StringComparison.OrdinalIgnoreCase)) return Result.Success();

        return SetCloneDirectory(existing.FullName, cloneDirectory);
    }

    /// <summary>Why a rename was refused: the messages of the errors
    /// <see cref="RenameRepository"/> returns, sentences for the settings screen,
    /// which is the only caller.</summary>
    public const string RenameUnchanged = "That is already the repository's name.";
    public const string RenameNotACoordinate = "Write the new name as owner/repo.";

    /// <summary>
    /// Moves a configured repository to a new <c>owner/name</c>, keeping
    /// everything decided about it, and remembers the move.
    /// <para>
    /// The store settles its own half here: the row keeps its machine data and
    /// its identity choices under the new id, the old id is written to neither
    /// file as a row, and the registry records the move so that the old id keeps
    /// resolving — here and on every install that shares the registry. What the
    /// store cannot settle is the entries that filed themselves against the old
    /// id, which live in other modules' stores; <paramref name="rename"/> is what
    /// lets the caller carry those across straight away rather than leaving them
    /// to the next start's reconcile pass.
    /// </para>
    /// <para>
    /// Refused, with an <see cref="Error"/> whose message is the sentence to show,
    /// when the new name is not a coordinate or is the name the repository already has.
    /// </para>
    /// <para>
    /// A new name another configured repository already has merges the two:
    /// the renamed row goes, the other is kept exactly as it is configured, and
    /// the record points the old id at it. That is how a placeholder a plan
    /// import registered is folded into the real repository it meant. The other
    /// row's settings win, because it is the one somebody configured on purpose.
    /// </para>
    /// </summary>
    public Result RenameRepository(string alias, string newFullName, out RepositoryRename? rename)
    {
        rename = null;
        if (_registryState is RegistryState.Unreadable) return RegistryUnreadableError;
        if (Find(alias) is not { } target) return NotConfiguredError;

        // The one grammar the Settings text box reads, so a browser URL or a
        // `.git` suffix pasted here is accepted the way a line would be. The
        // alias it derives is not taken as it is: RelabelledAlias decides.
        var parsed = GitHubRepositoryRef.TryParse(newFullName, out _);
        if (parsed is null) return RenameNotACoordinateError;
        if (string.Equals(parsed.FullName, target.FullName, StringComparison.OrdinalIgnoreCase)) return RenameUnchangedError;

        var into = Current.Repositories.FirstOrDefault(r => !IsSame(r, target) && IsSame(r, parsed));
        if (into is not null && LastActiveRepositoryStays.Enforce([.. Current.Repositories.Where(r => !IsSame(r, target))]) is Failure { Error: var lastActive })
        {
            return lastActive;
        }

        // Recorded under the id the registry will state, so a merge names the
        // kept row's own spelling rather than however the new name was typed.
        var moved = new RepositoryRename(target.FullName, into?.FullName ?? parsed.FullName, _clock.GetUtcNow());
        _renames = [.. _renames, moved];

        // A merge always moves the renamed alias onto the kept one, custom or not,
        // because the renamed row goes; a plain rename relabels only an alias that
        // is still the old name (local ADR 0060 §1).
        var newAlias = into?.Alias ?? RelabelledAlias(target, parsed);
        List<AliasMove> moves = string.Equals(newAlias, target.Alias, StringComparison.Ordinal)
            ? []
            : [new AliasMove(target.Alias, newAlias, moved.NewId, moved.At)];

        var error = SaveMoving(WithRepositories(into is not null
            ? [.. Current.Repositories.Where(r => !IsSame(r, target))]
            :
            [
                .. Current.Repositories.Select(r => IsSame(r, target)
                    ? Renamed(r, newAlias, parsed)
                    : r)
            ]), moves);

        rename = moved;
        return error;
    }

    /// <summary>
    /// The alias a repository answers to once it is called <paramref name="renamed"/>:
    /// the new name's own alias when its alias was still its old name, and its alias
    /// as it is otherwise (local ADR 0060 §1).
    /// <para>
    /// A change of owner alone, or of case alone, normalizes to the alias it already
    /// has, so it keeps it — and is decided before <see cref="GitHubSettings.UniqueAlias"/>
    /// is asked, which would read the row's own current alias as another
    /// repository's, since the row still carries its old id. Another repository
    /// holding the new name sends this one to the <c>owner-name</c> form.
    /// </para>
    /// </summary>
    private string RelabelledAlias(GitHubRepositoryRef repository, GitHubRepositoryRef renamed)
    {
        if (!RenameRelabelsOnlyAnOldNameAlias.Check(repository)) return repository.Alias;

        var derived = GitHubRepositoryRef.NormalizeAlias(renamed.Name);
        if (string.Equals(derived, repository.Alias, StringComparison.Ordinal)) return repository.Alias;

        return Current.UniqueAlias(derived, renamed);
    }

    /// <summary>
    /// Relabels, once, every repository a rename made before renames relabelled
    /// (local ADR 0060 §5), and returns the moves it recorded — empty when there was
    /// nothing to do, the registry cannot be read, or the relabel could not be saved.
    /// <para>
    /// A row qualifies when a Rename Record leads to it, its alias is still the
    /// normalized old name of that record, and no alias move names that alias. It
    /// takes its own name as its alias, by <see cref="GitHubSettings.UniqueAlias"/>,
    /// as a rename would now. The move it records is the last condition's answer,
    /// so a second run finds nothing — and so does a person who relabelled back
    /// afterwards. Every move shares one time, is saved, and is announced through
    /// <see cref="AliasesMoved"/> like any relabel this device made.
    /// </para>
    /// <para>
    /// Only a record from before the decision counts. A rename or merge made since
    /// writes its own alias move for the repository at the record's time whenever
    /// the alias changed, so a record with a move for its new id at or after its
    /// time has been followed already — which is what keeps a merge's kept row,
    /// whose custom alias can equal the merged row's old name, from being relabelled.
    /// A merge made <em>before</em> the decision left nothing to tell it from a plain
    /// rename, so its kept row is relabelled when its alias is that old name; a
    /// relabel back is final.
    /// </para>
    /// </summary>
    public IReadOnlyList<AliasMove> RelabelRenamedRepositories()
    {
        if (_registryState is RegistryState.Unreadable) return [];

        var at = _clock.GetUtcNow();
        var rows = Current.Repositories.ToList();
        var moves = new List<AliasMove>();

        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            if (!WasRenamedFromItsAlias(row)) continue;
            if (_aliasMoves.Any(m => string.Equals(m.OldAlias, row.Alias, StringComparison.Ordinal))) continue;

            var relabelled = new GitHubSettings { Repositories = rows }
                .UniqueAlias(GitHubRepositoryRef.NormalizeAlias(row.Name), row);
            if (string.Equals(relabelled, row.Alias, StringComparison.Ordinal)) continue;

            rows[i] = row with { Alias = relabelled };
            moves.Add(new AliasMove(row.Alias, relabelled, row.FullName, at));
        }

        if (moves.Count == 0) return [];

        // The moves stay in memory either way, as any failed save's change does;
        // the caller is told of none, so nothing re-keys to an alias the next start
        // will not know.
        return SaveMoving(WithRepositories(rows), moves) is Ok ? moves : [];
    }

    /// <summary>Whether a Rename Record from before local ADR 0060 leads to this row
    /// from a name its alias still is.</summary>
    private bool WasRenamedFromItsAlias(GitHubRepositoryRef row) =>
        _renames.Any(rename =>
            string.Equals(Current.RenamedTo(rename.OldId), row.FullName, StringComparison.OrdinalIgnoreCase)
            && rename.OldId.Split('/') is [_, var oldName]
            && string.Equals(GitHubRepositoryRef.NormalizeAlias(oldName), row.Alias, StringComparison.Ordinal)
            && !_aliasMoves.Any(move =>
                string.Equals(move.RepositoryId, rename.NewId, StringComparison.OrdinalIgnoreCase)
                && move.At >= rename.At));

    /// <summary>
    /// The row a plain rename leaves: the repository under its new coordinate and alias,
    /// with every setting it had. A row under a new id starts active, and
    /// <see cref="RenameKeepsArchived"/> is what gives it back the flag it had.
    /// </summary>
    private static GitHubRepositoryRef Renamed(GitHubRepositoryRef row, string alias, GitHubRepositoryRef coordinate)
    {
        var renamed = row with { Alias = alias, Owner = coordinate.Owner, Name = coordinate.Name, Archived = false };
        return RenameKeepsArchived.Apply(renamed, row.Archived, static (kept, archived) =>
            kept with { Archived = archived });
    }

    /// <summary>The current settings with these repositories in place of the
    /// configured ones — the value every repository-list edit saves.</summary>
    private GitHubSettings WithRepositories(List<GitHubRepositoryRef> repositories) => new()
    {
        Repositories = repositories,
        ApiEndpoint = Current.ApiEndpoint,
        ShowRepositoryColours = Current.ShowRepositoryColours,
        Accounts = [.. Current.Accounts]
    };

    public Result SetRepositoryToken(string alias, string? token)
    {
        if (Find(alias) is not { } target) return NotConfiguredError;

        return Save(new GitHubSettings
        {
            Repositories = [.. Current.Repositories.Select(r => IsSame(r, target) ? r with { Token = CleanToken(token) } : r)],
            ApiEndpoint = Current.ApiEndpoint,
            ShowRepositoryColours = Current.ShowRepositoryColours,
            Accounts = [.. Current.Accounts]
        });
    }

    public Result SetApiEndpoint(string? apiEndpoint) =>
        Save(new GitHubSettings
        {
            Repositories = [.. Current.Repositories],
            ApiEndpoint = CleanEndpoint(apiEndpoint) ?? GitHubSettings.DefaultApiEndpoint,
            ShowRepositoryColours = Current.ShowRepositoryColours,
            Accounts = [.. Current.Accounts]
        });

    public Result RemoveRepository(string alias)
    {
        if (_registryState is RegistryState.Unreadable) return RegistryUnreadableError;
        if (Find(alias) is not { } target) return NotConfiguredError;
        if (LastActiveRepositoryStays.Enforce([.. Current.Repositories.Where(r => !IsSame(r, target))]) is Failure { Error: var lastActive }) return lastActive;

        RememberRemoved([target]);

        // The overlay row goes with it, which the reduced write does by itself: it
        // emits a row per repository that is still configured, so an id that is
        // gone is simply not written. That matters most for the token — a secret
        // left behind after "remove" is a secret nobody knows is there.
        return Save(new GitHubSettings
        {
            Repositories = [.. Current.Repositories.Where(r => !IsSame(r, target))],
            ApiEndpoint = Current.ApiEndpoint,
            ShowRepositoryColours = Current.ShowRepositoryColours,
            Accounts = [.. Current.Accounts]
        });
    }

    public Result SetCloneDirectory(string alias, string? cloneDirectory)
    {
        if (Find(alias) is not { } target) return NotConfiguredError;

        return Save(new GitHubSettings
        {
            Repositories =
            [
                .. Current.Repositories.Select(r => IsSame(r, target)
                    ? r with { CloneDirectory = CleanPath(cloneDirectory) }
                    : r)
            ],
            ApiEndpoint = Current.ApiEndpoint,
            ShowRepositoryColours = Current.ShowRepositoryColours,
            Accounts = [.. Current.Accounts]
        });
    }

    /// <summary>
    /// Records which identity hue a repository wears, or clears the choice so the hue
    /// falls back to the repository's position. Follows the house rule of no save
    /// button: the choice is persisted as it is made.
    /// <para>
    /// A shared write, because the hue is part of what a repository <em>is</em>:
    /// <c>RepositoryColours.Resolve</c> takes an unchosen hue from list position,
    /// so the answer already depends on the shared ordered list, and a hue that
    /// differed per install would be exactly the several-answers-to-one-question
    /// that <c>.devbook/design/color-scheme.md#band-identity-tokens</c> forbids.
    /// </para>
    /// </summary>
    public Result SetRepositoryColour(string alias, int? colour)
    {
        if (_registryState is RegistryState.Unreadable) return RegistryUnreadableError;
        if (Find(alias) is not { } target) return NotConfiguredError;

        if (colour is not null && !RepositoryColours.IsSanctioned(colour))
        {
            return Error.Validation(ColourNotSanctionedCode, $"{colour} is not one of the {RepositoryColours.Available} colours.");
        }

        return Save(new GitHubSettings
        {
            Repositories = [.. Current.Repositories.Select(r => IsSame(r, target) ? r with { Colour = colour } : r)],
            ApiEndpoint = Current.ApiEndpoint,
            ShowRepositoryColours = Current.ShowRepositoryColours,
            Accounts = [.. Current.Accounts]
        });
    }

    /// <summary>
    /// Shows or hides the repository identity hues across the whole app. Follows the
    /// house rule of no save button: the choice is persisted as it is made, and the
    /// in-memory value changes either way so a workspace whose settings file could not
    /// be written still does what was asked of it for the rest of the session.
    /// <para>
    /// Local, unlike the hue itself. It is not a property of any repository — the
    /// shared schema is a list of repositories — so it sits beside the API
    /// endpoint. The asymmetry is worth saying out loud: the hue a repository
    /// wears is its identity and is shared; the decision to draw hues at all is
    /// this install's own.
    /// </para>
    /// </summary>
    public Result SetShowRepositoryColours(bool show) =>
        Save(new GitHubSettings
        {
            Repositories = [.. Current.Repositories],
            ApiEndpoint = Current.ApiEndpoint,
            ShowRepositoryColours = show,
            Accounts = [.. Current.Accounts]
        });

    /// <summary>
    /// Chooses where a repository's knowledge is read from: one of its branches,
    /// or the local clone.
    /// <para>
    /// One call for both halves because it is one choice to the person making it,
    /// even though the two halves live in different files — the branch is shared,
    /// the decision to read the clone instead is this machine's. Writing them
    /// together keeps a partial answer off disk.
    /// </para>
    /// <para>
    /// The branch is remembered when the clone is selected, rather than cleared.
    /// Switching to the clone for an afternoon's editing and back should not cost
    /// somebody the branch they had picked.
    /// </para>
    /// </summary>
    /// <param name="branch">The branch to read, or null for the repository's own
    /// default branch. Ignored when it is blank and a branch is already
    /// remembered.</param>
    /// <param name="useLocalFolder">True to read the clone instead. A repository
    /// with no clone directory still resolves to the branch — see
    /// <see cref="GitHubRepositoryRef.DevbookSource"/> — so this is a stated
    /// preference, not a promise.</param>
    public Result SetDevbookSource(string alias, string? branch, bool useLocalFolder)
    {
        if (Find(alias) is not { } target) return NotConfiguredError;

        return Save(new GitHubSettings
        {
            Repositories =
            [
                .. Current.Repositories.Select(r => IsSame(r, target)
                    ? r with
                    {
                        DevbookBranch = CleanBranch(branch) ?? r.DevbookBranch,
                        UseLocalDevbookFolder = useLocalFolder
                    }
                    : r)
            ],
            ApiEndpoint = Current.ApiEndpoint,
            ShowRepositoryColours = Current.ShowRepositoryColours,
            Accounts = [.. Current.Accounts]
        });
    }

    /// <summary>
    /// Points one of a repository's devbook folders somewhere else, or turns it
    /// off.
    /// <para>
    /// Local, and the whole list stays local rather than being split down the
    /// middle. <c>DevbookFolderSetting</c> is Devbook's published language
    /// and the shared registry has to stay a Repositories artifact; and
    /// splitting one row across two files would make this a two-file write whose
    /// partial failure leaves an inconsistent row.
    /// </para>
    /// <para>
    /// This used to rest on a third argument — that a shared <c>enabled</c> would
    /// have no shared consequence, because every repository knowledge resolution
    /// was gated on the clone directory. That is no longer true: knowledge now
    /// resolves against a branch snapshot on a machine with no clone at all, so
    /// these settings do have a consequence where nothing was cloned. The two
    /// reasons above still hold and are why the list stays here; the third is
    /// recorded as withdrawn rather than deleted, so nobody re-derives it.
    /// </para>
    /// </summary>
    public Result SetDevbookFolder(string alias, string key, bool enabled, string? path)
    {
        if (Find(alias) is not { } target) return NotConfiguredError;

        return Save(new GitHubSettings
        {
            Repositories =
            [
                .. Current.Repositories.Select(r => IsSame(r, target)
                    ? r with
                    {
                        DevbookFolders =
                        [
                            .. DevbookFolderSetting.Normalize(r.DevbookFolders)
                                .Select(folder => string.Equals(folder.Key, key, StringComparison.OrdinalIgnoreCase)
                                    ? folder with { Enabled = enabled, Path = CleanPath(path) }
                                    : folder)
                        ]
                    }
                    : r)
            ],
            ApiEndpoint = Current.ApiEndpoint,
            ShowRepositoryColours = Current.ShowRepositoryColours,
            Accounts = [.. Current.Accounts]
        });
    }

    /// <summary>
    /// Replaces the accounts this machine can speak as.
    /// <para>
    /// Local only, so it is not refused while the shared registry is unreadable:
    /// which logins this machine holds a credential for is not a statement about
    /// which repositories exist, and an install whose workspace file is corrupt
    /// should still be able to say who it is.
    /// </para>
    /// </summary>
    public Result SetAccounts(IEnumerable<GitHubAccount> accounts) =>
        Save(new GitHubSettings
        {
            Repositories = [.. Current.Repositories],
            ApiEndpoint = Current.ApiEndpoint,
            ShowRepositoryColours = Current.ShowRepositoryColours,
            Accounts = [.. accounts]
        });

    /// <summary>
    /// Records how this machine satisfies one account: through the <c>gh</c> CLI,
    /// or with a pasted personal access token.
    /// <para>
    /// A CLI-backed account is stored with no token at all, whatever was passed.
    /// <c>gho_</c> tokens are OAuth tokens <c>gh</c> rotates, so one written into
    /// the settings file would be a stale secret in a file — and the invariant is
    /// enforced here, at the one door every account write comes through, rather
    /// than trusted to each caller.
    /// </para>
    /// </summary>
    public Result SetAccountCredential(string login, GitHubCredentialKind credential, string? token)
    {
        if (Current.Account(login) is not { } target) return NotAnAccountError(login);

        return Save(new GitHubSettings
        {
            Repositories = [.. Current.Repositories],
            ApiEndpoint = Current.ApiEndpoint,
            ShowRepositoryColours = Current.ShowRepositoryColours,
            Accounts =
            [
                .. Current.Accounts.Select(a => GitHubAccount.IsSameLogin(a.Login, target.Login)
                    ? a with { Credential = credential, Token = token }
                    : a)
            ]
        });
    }

    /// <summary>
    /// Records the API endpoint one account's calls leave for, or clears it so the
    /// account follows the install-wide one.
    /// <para>
    /// Per account because that is where a host lives: a login on a GitHub
    /// Enterprise Server is a login on a different API, and the usage and billing
    /// reports for it have to be read there. Null is the ordinary case and means
    /// "wherever the install goes".
    /// </para>
    /// </summary>
    public Result SetAccountApiEndpoint(string login, string? apiEndpoint)
    {
        if (Current.Account(login) is not { } target) return NotAnAccountError(login);

        return Save(new GitHubSettings
        {
            Repositories = [.. Current.Repositories],
            ApiEndpoint = Current.ApiEndpoint,
            ShowRepositoryColours = Current.ShowRepositoryColours,
            Accounts =
            [
                .. Current.Accounts.Select(a => GitHubAccount.IsSameLogin(a.Login, target.Login)
                    ? a with { ApiEndpoint = CleanEndpoint(apiEndpoint) }
                    : a)
            ]
        });
    }

    /// <summary>
    /// Forgets one account on this machine.
    /// <para>
    /// The repositories bound to it are deliberately left alone. The binding is
    /// workspace data and this is a machine act; rewriting the shared registry
    /// because somebody removed a local credential would let one install erase the
    /// other's configuration. What it leaves behind is an unsatisfied binding,
    /// which is a real state with a name — "this workspace expects that login and
    /// this machine has no credential for it" — and is reported rather than guessed
    /// around.
    /// </para>
    /// </summary>
    public Result RemoveAccount(string login)
    {
        if (Current.Account(login) is not { } target) return NotAnAccountError(login);

        return Save(new GitHubSettings
        {
            Repositories = [.. Current.Repositories],
            ApiEndpoint = Current.ApiEndpoint,
            ShowRepositoryColours = Current.ShowRepositoryColours,
            Accounts = [.. Current.Accounts.Where(a => !GitHubAccount.IsSameLogin(a.Login, target.Login))]
        });
    }

    /// <summary>
    /// Records which account a repository is worked as, or clears the binding so it
    /// falls back to whatever this machine's default is.
    /// <para>
    /// A shared write, and it mirrors <see cref="SetRepositoryColour"/> exactly,
    /// because the binding is the same kind of fact: part of what a repository
    /// <em>is</em> in this workspace rather than something about this machine. It is
    /// refused while the registry is unreadable for the same reason every other
    /// shared write is.
    /// </para>
    /// </summary>
    public Result SetRepositoryAccount(string alias, string? login)
    {
        if (_registryState is RegistryState.Unreadable) return RegistryUnreadableError;
        if (Find(alias) is not { } target) return NotConfiguredError;

        var requested = GitHubAccount.NormalizeLogin(login);
        string? bound = null;

        if (requested is not null)
        {
            if (Current.Account(requested) is not { } account) return NotAnAccountError(requested);

            // Stored with the account's own spelling rather than whatever was typed,
            // so the shared registry states the login the way its owner writes it.
            bound = account.Login;
        }

        return Save(new GitHubSettings
        {
            Repositories = [.. Current.Repositories.Select(r => IsSame(r, target) ? r with { Account = bound } : r)],
            ApiEndpoint = Current.ApiEndpoint,
            ShowRepositoryColours = Current.ShowRepositoryColours,
            Accounts = [.. Current.Accounts]
        });
    }

    /// <summary>
    /// Narrows a repository's pull requests list to the ones carrying any of
    /// <paramref name="labels"/>, or clears the filter with none. Follows the house
    /// rule of no save button: the choice is persisted as it is made.
    /// <para>
    /// A shared write, like <see cref="SetRepositoryColour"/>: the filter is in the
    /// registry row and travels with it, so it is refused while the registry is
    /// unreadable. Labels are trimmed, blanks dropped, and a second spelling of a
    /// label already given — GitHub compares label names without regard to case — is
    /// dropped too, the first spelling kept.
    /// </para>
    /// </summary>
    /// <param name="alias">The repository's alias or its <c>owner/name</c>.</param>
    public Result SetPullRequestLabels(string alias, IEnumerable<string>? labels)
    {
        if (_registryState is RegistryState.Unreadable) return RegistryUnreadableError;
        if (Find(alias) is not { } target) return NotConfiguredError;

        var cleaned = CleanLabels(labels);

        return Save(new GitHubSettings
        {
            Repositories = [.. Current.Repositories.Select(r => IsSame(r, target) ? r with { PullRequestLabels = cleaned } : r)],
            ApiEndpoint = Current.ApiEndpoint,
            ShowRepositoryColours = Current.ShowRepositoryColours,
            Accounts = [.. Current.Accounts]
        });
    }

    /// <summary>
    /// Sets where a repository's published evidence is read from: the ref, and the
    /// folder inside it. Follows the house rule of no save button.
    /// <para>
    /// A shared write, like <see cref="SetPullRequestLabels"/>: the source is in the
    /// registry row and travels with it. A null ref goes back to devbook's default; an
    /// empty one turns the evidence source off. <see cref="EvidenceSourceSetting"/>
    /// says what is refused, and a refused value saves nothing.
    /// </para>
    /// </summary>
    /// <param name="alias">The repository's alias or its <c>owner/name</c>.</param>
    public Result SetEvidenceSource(string alias, string? evidenceRef, string? prefix)
    {
        if (_registryState is RegistryState.Unreadable) return RegistryUnreadableError;
        if (Find(alias) is not { } target) return NotConfiguredError;
        if (!EvidenceSourceSetting.TryCleanRef(evidenceRef, out var cleanedRef, out var refusal)) return Error.Validation(EvidenceSourceRefusedCode, refusal!);
        if (!EvidenceSourceSetting.TryCleanPrefix(prefix, out var cleanedPrefix, out refusal)) return Error.Validation(EvidenceSourceRefusedCode, refusal!);

        return Save(new GitHubSettings
        {
            Repositories =
            [
                .. Current.Repositories.Select(r => IsSame(r, target)
                    ? r with { EvidenceRef = cleanedRef, EvidencePrefix = cleanedPrefix }
                    : r)
            ],
            ApiEndpoint = Current.ApiEndpoint,
            ShowRepositoryColours = Current.ShowRepositoryColours,
            Accounts = [.. Current.Accounts]
        });
    }

    /// <summary>
    /// Adds a review folder to a repository (local ADR 0077 §1), spelled as
    /// <see cref="ReviewFolderPath"/> saves it, or says why it is refused and saves
    /// nothing. Follows the house rule of no save button.
    /// <para>
    /// A shared write, like <see cref="SetPullRequestLabels"/>: the list is in the
    /// registry row and travels with it, so it is refused while the registry is
    /// unreadable.
    /// </para>
    /// </summary>
    /// <param name="alias">The repository's alias or its <c>owner/name</c>.</param>
    /// <param name="path">The folder as the person typed it.</param>
    public Result AddReviewFolder(string alias, string? path)
    {
        if (_registryState is RegistryState.Unreadable) return RegistryUnreadableError;
        if (Find(alias) is not { } target) return NotConfiguredError;

        if (!ReviewFolderPath.TryNormalize(path, target.ReviewFolders, out var folder, out var refusal)) return Error.Validation(ReviewFolderRefusedCode, refusal!);

        return SetReviewFolders(target, [.. target.ReviewFolders, folder]);
    }

    /// <summary>Removes a review folder from a repository, matched without regard to
    /// case or a trailing slash. A folder the repository does not list is no
    /// change.</summary>
    /// <param name="alias">The repository's alias or its <c>owner/name</c>.</param>
    /// <param name="path">The folder to remove.</param>
    public Result RemoveReviewFolder(string alias, string? path)
    {
        if (_registryState is RegistryState.Unreadable) return RegistryUnreadableError;
        if (Find(alias) is not { } target) return NotConfiguredError;

        var kept = target.ReviewFolders.Where(folder => !ReviewFolderPath.Same(folder, path)).ToList();

        return kept.Count == target.ReviewFolders.Count ? Result.Success() : SetReviewFolders(target, kept);
    }

    private Result SetReviewFolders(GitHubRepositoryRef target, List<string> folders) =>
        Save(new GitHubSettings
        {
            Repositories = [.. Current.Repositories.Select(r => IsSame(r, target) ? r with { ReviewFolders = folders } : r)],
            ApiEndpoint = Current.ApiEndpoint,
            ShowRepositoryColours = Current.ShowRepositoryColours,
            Accounts = [.. Current.Accounts]
        });

    /// <summary>
    /// Review folders as they are stored: each spelled as
    /// <see cref="ReviewFolderPath"/> saves it, in the order given, with every folder
    /// the rules refuse dropped — a duplicate after its first spelling among them.
    /// <para>
    /// A row replicated from another device or edited by hand may state a folder this
    /// build refuses; dropping it on read keeps a tab from reading outside the
    /// repository or inside its devbook.
    /// </para>
    /// </summary>
    private static List<string> CleanReviewFolders(IEnumerable<string?>? folders)
    {
        var cleaned = new List<string>();

        foreach (var folder in folders ?? [])
        {
            if (ReviewFolderPath.TryNormalize(folder, cleaned, out var path, out _)) cleaned.Add(path);
        }

        return cleaned;
    }

    /// <summary>
    /// Archives a repository, or brings an archived one back (local ADR 0029). Follows
    /// the house rule of no save button: the choice is persisted as it is made.
    /// <para>
    /// Changes the flag and nothing else, so Unarchive restores everything only
    /// because Archive never touched it. A shared write, like
    /// <see cref="SetPullRequestLabels"/>: the flag is in the registry row, so it is
    /// refused while the registry is unreadable. Archiving the last active repository
    /// is refused too, because the default repository and every single-repository
    /// setup need one to fall back to.
    /// </para>
    /// </summary>
    /// <param name="alias">The repository's alias or its <c>owner/name</c>.</param>
    public Result SetRepositoryArchived(string alias, bool archived)
    {
        if (_registryState is RegistryState.Unreadable) return RegistryUnreadableError;
        if (Find(alias) is not { } target) return NotConfiguredError;

        if (archived && !target.Archived
            && LastActiveRepositoryStays.Enforce([.. Current.Repositories.Select(r => IsSame(r, target) ? r with { Archived = true } : r)]) is Failure { Error: var lastActive })
        {
            return lastActive;
        }

        var rows = Current.Repositories.ToList();
        ArchivingKeepsIdentityAndSettings.Apply(rows, (Index: rows.FindIndex(r => IsSame(r, target)), Archived: archived), static (held, change) =>
            held[change.Index] = held[change.Index] with { Archived = change.Archived });

        return Save(new GitHubSettings
        {
            Repositories = rows,
            ApiEndpoint = Current.ApiEndpoint,
            ShowRepositoryColours = Current.ShowRepositoryColours,
            Accounts = [.. Current.Accounts]
        });
    }

    /// <summary>Why a change was refused that would leave configured repositories with
    /// no active one. Public because the settings screen says it on the last active
    /// repository's card before anyone tries.</summary>
    public const string LastActiveRepository = "One repository must stay active.";

    /// <summary>Labels as they are stored: trimmed, blanks dropped, one per name
    /// without regard to case, in the order given.</summary>
    private static List<string> CleanLabels(IEnumerable<string?>? labels) =>
    [
        .. (labels ?? [])
            .Where(label => !string.IsNullOrWhiteSpace(label))
            .Select(label => label!.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
    ];

    private const string NotConfigured = "That repository is no longer configured.";

    /// <summary>The refusal a login that names no account gets. The same shape as
    /// the colour range check: it names the value that was not understood rather
    /// than describing the rule.</summary>
    private static string NotAnAccount(string login) => $"'{login}' is not a configured account.";

    /// <summary>The code of the refusal every shared write gets while the registry cannot be read.</summary>
    public const string RegistryUnreadableCode = "repositories.registry_unreadable";

    /// <summary>The code of the refusal a mutator gets for an alias that names no configured repository.</summary>
    public const string NotConfiguredCode = "repositories.not_configured";

    /// <summary>The code of <see cref="RenameUnchanged"/>.</summary>
    public const string RenameUnchangedCode = "repositories.rename_unchanged";

    /// <summary>The code of <see cref="RenameNotACoordinate"/>.</summary>
    public const string RenameNotACoordinateCode = "repositories.rename_not_a_coordinate";

    /// <summary>The code of the answer a change gets that took effect in memory but could not be saved.</summary>
    public const string SaveFailedCode = "repositories.save_failed";

    /// <summary>The code of the refusal a hue outside <see cref="RepositoryColours"/> gets.</summary>
    public const string ColourNotSanctionedCode = "repositories.colour_not_sanctioned";

    /// <summary>The code of the refusal a login that names no configured account gets.</summary>
    public const string AccountNotConfiguredCode = "repositories.account_not_configured";

    /// <summary>The code of the refusal an evidence ref or folder <see cref="EvidenceSourceSetting"/> refuses gets.</summary>
    public const string EvidenceSourceRefusedCode = "repositories.evidence_source_refused";

    /// <summary>The code of the refusal a review folder <see cref="ReviewFolderPath"/> refuses gets.</summary>
    public const string ReviewFolderRefusedCode = "repositories.review_folder_refused";

    private static readonly Error RegistryUnreadableError = Error.Unexpected(RegistryUnreadableCode, RegistryUnreadable);
    private static readonly Error NotConfiguredError = Error.NotFound(NotConfiguredCode, NotConfigured);
    private static readonly Error RenameUnchangedError = Error.Validation(RenameUnchangedCode, RenameUnchanged);
    private static readonly Error RenameNotACoordinateError = Error.Validation(RenameNotACoordinateCode, RenameNotACoordinate);
    private static readonly Error SaveFailedError = Error.Unexpected(SaveFailedCode, SaveFailed);

    private static Error NotAnAccountError(string login) => Error.NotFound(AccountNotConfiguredCode, NotAnAccount(login));

    /// <summary>The repository a mutator's key names. All six repository mutators
    /// still take an alias, still resolve it through the one lookup the whole app
    /// uses, and then act on the resolved row's identity — so Settings and the
    /// roadmap band are unchanged, refusal message included, while the thing being
    /// changed is keyed on something that does not move.</summary>
    private GitHubRepositoryRef? Find(string alias) => Current.Find(alias);

    /// <summary>Two references to one repository. Compared on the id rather than
    /// the alias, because the alias is exactly the value a rename moves.</summary>
    private static bool IsSame(GitHubRepositoryRef left, GitHubRepositoryRef right) =>
        string.Equals(left.FullName, right.FullName, StringComparison.OrdinalIgnoreCase);

    /// <summary>Adds the repositories about to be removed to the removal record,
    /// once each. Called before <see cref="Save"/>, which is what drops a record
    /// again when its id is still, or once more, configured.</summary>
    private void RememberRemoved(IEnumerable<GitHubRepositoryRef> removed)
    {
        var at = _clock.GetUtcNow();

        foreach (var repository in removed)
        {
            if (_removals.Any(r => string.Equals(r.Id, repository.FullName, StringComparison.OrdinalIgnoreCase))) continue;
            _removals = [.. _removals, new RepositoryRemoval(repository.FullName, at)];
        }
    }

    /// <summary>
    /// Applies a whole value in memory, then persists it: the shared registry
    /// first, then the local file.
    /// <para>
    /// Both are attempted even when the first fails, and the one existing error
    /// (<see cref="SaveFailedCode"/>) is returned when either did. That keeps today's contract verbatim — the
    /// change takes effect for this session and the person is told it may not
    /// survive a restart — and it avoids the worse outcome of skipping the second
    /// write, which would leave the two files describing different configurations
    /// for no gain.
    /// </para>
    /// <para>
    /// Every mutator comes through here, so every save writes both files even when
    /// only one half changed. The routing table in the design says which half a
    /// mutator <em>changes</em>, not which file it touches: rewriting identical
    /// identity rows costs one small file and removes the class of bug where a
    /// mutator forgets which file its field lives in.
    /// </para>
    /// </summary>
    private Result Save(GitHubSettings settings)
    {
        // Under the write lock, so a cursor written from another thread never puts
        // back a github.json older than this save (RepositoryAliasFollower); the
        // announcement is outside it, so no listener runs while it is held.
        Result error;
        lock (_writeLock) error = Persist(settings);

        Changed?.Invoke();
        return error;
    }

    private Result Persist(GitHubSettings settings)
    {
        var repositories = NormalizeRepositories(settings.Repositories);

        // A record whose old id is configured again is spent: a row always wins
        // over a record, so it would never be followed, and a repository
        // re-created under a name that was once given up is simply that
        // repository. Dropping it here, on the save that re-created the row, is
        // also what keeps a rename-and-rename-back from leaving a cycle behind.
        _renames = [.. _renames.Where(rename => !repositories.Any(r => string.Equals(r.FullName, rename.OldId, StringComparison.OrdinalIgnoreCase)))];

        // Configured again is the person changing their mind, whether they typed
        // the line or a plan import registered it, so the removal is spent too.
        _removals = [.. _removals.Where(removal => !repositories.Any(r => string.Equals(r.FullName, removal.Id, StringComparison.OrdinalIgnoreCase)))];

        var normalized = new GitHubSettings
        {
            Repositories = repositories,
            Accounts = NormalizeAccounts(settings.Accounts),
            ApiEndpoint = CleanEndpoint(settings.ApiEndpoint) ?? GitHubSettings.DefaultApiEndpoint,
            ShowRepositoryColours = settings.ShowRepositoryColours,
            Renames = [.. _renames],
            AliasMoves = [.. _aliasMoves],
            Removals = [.. _removals]
        };
        Current = normalized;

        Result error = Result.Success();

        // Not attempted while the registry is unreadable: writing over a file that
        // could not be parsed would destroy whatever it holds, and the mutators
        // that would have changed it have already refused.
        if (_registryState is not RegistryState.Unreadable && WriteRegistry(normalized) is not null)
        {
            error = SaveFailedError;
        }

        if (WriteLocal(normalized) is not null) error = SaveFailedError;

        return error;
    }

    /// <summary>
    /// <see cref="Save"/> for an edit that relabels: records its moves, saves, and
    /// announces them through <see cref="AliasesMoved"/> once the save held. The
    /// moves are recorded even when it did not, as the rest of the change is, so
    /// the old aliases keep resolving for this session.
    /// </summary>
    private Result SaveMoving(GitHubSettings settings, IReadOnlyList<AliasMove> moves)
    {
        if (moves.Count > 0) _aliasMoves = [.. _aliasMoves, .. moves];

        // Marks the Changed this save raises as a moving edit's, so a listener waits
        // for AliasesMoved rather than acting on the moves twice.
        if (moves.Count > 0) _savingMovesOnThread = Environment.CurrentManagedThreadId;
        Result error;
        try
        {
            error = Save(settings);
        }
        finally
        {
            _savingMovesOnThread = 0;
        }

        if (error is Ok && moves.Count > 0) AliasesMoved?.Invoke(moves);
        return error;
    }

    /// <summary>The shared half: one row per repository, holding the id, the alias,
    /// the chosen hue and the account it is worked as, and nothing else — plus the
    /// rename record, which is about ids and so belongs with them. No token ever
    /// reaches this file, and no clone path. The account is a login, never a
    /// credential — which is why it may travel.</summary>
    private string? WriteRegistry(GitHubSettings settings) => WriteRegistryRows(RegistryRowsFor(settings));

    private string? WriteRegistryRows(List<RegistryRepositoryDto> rows)
    {
        var dto = RegistryDtoFor(rows);

        // A write whose shared content differs from the last one is a new version of
        // the registry document (local ADR 0021); one that rewrites the same content
        // keeps the stamp it had, so an unrelated save never reads as a change.
        var restamped = StampRegistry(dto);

        try
        {
            var path = RegistryPath;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);

            File.WriteAllText(path, JsonSerializer.Serialize(dto, JsonOptions));
            _persistedAliasMoves = [.. _aliasMoves];
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            return SaveFailed;
        }
        finally
        {
            if (restamped) SharedDocumentChanged?.Invoke();
        }
    }

    /// <summary>The registry file's shape for these rows and the store's current
    /// rename and removal records, without its stamp.</summary>
    private RegistryDto RegistryDtoFor(List<RegistryRepositoryDto> rows) => new()
    {
        Repositories = rows,
        Renames = _renames.Count == 0
            ? null
            : [.. _renames.Select(r => new RegistryRenameDto { From = r.OldId, To = r.NewId, At = r.At })],
        AliasMoves = _aliasMoves.Count == 0
            ? null
            : [.. _aliasMoves.Select(m => new RegistryAliasMoveDto { From = m.OldAlias, To = m.NewAlias, Id = m.RepositoryId, At = m.At })],
        Removals = _removals.Count == 0
            ? null
            : [.. _removals.Select(r => new RegistryRemovalDto { Id = r.Id, At = r.At })]
    };

    /// <summary>The shared half of a whole value, one row per repository, as the
    /// registry file states it.</summary>
    private static List<RegistryRepositoryDto> RegistryRowsFor(GitHubSettings settings) =>
    [
        .. settings.Repositories.Select(r => new RegistryRepositoryDto
        {
            Id = r.FullName,
            Alias = r.Alias,
            Colour = r.Colour,
            Account = r.Account,
            DevbookBranch = r.DevbookBranch,
            EvidenceRef = r.EvidenceRef,
            EvidencePrefix = r.EvidencePrefix,
            PullRequestLabels = r.PullRequestLabels.Count == 0 ? null : [.. r.PullRequestLabels],
            ReviewFolders = r.ReviewFolders.Count == 0 ? null : [.. r.ReviewFolders],
            Archived = r.Archived ? true : null
        })
    ];

    /// <summary>The machine half, plus the two settings that are about this
    /// install rather than about a repository.</summary>
    private string? WriteLocal(GitHubSettings settings)
    {
        lock (_writeLock) return WriteLocalLocked(settings);
    }

    private string? WriteLocalLocked(GitHubSettings settings)
    {
        var rows = LocalRowsFor(settings);

        // The accounts document is the identities alone, so only a change to one of
        // them restamps it: a pasted token or a credential choice is this machine's.
        var restamped = StampAccounts(settings.Accounts);

        try
        {
            var dto = new SettingsDto
            {
                // Sealed copies: the rows themselves stay as this store holds them
                // in memory, which is what a later write preserves from.
                Repositories = [.. rows.Select(row => row.Sealed())],
                AccountsUpdatedAt = _accountsStamp,
                Accounts =
                [
                    .. settings.Accounts.Select(account => new AccountDto
                    {
                        Login = account.Login,
                        DisplayName = account.DisplayName,
                        Credential = account.Credential.ToString(),

                        // Belt and braces on the one invariant this file must never
                        // break. A gh-sourced token is fetched per call and held in
                        // memory; the normalizer already drops it, and this makes
                        // the rule true at the point of writing too. A pasted one
                        // is sealed (local ADR 0030).
                        Token = account.Credential is GitHubCredentialKind.PersonalAccessToken
                            ? SecretEnvelope.Seal(account.Token)
                            : null,
                        Host = account.Host,
                        ApiEndpoint = account.ApiEndpoint
                    })
                ],
                ApiEndpoint = settings.ApiEndpoint,
                ShowRepositoryColours = settings.ShowRepositoryColours,
                AliasMovesAppliedThrough = _appliedThrough.Count == 0 ? null : new(_appliedThrough, StringComparer.Ordinal)
            };

            File.WriteAllText(_path, JsonSerializer.Serialize(dto, JsonOptions));

            // What is on disk is now what a later write has to preserve.
            _localRows = rows;
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException)
        {
            return SaveFailed;
        }
        finally
        {
            if (restamped) SharedDocumentChanged?.Invoke();
        }
    }

    /// <summary>
    /// The local rows: an id, and whatever this machine knows about that
    /// repository. Identity lives in the shared registry alone.
    /// <para>
    /// A repository this machine knows nothing about gets no row at all. That is
    /// the ordinary shape of a repository somebody registered on another install,
    /// and an id-only row would claim otherwise.
    /// </para>
    /// <para>
    /// Rows for ids that are no longer configured are simply not written, which is
    /// the pruning <see cref="SetRepositories"/> and <see cref="RemoveRepository"/>
    /// owe: a token is a secret, and leaving one behind after the repository it
    /// belongs to is gone is worse than losing the clone path beside it. The one
    /// exception is an unreadable registry, where the in-memory list is not a
    /// statement about what is configured and pruning against it would delete
    /// tokens for repositories that are perfectly fine.
    /// </para>
    /// </summary>
    private List<RepositoryDto> LocalRowsFor(GitHubSettings settings)
    {
        var preserve = _registryState is RegistryState.Unreadable;

        var rows = new List<RepositoryDto>();
        var written = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var repository in settings.Repositories)
        {
            if (!CarriesMachineLocalData(repository) && !preserve) continue;

            var row = new RepositoryDto
            {
                Id = repository.FullName,
                CloneDirectory = repository.CloneDirectory,
                Token = repository.Token,
                UseLocalDevbookFolder = repository.UseLocalDevbookFolder,
                DevbookFolders =
                [
                    .. DevbookFolderSetting.Normalize(repository.DevbookFolders).Select(f => new DevbookFolderDto
                    {
                        Key = f.Key,
                        Enabled = f.Enabled,
                        Path = f.Path
                    })
                ]
            };

            rows.Add(row);
            written.Add(repository.FullName);
        }

        if (preserve)
        {
            rows.AddRange(_localRows.Where(row => IdOf(row) is { } id && !written.Contains(id)));
        }

        return rows;
    }

    /// <summary>Whether a repository has anything machine-local to remember at
    /// all. The devbook folders are compared against the defaults rather than
    /// merely counted, because "every section on, at its conventional folder" is
    /// already what a repository nobody has configured folders for
    /// answers.</summary>
    private static bool CarriesMachineLocalData(GitHubRepositoryRef repository) =>
        repository.CloneDirectory is not null
        || repository.Token is not null
        || repository.UseLocalDevbookFolder is not null
        || !DevbookFolderSetting.Normalize(repository.DevbookFolders)
            .SequenceEqual(DevbookFolderSetting.Defaults());

    /// <summary>
    /// Reads both files and composes the one value every consumer sees.
    /// <para>
    /// Eager rather than lazy. <see cref="Current"/> has to be right before the
    /// first consumer touches it, and there are about thirty of them across the
    /// settings screen, the entry list, the roadmap band and the push flow.
    /// </para>
    /// </summary>
    private GitHubSettings Load()
    {
        var local = ReadLocal();
        _localRows = local.Rows;
        _appliedThrough = new(local.AliasMovesAppliedThrough ?? [], StringComparer.Ordinal);

        var registry = ReadRegistry();
        _registryState = registry.State;
        RegistryError = registry.Error;
        _renames = registry.Renames;
        _aliasMoves = registry.AliasMoves;
        _persistedAliasMoves = registry.AliasMoves;
        _removals = registry.Removals;

        // The registry document's version as read: the file's own stamp, or once,
        // for a file from before the stamp, when it was last written.
        _registryStamp = registry.Stamp;
        _registrySignature = RegistrySignature(RegistryRowsFor(registry.Rows));

        var composed = Compose(registry.Rows, local);

        // What an unchanged save would write is the baseline a change is measured
        // against, so normalizing what was read is never mistaken for an edit.
        if (_registryState is not RegistryState.Unreadable)
        {
            _registrySignature = RegistrySignature(RegistryRowsFor(composed));
        }

        _accountsStamp = local.AccountsUpdatedAt
            ?? (composed.Accounts.Count > 0 ? local.LastWrite : null);
        _accountsSignature = AccountsSignature(composed.Accounts);

        // A token an earlier release left in the clear is sealed now rather than at
        // the next save (local ADR 0030).
        if (local.HoldsPlaintextSecret) _ = WriteLocal(composed);

        return composed;
    }

    /// <summary>The identity rows as the registry file states them.</summary>
    private static List<RegistryRepositoryDto> RegistryRowsFor(List<RegistryRow> rows) =>
    [
        .. rows.Select(row => new RegistryRepositoryDto
        {
            Id = row.Id,
            Alias = row.Alias,
            Colour = row.Colour,
            Account = row.Account,
            DevbookBranch = row.DevbookBranch,
            EvidenceRef = row.EvidenceRef,
            EvidencePrefix = row.EvidencePrefix,
            PullRequestLabels = row.PullRequestLabels is { Count: > 0 } labels ? [.. labels] : null,
            ReviewFolders = row.ReviewFolders is { Count: > 0 } folders ? [.. folders] : null,
            Archived = row.Archived ? true : null
        })
    ];

    /// <summary>
    /// Joins the identity rows to the local overlay, which is the value every
    /// consumer of this store has always seen.
    /// <para>
    /// While the registry is unreadable there are no identities to join, so the
    /// list is empty, with <see cref="RegistryError"/> saying why.
    /// </para>
    /// </summary>
    private GitHubSettings Compose(List<RegistryRow> identities, LocalFile local)
    {
        var renames = new GitHubSettings { Renames = [.. _renames] };

        return new GitHubSettings
        {
            Repositories = NormalizeRepositories(
            [
                .. identities.Select(identity =>
                {
                    var overlay = FindOverlay(local.Rows, identity)
                        ?? FindRenamedOverlay(local.Rows, identity, identities, renames);

                    return new GitHubRepositoryRef(identity.Alias, identity.Owner, identity.Name)
                    {
                        CloneDirectory = CleanPath(overlay?.CloneDirectory),
                        Token = CleanToken(overlay?.Token),
                        Colour = CleanColour(identity.Colour),

                        // The binding comes from the shared row, never from the
                        // overlay.
                        Account = identity.Account,

                        // Shared, like the account and for the same reason: which
                        // branch a repository's knowledge is read from is true of
                        // the repository, not of this machine.
                        DevbookBranch = identity.DevbookBranch,

                        // Shared beside the branch: where a repository publishes
                        // its evidence is true of the repository.
                        EvidenceRef = identity.EvidenceRef,
                        EvidencePrefix = identity.EvidencePrefix,

                        // Shared too: the registry row is where a repository's pull
                        // request label filter lives, so it travels with the row.
                        PullRequestLabels = identity.PullRequestLabels ?? [],

                        // Shared, and for the same reason (local ADR 0077 §1): a
                        // review folder is a path inside the repository.
                        ReviewFolders = identity.ReviewFolders ?? [],

                        // Shared as well (local ADR 0029).
                        Archived = identity.Archived,

                        // Machine-local, and absent stays absent rather than
                        // becoming false. Null is what lets DevbookSource read an
                        // upgraded install as "the clone it always used".
                        UseLocalDevbookFolder = overlay?.UseLocalDevbookFolder,

                        // A repository with no overlay row starts from the defaults,
                        // which is exactly where a repository registered on another
                        // install has to start.
                        DevbookFolders = DevbookFolderSetting.Normalize(
                            (overlay?.DevbookFolders ?? []).Select(f => new DevbookFolderSetting(
                                string.IsNullOrWhiteSpace(f.Key) ? string.Empty : f.Key!,
                                string.Empty,
                                string.Empty)
                            {
                                Enabled = f.Enabled,
                                Path = f.Path
                            }))
                    };
                })
            ]),
            Accounts = NormalizeAccounts(
            [
                .. local.Accounts
                    .Where(row => !string.IsNullOrWhiteSpace(row.Login))
                    .Select(row => new GitHubAccount(row.Login!.Trim())
                {
                    DisplayName = CleanLabel(row.DisplayName),

                    // An unrecognized value reads as the CLI, which is the default a
                    // brand new account gets. A settings file written by a later
                    // build with a kind this one has never heard of degrades to "ask
                    // gh" rather than refusing to open.
                    Credential = Enum.TryParse<GitHubCredentialKind>(row.Credential, ignoreCase: true, out var kind)
                        ? kind
                        : GitHubCredentialKind.GhCli,
                    Token = CleanToken(row.Token),
                    Host = CleanLabel(row.Host),
                    ApiEndpoint = CleanEndpoint(row.ApiEndpoint)
                })
            ]),
            ApiEndpoint = CleanEndpoint(local.ApiEndpoint) ?? GitHubSettings.DefaultApiEndpoint,
            ShowRepositoryColours = local.ShowRepositoryColours,
            Renames = [.. _renames],
            AliasMoves = [.. _aliasMoves],
            Removals = [.. _removals]
        };
    }

    /// <summary>The local row that belongs to one identity, matched on the id
    /// without regard to case.</summary>
    private static RepositoryDto? FindOverlay(List<RepositoryDto> localRows, RegistryRow identity) =>
        localRows.FirstOrDefault(row =>
            IdOf(row) is { } id && string.Equals(id, identity.Id, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The local row this machine kept under an id the registry has since renamed
    /// to <paramref name="identity"/>, when no row is keyed on the new id yet.
    /// <para>
    /// A rename made here moves the row itself. A rename made on another device
    /// arrives as a registry that names only the new id (local ADR 0021), and this
    /// is what keeps the clone directory, token and folder overrides this machine
    /// had for the old one: the next write files them under the new id. An old id
    /// that is itself configured again keeps its own row.
    /// </para>
    /// </summary>
    private static RepositoryDto? FindRenamedOverlay(
        List<RepositoryDto> localRows,
        RegistryRow identity,
        List<RegistryRow> identities,
        GitHubSettings renames)
    {
        if (renames.Renames.Count == 0) return null;

        return localRows.FirstOrDefault(row =>
            IdOf(row) is { } id
            && !string.Equals(id, identity.Id, StringComparison.OrdinalIgnoreCase)
            && !identities.Any(known => string.Equals(known.Id, id, StringComparison.OrdinalIgnoreCase))
            && string.Equals(renames.RenamedTo(id), identity.Id, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The row's own id, or null when it states none.</summary>
    private static string? IdOf(RepositoryDto row) =>
        string.IsNullOrWhiteSpace(row.Id) ? null : row.Id!.Trim();

    private (RegistryState State, List<RegistryRow> Rows, List<RepositoryRename> Renames, List<AliasMove> AliasMoves, List<RepositoryRemoval> Removals, DateTimeOffset? Stamp, string? Error) ReadRegistry()
    {
        try
        {
            var path = RegistryPath;

            // Missing is the ordinary first-run and fresh-workspace state, and it
            // is writable: the next save creates the file. Deliberately not an
            // error, so nothing tells somebody about a problem they do not have.
            if (!File.Exists(path)) return (RegistryState.Missing, [], [], [], [], null, null);

            var dto = JsonSerializer.Deserialize<RegistryDto>(File.ReadAllText(path), JsonOptions);
            if (dto is null) return (RegistryState.Missing, [], [], [], [], null, null);

            return (
                RegistryState.Loaded,
                [.. dto.Repositories.Select(row => RegistryRow.From(row)).OfType<RegistryRow>()],
                [.. (dto.Renames ?? []).Select(RenameFrom).OfType<RepositoryRename>()],
                [.. (dto.AliasMoves ?? []).Select(AliasMoveFrom).OfType<AliasMove>()],
                [.. (dto.Removals ?? []).Select(RemovalFrom).OfType<RepositoryRemoval>()],
                dto.UpdatedAt ?? (IsEmpty(dto) ? null : LastWriteOf(path)),
                null);
        }
        catch (Exception)
        {
            // A corrupt settings file must never stop the app from opening. Unlike
            // the local file, though, this one cannot simply read as empty: an
            // empty shared registry would prune every overlay row and refuse
            // nothing. So the state is remembered, and the writes that would act
            // on a list nobody has are refused instead.
            return (RegistryState.Unreadable, [], [], [], [], null, RegistryUnreadable);
        }
    }

    /// <summary>A stored alias move read back, or null for one that names no two
    /// aliases or no coordinate — dropped as a malformed rename is.</summary>
    private static AliasMove? AliasMoveFrom(RegistryAliasMoveDto dto)
    {
        if (string.IsNullOrWhiteSpace(dto.From) || string.IsNullOrWhiteSpace(dto.To)) return null;
        if (string.IsNullOrWhiteSpace(dto.Id) || dto.Id.Trim().Split('/').Length != 2) return null;

        return new AliasMove(
            GitHubRepositoryRef.NormalizeAlias(dto.From),
            GitHubRepositoryRef.NormalizeAlias(dto.To),
            dto.Id.Trim(),
            dto.At ?? DateTimeOffset.MinValue);
    }

    /// <summary>A stored rename read back, or null for one that names no two
    /// coordinates — dropped rather than repaired, the tolerance every row in
    /// this file has.</summary>
    private static RepositoryRename? RenameFrom(RegistryRenameDto dto)
    {
        if (string.IsNullOrWhiteSpace(dto.From) || string.IsNullOrWhiteSpace(dto.To)) return null;
        if (dto.From.Trim().Split('/').Length != 2 || dto.To.Trim().Split('/').Length != 2) return null;

        return new RepositoryRename(dto.From.Trim(), dto.To.Trim(), dto.At ?? DateTimeOffset.MinValue);
    }

    /// <summary>A stored removal read back, or null for one that names no
    /// coordinate, dropped the way a malformed rename is.</summary>
    private static RepositoryRemoval? RemovalFrom(RegistryRemovalDto dto)
    {
        if (string.IsNullOrWhiteSpace(dto.Id) || dto.Id.Trim().Split('/').Length != 2) return null;

        return new RepositoryRemoval(dto.Id.Trim(), dto.At ?? DateTimeOffset.MinValue);
    }

    private LocalFile ReadLocal()
    {
        try
        {
            if (!File.Exists(_path)) return new LocalFile();

            var dto = JsonSerializer.Deserialize<SettingsDto>(File.ReadAllText(_path), JsonOptions);
            if (dto is null) return new LocalFile();

            // Every token opened here, once, so nothing past this point ever sees
            // an envelope (local ADR 0030).
            var plaintext = false;

            string? Open(string? stored)
            {
                var token = SecretEnvelope.Open(stored, out var wasPlaintext);
                plaintext |= wasPlaintext;
                return token;
            }

            foreach (var row in dto.Repositories) row.Token = Open(row.Token);
            foreach (var account in dto.Accounts) account.Token = Open(account.Token);

            return new LocalFile
            {
                Rows = dto.Repositories,
                Accounts = dto.Accounts,
                AccountsUpdatedAt = dto.AccountsUpdatedAt,
                LastWrite = LastWriteOf(_path),
                ApiEndpoint = dto.ApiEndpoint,
                ShowRepositoryColours = dto.ShowRepositoryColours,
                HoldsPlaintextSecret = plaintext,
                AliasMovesAppliedThrough = dto.AliasMovesAppliedThrough
            };
        }
        catch (Exception)
        {
            // A corrupt settings file must never stop the app from opening.
            return new LocalFile();
        }
    }

    /// <summary>
    /// Carries the machine half of a repository across a re-typed list, keyed on
    /// the id.
    /// <para>
    /// It used to match alias-or-full-name, which meant an alias rename preserved
    /// a clone directory by luck. Keying on the id preserves it by definition, and
    /// only a changed <c>owner/name</c> — a genuinely different repository, or a
    /// rename typed into the box instead of asked for — starts from nothing. It
    /// briefly matched on a kept alias as well, to read such a line as a rename;
    /// that guess was wrong for every line written without an alias of its own,
    /// so a rename is now <see cref="RenameRepository"/> and nothing here guesses.
    /// </para>
    /// <para>
    /// The account binding is carried the same way the hue is, and for a reason
    /// worth stating plainly: <see cref="SetRepositories"/> rebuilds every row from
    /// parsed text, and the grammar has no account in it. Anything this method does
    /// not carry across is destroyed the moment somebody edits the repositories text
    /// box — for the binding that would mean silently sending the next call out as
    /// the wrong identity, which is exactly the failure the binding exists to stop.
    /// </para>
    /// </summary>
    private GitHubRepositoryRef PreserveExistingRepositorySettings(GitHubRepositoryRef repository)
    {
        var existing = Current.Repositories.FirstOrDefault(r => IsSame(r, repository));

        if (existing is null)
        {
            return repository with
            {
                Token = CleanToken(repository.Token),
                Colour = CleanColour(repository.Colour),
                Account = GitHubAccount.NormalizeLogin(repository.Account),
                DevbookBranch = CleanBranch(repository.DevbookBranch),
                EvidenceRef = EvidenceSourceSetting.ReadRef(repository.EvidenceRef),
                EvidencePrefix = EvidenceSourceSetting.ReadPrefix(repository.EvidencePrefix),
                DevbookFolders = DevbookFolderSetting.Normalize(repository.DevbookFolders),
                PullRequestLabels = CleanLabels(repository.PullRequestLabels),
                ReviewFolders = CleanReviewFolders(repository.ReviewFolders)
            };
        }

        var rebuilt = repository with
        {
            CloneDirectory = string.IsNullOrWhiteSpace(repository.CloneDirectory) ? existing.CloneDirectory : repository.CloneDirectory,
            Token = CleanToken(repository.Token) ?? existing.Token,
            Colour = CleanColour(repository.Colour) ?? existing.Colour,
            Account = GitHubAccount.NormalizeLogin(repository.Account) ?? existing.Account,

            // Both halves of the knowledge source are carried, for the reason
            // stated above: the grammar has neither in it, so a re-typed list
            // would otherwise send a repository back to its default branch and
            // undo somebody's choice to read their own clone — turning the panels
            // read-only on the next keystroke in the repositories box.
            DevbookBranch = CleanBranch(repository.DevbookBranch) ?? existing.DevbookBranch,
            UseLocalDevbookFolder = repository.UseLocalDevbookFolder ?? existing.UseLocalDevbookFolder,
            DevbookFolders = DevbookFolderSetting.Normalize(existing.DevbookFolders),

            // Carried for the same reason: the grammar has no labels in it, and a
            // re-typed list would otherwise clear every repository's filter.
            PullRequestLabels = repository.PullRequestLabels.Count > 0
                ? CleanLabels(repository.PullRequestLabels)
                : existing.PullRequestLabels,

            // Carried for the same reason: the grammar has no review folders in it.
            ReviewFolders = repository.ReviewFolders.Count > 0
                ? CleanReviewFolders(repository.ReviewFolders)
                : existing.ReviewFolders,

            // The grammar has no flag either, so a re-typed list would otherwise
            // unarchive every repository (local ADR 0029). Only SetRepositoryArchived
            // changes it.
            Archived = repository.Archived || existing.Archived
        };

        // Carried for the same reason: the grammar has no evidence source in it, and a
        // re-typed list would otherwise turn a source somebody switched off back on. Only
        // SetEvidenceSource changes it.
        return OtherEditsKeepTheEvidenceSource.Apply(rebuilt, existing, static (row, stored) =>
            row with { EvidenceRef = stored.EvidenceRef, EvidencePrefix = stored.EvidencePrefix });
    }

    /// <summary>
    /// The repositories as they are stored and served, with every alias distinct.
    /// <para>
    /// The text box refuses a duplicate alias, but a registry replicated from
    /// another device, or a placeholder a plan registered beside the real
    /// repository, can still state one. Every consumer keys on the alias — the
    /// Repositories tab's subpages, the hues, the filters — so a later row sharing
    /// one takes the compound <c>owner-name</c> form, then a counter, as
    /// <see cref="GitHubSettings.UniqueAlias"/> would. The first row keeps the label
    /// somebody chose, and so does every row whose alias nobody else claimed: those
    /// are reserved before any free alias is handed out.
    /// </para>
    /// </summary>
    private static List<GitHubRepositoryRef> NormalizeRepositories(IEnumerable<GitHubRepositoryRef> repositories)
    {
        var rows = repositories.ToList();
        var taken = new HashSet<string>(StringComparer.Ordinal);
        var keeps = rows.Select(r => taken.Add(GitHubRepositoryRef.NormalizeAlias(r.Alias))).ToList();
        var normalized = new List<GitHubRepositoryRef>(rows.Count);

        for (var i = 0; i < rows.Count; i++)
        {
            var r = rows[i];

            normalized.Add(r with
            {
                Alias = keeps[i] ? r.Alias : FreeAlias(r, taken),
                CloneDirectory = CleanPath(r.CloneDirectory),
                Token = CleanToken(r.Token),
                Colour = CleanColour(r.Colour),
                Account = GitHubAccount.NormalizeLogin(r.Account),
                DevbookBranch = CleanBranch(r.DevbookBranch),
                EvidenceRef = EvidenceSourceSetting.ReadRef(r.EvidenceRef),
                EvidencePrefix = EvidenceSourceSetting.ReadPrefix(r.EvidencePrefix),
                DevbookFolders = DevbookFolderSetting.Normalize(r.DevbookFolders),
                PullRequestLabels = CleanLabels(r.PullRequestLabels),
                ReviewFolders = CleanReviewFolders(r.ReviewFolders)
            });
        }

        return normalized;
    }

    /// <summary>An alias no other row holds, claimed as it is handed out.</summary>
    private static string FreeAlias(GitHubRepositoryRef repository, HashSet<string> taken)
    {
        var compound = GitHubRepositoryRef.NormalizeAlias($"{repository.Owner}-{repository.Name}");
        if (taken.Add(compound)) return compound;

        for (var suffix = 2; ; suffix++)
        {
            var candidate = GitHubRepositoryRef.NormalizeAlias($"{compound}-{suffix}");
            if (taken.Add(candidate)) return candidate;
        }
    }

    /// <summary>
    /// The accounts as they are stored: blank logins dropped, one row per login,
    /// and never a token on an account that says it is backed by the <c>gh</c> CLI.
    /// <para>
    /// That last clause is the hard rule of the whole credential design in one
    /// line. A <c>gho_</c> token is rotated by <c>gh</c>, so one held here would go
    /// stale and be used anyway. It is fetched per call and kept in memory instead.
    /// </para>
    /// </summary>
    private static List<GitHubAccount> NormalizeAccounts(IEnumerable<GitHubAccount> accounts)
    {
        var normalized = new List<GitHubAccount>();

        foreach (var account in accounts)
        {
            var login = GitHubAccount.NormalizeLogin(account.Login);
            if (login is null) continue;
            if (normalized.Any(known => GitHubAccount.IsSameLogin(known.Login, login))) continue;

            normalized.Add(account with
            {
                Login = login,
                DisplayName = CleanLabel(account.DisplayName),
                Token = account.Credential is GitHubCredentialKind.PersonalAccessToken
                    ? CleanToken(account.Token)
                    : null,
                Host = CleanLabel(account.Host),
                ApiEndpoint = CleanEndpoint(account.ApiEndpoint)
            });
        }

        return normalized;
    }

    private static string? CleanPath(string? path) => string.IsNullOrWhiteSpace(path) ? null : path.Trim();

    /// <summary>A label as it is stored: trimmed, and null rather than blank.</summary>
    private static string? CleanLabel(string? label) => string.IsNullOrWhiteSpace(label) ? null : label.Trim();

    private static string? CleanToken(string? token) => string.IsNullOrWhiteSpace(token) ? null : token.Trim();

    /// <summary>A colour outside the sanctioned range is dropped rather than clamped,
    /// for the reason <c>.devbook/design/color-scheme.md</c> gives: clamping would hand somebody
    /// a hue they did not ask for and make it look like a choice they had made.</summary>
    private static int? CleanColour(int? colour) => RepositoryColours.IsSanctioned(colour) ? colour : null;

    /// <summary>
    /// A branch name as it is stored: trimmed, and null rather than blank, where
    /// null means the repository's own default branch.
    /// <para>
    /// A leading <c>refs/heads/</c> is folded away because the two forms name the
    /// same branch and only one of them can be pasted into an archive URL. What
    /// is deliberately <em>not</em> done is validating the name against git's
    /// rules: this app is not the authority on what the repository calls its
    /// branches, and a name it wrongly rejected would be a branch somebody could
    /// see on GitHub and not select here.
    /// </para>
    /// </summary>
    private static string? CleanBranch(string? branch)
    {
        if (string.IsNullOrWhiteSpace(branch)) return null;

        var trimmed = branch.Trim();
        const string prefix = "refs/heads/";

        if (trimmed.StartsWith(prefix, StringComparison.Ordinal)) trimmed = trimmed[prefix.Length..];

        return trimmed.Length == 0 ? null : trimmed;
    }

    private static string? CleanEndpoint(string? endpoint)
    {
        if (string.IsNullOrWhiteSpace(endpoint)) return null;

        var trimmed = endpoint.Trim();
        return trimmed.EndsWith("/", StringComparison.Ordinal)
            ? trimmed.TrimEnd('/')
            : trimmed;
    }

    /// <summary>
    /// What reading the shared registry found. Three states rather than two,
    /// because "not there" and "there but unreadable" want opposite treatment: the
    /// first is writable, the second must never be
    /// written over, must never prune an overlay row, and must refuse the writes
    /// that would act on a list it does not have.
    /// </summary>
    private enum RegistryState
    {
        Missing,
        Loaded,
        Unreadable
    }

    /// <summary>One identity row, already split into the parts the rest of the
    /// class needs.</summary>
    private sealed record RegistryRow(
        string Id,
        string Alias,
        string Owner,
        string Name,
        int? Colour,
        string? Account,
        string? DevbookBranch = null,
        IReadOnlyList<string>? PullRequestLabels = null,
        bool Archived = false,
        IReadOnlyList<string>? ReviewFolders = null,
        string? EvidenceRef = null,
        string? EvidencePrefix = null)
    {
        public static RegistryRow? From(RegistryRepositoryDto dto) =>
            From(dto.Id, dto.Alias, CleanColour(dto.Colour), dto.Account, dto.DevbookBranch) is { } row
                ? row with
                {
                    PullRequestLabels = CleanLabels(dto.PullRequestLabels),
                    Archived = dto.Archived is true,
                    ReviewFolders = CleanReviewFolders(dto.ReviewFolders),
                    EvidenceRef = EvidenceSourceSetting.ReadRef(dto.EvidenceRef),
                    EvidencePrefix = EvidenceSourceSetting.ReadPrefix(dto.EvidencePrefix)
                }
                : null;

        /// <summary>
        /// A stored row read as an identity, or null when its <c>id</c> is not a
        /// repository coordinate.
        /// <para>
        /// Dropped rather than repaired, which is the tolerance the local file has
        /// always had for a row missing its owner or name. The id is one string in
        /// the file on purpose — the registry is the authority on the value
        /// <c>repo_ids</c> stores, so it stores that value byte for byte — and
        /// owner and name derive from the single <c>/</c> it has to contain.
        /// </para>
        /// </summary>
        /// <param name="account">The login the repository is worked as. A label
        /// rather than a coordinate, so it is carried through as it was written and
        /// nothing is validated at read time: an account this machine has no row for
        /// is an unsatisfied binding to report, not a corrupt row to drop.</param>
        public static RegistryRow? From(string? id, string? alias, int? colour, string? account = null, string? devbookBranch = null)
        {
            if (string.IsNullOrWhiteSpace(id)) return null;

            var parts = id.Trim().Split('/');
            if (parts.Length != 2) return null;

            var owner = parts[0].Trim();
            var name = parts[1].Trim();
            if (owner.Length == 0 || name.Length == 0) return null;

            return new RegistryRow(
                $"{owner}/{name}",
                GitHubRepositoryRef.NormalizeAlias(string.IsNullOrWhiteSpace(alias) ? name : alias!),
                owner,
                name,
                colour,
                GitHubAccount.NormalizeLogin(account),
                CleanBranch(devbookBranch));
        }
    }

    /// <summary>The local file as it was read: the overlay rows untouched, and the
    /// fields that are about this install.</summary>
    private sealed class LocalFile
    {
        public List<RepositoryDto> Rows { get; init; } = [];
        public List<AccountDto> Accounts { get; init; } = [];

        /// <summary>The accounts document's stamp as the file states it, or null for
        /// a file from before the stamp.</summary>
        public DateTimeOffset? AccountsUpdatedAt { get; init; }

        /// <summary>When the file was last written, which stands in for a missing
        /// stamp once (local ADR 0021, as ADR 0018 does for the pace file).</summary>
        public DateTimeOffset? LastWrite { get; init; }

        public string? ApiEndpoint { get; init; }
        public bool ShowRepositoryColours { get; init; }

        /// <summary>Whether any token was in the clear, as an earlier release wrote
        /// it — the cue to write the file back sealed (local ADR 0030).</summary>
        public bool HoldsPlaintextSecret { get; init; }

        public Dictionary<string, DateTimeOffset>? AliasMovesAppliedThrough { get; init; }
    }

    private sealed class RegistryDto
    {
        /// <summary>When the shared content last changed — the registry document's
        /// stamp (local ADR 0021). Written on every change; omitted only by a
        /// registry nobody has put anything in yet, which is no document at all.
        /// Additive: a file without it is stamped once from its last-write
        /// time.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public DateTimeOffset? UpdatedAt { get; set; }

        public List<RegistryRepositoryDto> Repositories { get; set; } = [];

        /// <summary>Every rename applied to a row in this file, oldest first.
        /// Omitted while empty, so a workspace nobody has renamed anything in
        /// writes the file it always wrote.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<RegistryRenameDto>? Renames { get; set; }

        /// <summary>Every alias move applied to a row in this file, oldest first
        /// (local ADR 0060). Omitted while empty, as the rename record is.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<RegistryAliasMoveDto>? AliasMoves { get; set; }

        /// <summary>Every repository removed and not configured again. Omitted
        /// while empty, as the rename record is.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<RegistryRemovalDto>? Removals { get; set; }
    }

    /// <summary>One removal: the coordinate the removed row had, and when.</summary>
    private sealed class RegistryRemovalDto
    {
        public string? Id { get; set; }
        public DateTimeOffset? At { get; set; }
    }

    /// <summary>One rename: the coordinate a row had, the one it has now, and
    /// when. Written by the install that applied it, read by every install
    /// that shares the registry.</summary>
    private sealed class RegistryRenameDto
    {
        public string? From { get; set; }
        public string? To { get; set; }
        public DateTimeOffset? At { get; set; }
    }

    /// <summary>One alias move: the alias a row had, the one it has now, the row's
    /// id, and when.</summary>
    private sealed class RegistryAliasMoveDto
    {
        public string? From { get; set; }
        public string? To { get; set; }
        public string? Id { get; set; }
        public DateTimeOffset? At { get; set; }
    }

    /// <summary>
    /// One row of the shared registry: the identity, the label, the hue. There is
    /// no version field — nothing else in this repository has one, so a version
    /// would be a thing to maintain that gates nothing.
    /// </summary>
    private sealed class RegistryRepositoryDto
    {
        public string? Id { get; set; }
        public string? Alias { get; set; }
        public int? Colour { get; set; }

        /// <summary>The login this repository is worked as. Omitted when null
        /// rather than written as null, so a workspace nobody has bound anything in
        /// produces a file byte for byte identical to the one written before
        /// accounts existed.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Account { get; set; }

        /// <summary>The branch this repository's devbook is read from. Omitted
        /// when null, for the reason <see cref="Account"/> is: a workspace where
        /// nobody has picked a branch writes the file it always wrote, and absent
        /// reads as the repository's own default branch.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? DevbookBranch { get; set; }

        /// <summary>The ref this repository's evidence is read from. Omitted when
        /// null — devbook's default — for the reason <see cref="Account"/> is; written
        /// as an empty string when the source is turned off, which is a choice and so
        /// has to survive the round trip. A build from before the setting drops it on
        /// its next write, which local ADR 0021 accepts.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? EvidenceRef { get; set; }

        /// <summary>The folder inside <see cref="EvidenceRef"/> the evidence is read
        /// under. Omitted when null, the whole ref.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? EvidencePrefix { get; set; }

        /// <summary>The labels this repository's pull requests list is narrowed to.
        /// Omitted while empty, for the reason <see cref="Account"/> is: a workspace
        /// nobody has filtered writes the file it always wrote. A build from before
        /// the filter drops it on its next write (local ADR 0021 accepts that of every
        /// field a newer build adds).</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<string>? PullRequestLabels { get; set; }

        /// <summary>The repository's review folders (local ADR 0077 §1). Omitted while
        /// empty, for the reason <see cref="Account"/> is; a build from before review
        /// folders drops it on its next write, the narrowing local ADR 0029 §6 accepts
        /// for <see cref="Archived"/>.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<string>? ReviewFolders { get; set; }

        /// <summary>Whether the repository is archived (local ADR 0029). Written as
        /// <c>true</c> or not at all, never <c>false</c>, so a workspace nobody archived
        /// anything in writes the file it always wrote. A build from before the flag
        /// drops it on its next write, which local ADR 0021 accepts.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? Archived { get; set; }
    }

    private sealed class SettingsDto
    {
        public List<RepositoryDto> Repositories { get; set; } = [];

        /// <summary>The identities this machine can speak as. Absent reads as
        /// empty, which is what every install written before accounts existed
        /// says.</summary>
        public List<AccountDto> Accounts { get; set; } = [];

        /// <summary>When an account identity last changed — the accounts document's
        /// stamp (local ADR 0021). A credential change does not move it. Omitted
        /// while no account was ever saved; additive, so a file without it is
        /// stamped once from its last-write time.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public DateTimeOffset? AccountsUpdatedAt { get; set; }

        public string? ApiEndpoint { get; set; }

        /// <summary>Defaults to false, which is what makes a file written before the
        /// visualization existed read as off rather than as anything having to be
        /// migrated.</summary>
        public bool ShowRepositoryColours { get; set; }

        /// <summary>Per local store, the <see cref="AliasMove.At"/> of the last alias
        /// move group this device applied to it (local ADR 0060 §3). This install's
        /// alone, so never in the registry; omitted until a store has a cursor.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public Dictionary<string, DateTimeOffset>? AliasMovesAppliedThrough { get; set; }
    }

    /// <summary>
    /// One row of the per-user file: the id it belongs to, and the machine half.
    /// Identity lives in the shared registry; this file never states it.
    /// </summary>
    private sealed class RepositoryDto
    {
        public string? Id { get; set; }
        public string? CloneDirectory { get; set; }

        /// <summary>Held in the clear in memory and written sealed — see
        /// <see cref="Sealed"/> (local ADR 0030).</summary>
        public string? Token { get; set; }

        /// <summary>Every write sets it; absent reads as the defaults.</summary>
        public List<DevbookFolderDto>? DevbookFolders { get; set; }

        /// <summary>
        /// Whether the devbook is read out of <see cref="CloneDirectory"/> rather
        /// than out of a branch snapshot. Machine-local, because it is only
        /// answerable where the clone is.
        /// <para>
        /// Nullable, and that is the migration. Absent means nobody has chosen,
        /// which resolves to the clone when there is one and to the branch when
        /// there is not — so every install written before branch loading existed
        /// keeps reading and editing the folder it was reading and editing, and
        /// only a repository with no clone takes the new path. A plain
        /// <c>false</c> default would have turned every existing configured
        /// repository read-only on upgrade.
        /// </para>
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? UseLocalDevbookFolder { get; set; }

        /// <summary>This row as it is written: the same fields, with the token
        /// sealed.</summary>
        public RepositoryDto Sealed()
        {
            var sealedRow = (RepositoryDto)MemberwiseClone();
            sealedRow.Token = SecretEnvelope.Seal(Token);
            return sealedRow;
        }
    }

    /// <summary>
    /// One account row of the per-user file.
    /// <para>
    /// The credential kind is stored as its name rather than its ordinal, so
    /// reordering the enum cannot silently re-point every account at a different
    /// kind, and a name this build does not know reads as the CLI rather than
    /// refusing to open the file.
    /// </para>
    /// <para>
    /// <see cref="Token"/> is only ever written for
    /// <see cref="GitHubCredentialKind.PersonalAccessToken"/>, and sealed when it
    /// is (local ADR 0030). A token the <c>gh</c> CLI produced is never written
    /// down at all — it is rotated by <c>gh</c>, so a copy here would be a stale
    /// secret in a file.
    /// </para>
    /// </summary>
    private sealed class AccountDto
    {
        public string? Login { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? DisplayName { get; set; }

        public string? Credential { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Token { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Host { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? ApiEndpoint { get; set; }
    }

    private sealed class DevbookFolderDto
    {
        public string? Key { get; set; }
        public bool Enabled { get; set; } = true;
        public string? Path { get; set; }
    }
}
