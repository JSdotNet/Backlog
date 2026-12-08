using Backlog.SharedKernel.Devbook;

namespace Backlog.Infrastructure.GitHub;

/// <summary>
/// One repository the app is allowed to talk to, as configured in Settings.
/// <para>
/// <see cref="Alias"/> is the short name a person types in an entry's
/// <c>`@area`</c> token. Reusing the area sigil rather than inventing a repo
/// sigil is deliberate: an entry already says which pile it belongs to, and for
/// repository work that pile <em>is</em> the repository.
/// </para>
/// </summary>
public sealed record GitHubRepositoryRef(string Alias, string Owner, string Name)
{
    /// <summary>The <c>owner/name</c> form GitHub itself uses.</summary>
    public string FullName => $"{Owner}/{Name}";

    public string Url => $"https://github.com/{Owner}/{Name}";

    /// <summary>Local clone root for this repository. Null means it has not been
    /// cloned or the app has not been told where it lives yet.</summary>
    public string? CloneDirectory { get; init; }

    /// <summary>Personal access token for this repository, used only when the
    /// GitHub CLI is not signed in. Null means "rely on <c>gh</c>".</summary>
    public string? Token { get; init; }

    /// <summary>
    /// Which of the sanctioned identity hues this repository wears, 1 to
    /// <see cref="RepositoryColours.Available"/>. Null is the ordinary case and means
    /// nobody has chosen — the hue is then taken from the repository's position, which
    /// is why this is nullable rather than defaulted.
    /// <para>
    /// A number, never a colour. Inventing a hue is a design decision and
    /// <c>.devbook/design/color-scheme.md#band-identity-tokens</c> is where it is made; this
    /// records only which of the approved ones somebody picked.
    /// </para>
    /// </summary>
    public int? Colour { get; init; }

    /// <summary>
    /// The login of the account this repository is worked as, or null for "whatever
    /// this machine's default is" — which is what every repository answered before
    /// accounts existed, and still is unless somebody picks one.
    /// <para>
    /// Shared identity rather than machine data, and so it travels in the registry
    /// beside <see cref="Alias"/> and <see cref="Colour"/>. "That is my work
    /// repository" is true on every install of a workspace; whether <em>this</em>
    /// machine holds a credential for that login is a separate fact, and lives in
    /// the per-user file as a <see cref="GitHubAccount"/>.
    /// </para>
    /// <para>
    /// Deliberately not part of the <c>alias = owner/repo</c> grammar, for the
    /// reason the hue is not: it is chosen from a known list rather than typed, so
    /// picking it beats spelling it, and the parser, its error messages and its
    /// duplicate detection are all left alone.
    /// </para>
    /// </summary>
    public string? Account { get; init; }

    /// <summary>The devbook folders configured for this repository. The type
    /// is Devbook's published language rather than this adapter's: a
    /// repository is one place those folders can live, not the thing that
    /// defines them. That is why this project references that module's
    /// abstractions and not the reverse.</summary>
    public List<DevbookFolderSetting> DevbookFolders { get; init; } = DevbookFolderSetting.Defaults();

    /// <summary>
    /// The branch this repository's knowledge is read from. Null means "whatever
    /// the repository calls its default branch", which is what a repository
    /// nobody has chosen a branch for reads as.
    /// <para>
    /// Shared rather than machine-local, and so it travels in the registry beside
    /// <see cref="Alias"/> and <see cref="Colour"/>. "This repository's knowledge
    /// is read from <c>main</c>" is true on every install of a workspace; it says
    /// nothing about anybody's disk.
    /// </para>
    /// <para>
    /// Not part of the <c>alias = owner/repo</c> grammar, for the same reason the
    /// hue and the account are not: it is picked from the branches the repository
    /// actually has rather than typed, so the parser, its error messages and its
    /// duplicate detection are all left alone.
    /// </para>
    /// </summary>
    public string? DevbookBranch { get; init; }

    /// <summary>
    /// Whether to read this repository's knowledge out of
    /// <see cref="CloneDirectory"/> rather than out of a snapshot of
    /// <see cref="DevbookBranch"/>.
    /// <para>
    /// Machine-local, unlike the branch, and deliberately so: it is only ever
    /// answerable on a machine that has the clone. A workspace shared with a
    /// colleague who has never cloned anything must not arrive telling their app
    /// to read a folder they do not have.
    /// </para>
    /// <para>
    /// Null is "nobody has chosen", not "no" — see <see cref="DevbookSource"/>
    /// for what it resolves to and why the distinction is load-bearing on
    /// upgrade.
    /// </para>
    /// <para>
    /// Kept separate from the branch rather than folded into one "source" string
    /// so that switching to the local folder and back remembers which branch was
    /// chosen. A single field would have to encode the local folder as a value no
    /// branch may be named, and branches may be named anything.
    /// </para>
    /// </summary>
    public bool? UseLocalDevbookFolder { get; init; }

    /// <summary>
    /// The ref this repository's published evidence is read from. Null is "nobody has
    /// chosen" and reads as devbook's default, <c>evidence/main</c>; empty turns the
    /// evidence source off, so the viewers read the chapters' own runs only.
    /// <para>
    /// Shared, in the registry beside <see cref="DevbookBranch"/>, for the reason the
    /// branch is: where a repository publishes its evidence is true of the repository,
    /// not of this machine. <see cref="EvidenceSourceSetting"/> says how it is spelled.
    /// </para>
    /// </summary>
    public string? EvidenceRef { get; init; }

    /// <summary>
    /// The folder inside <see cref="EvidenceRef"/> this repository's evidence is read
    /// under, or null for the whole ref. The default branch's alone, like the ref: a
    /// feature branch's runs are on its own <c>evidence/&lt;branch-slug&gt;</c> ref, read
    /// whole. Shared, beside the ref.
    /// </summary>
    public string? EvidencePrefix { get; init; }

    /// <summary>
    /// The labels this repository's pull requests list is narrowed to: a pull request
    /// is listed when it carries any of them. Empty is no filter.
    /// <para>
    /// Shared, and so it travels in the registry beside <see cref="Alias"/> and
    /// <see cref="Colour"/> (local ADR 0021): "this repository's pull requests that
    /// matter are the ones labelled <c>frontend</c>" is true on every device of a
    /// workspace. Not part of the <c>alias = owner/repo</c> grammar, for the reason
    /// the hue is not.
    /// </para>
    /// </summary>
    public IReadOnlyList<string> PullRequestLabels { get; init; } = [];

    /// <summary>
    /// The repository-relative folders outside the devbook that the Devbook area shows
    /// for reading and remarks (local ADR 0077), each spelled as
    /// <see cref="ReviewFolderPath"/> saves it. Empty is none.
    /// <para>
    /// Shared, in the registry beside <see cref="PullRequestLabels"/>, unlike
    /// <see cref="DevbookFolders"/>: a path inside the repository means the same folder
    /// on every device, and a device with no clone needs the list too, while a section
    /// may name an absolute path and so stays on this machine.
    /// </para>
    /// </summary>
    public IReadOnlyList<string> ReviewFolders { get; init; } = [];

    /// <summary>
    /// Whether this repository is archived (local ADR 0029): still registered, with its
    /// identity, settings and tasks, but no longer read from GitHub and hidden from the
    /// places work is picked unless "show archived" is on.
    /// <para>
    /// Shared, in the registry beside <see cref="PullRequestLabels"/>, because "this
    /// repository is retired" is true on every device of a workspace. Set only by
    /// somebody's choice: GitHub's own <c>archived</c> field never sets it. Not part of
    /// the <c>alias = owner/repo</c> grammar, for the reason the hue is not.
    /// </para>
    /// </summary>
    public bool Archived { get; init; }

    /// <summary>
    /// Where this repository's knowledge actually comes from, once the
    /// configuration meets this machine.
    /// <para>
    /// Two rules, in order. A repository with no clone here reads from the
    /// branch whatever it was configured to do, which is the whole point of
    /// branch loading: knowledge that still opens on a machine that never cloned
    /// anything. Otherwise an unanswered <see cref="UseLocalDevbookFolder"/>
    /// reads as the clone.
    /// </para>
    /// <para>
    /// That second rule is what makes this change safe to ship. Every repository
    /// configured before branch loading existed has a clone and no stored
    /// answer, and every one of them has to keep reading — and editing — the
    /// folder it always read. Defaulting the unanswered case to the branch would
    /// have turned all of them read-only on upgrade, silently.
    /// </para>
    /// </summary>
    public DevbookSourceKind DevbookSource =>
        !string.IsNullOrWhiteSpace(CloneDirectory) && (UseLocalDevbookFolder ?? true)
            ? DevbookSourceKind.LocalFolder
            : DevbookSourceKind.Branch;

    /// <summary>
    /// Reads one configured line. Accepted forms:
    /// <code>
    /// alias = owner/repo
    /// owner/repo
    /// https://github.com/owner/repo
    /// </code>
    /// A line without an explicit alias takes the repository name as its alias,
    /// which is what someone typing <c>`@backlog`</c> would expect. Returns null
    /// with a reason for anything that isn't a repository, so a half-typed line
    /// can be reported rather than silently dropped.
    /// </summary>
    public static GitHubRepositoryRef? TryParse(string? line, out string? error)
    {
        error = null;

        var text = (line ?? string.Empty).Trim();
        if (text.Length == 0 || text.StartsWith('#')) return null;

        string? alias = null;
        var separator = text.IndexOf('=');
        if (separator >= 0)
        {
            alias = text[..separator].Trim();
            text = text[(separator + 1)..].Trim();

            if (alias.Length == 0)
            {
                error = $"'{line!.Trim()}' has no name before the '='.";
                return null;
            }
        }

        text = StripUrl(text).Trim('/');

        var parts = text.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length != 2)
        {
            error = $"'{line!.Trim()}' is not a repository — write it as owner/repo.";
            return null;
        }

        alias ??= parts[1];

        return new GitHubRepositoryRef(NormalizeAlias(alias), parts[0], parts[1]);
    }

    /// <summary>Aliases are compared to the area token, which the entry parser
    /// lower-cases, so they are stored the same way.</summary>
    public static string NormalizeAlias(string alias) => alias.Trim().ToLowerInvariant();

    /// <summary>The canonical single-line form written back into Settings.</summary>
    public string ToLine() =>
        string.Equals(Alias, NormalizeAlias(Name), StringComparison.Ordinal)
            ? FullName
            : $"{Alias} = {FullName}";

    private static string StripUrl(string text)
    {
        const string https = "https://github.com/";
        const string http = "http://github.com/";

        if (text.StartsWith(https, StringComparison.OrdinalIgnoreCase)) text = text[https.Length..];
        else if (text.StartsWith(http, StringComparison.OrdinalIgnoreCase)) text = text[http.Length..];

        return text.EndsWith(".git", StringComparison.OrdinalIgnoreCase) ? text[..^4] : text;
    }
}
