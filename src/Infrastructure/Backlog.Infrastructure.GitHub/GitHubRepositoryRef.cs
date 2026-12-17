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
    /// <see cref="RepositoryColours.Available"/>. Null means nobody has chosen, and the
    /// hue is then taken from the repository's position. A number, never a colour.
    /// </summary>
    /// <remarks>Rule: .devbook/design/color-scheme.md#band-identity-tokens</remarks>
    public int? Colour { get; init; }

    /// <summary>
    /// The login of the account this repository is worked as, or null for this
    /// machine's default. Shared in the registry; whether this machine holds a
    /// credential for it is a <see cref="GitHubAccount"/> in the per-user file. Picked
    /// from a list, so not part of the <c>alias = owner/repo</c> grammar.
    /// </summary>
    /// <remarks>Decision: local ADR 0031 §1, local ADR 0021 §1</remarks>
    public string? Account { get; init; }

    /// <summary>The devbook folders configured for this repository. The type
    /// is Devbook's published language rather than this adapter's: a
    /// repository is one place those folders can live, not the thing that
    /// defines them. That is why this project references that module's
    /// abstractions and not the reverse.</summary>
    public List<DevbookFolderSetting> DevbookFolders { get; init; } = DevbookFolderSetting.Defaults();

    /// <summary>
    /// The branch this repository's knowledge is read from. Null means the
    /// repository's own default branch. Shared in the registry; picked from the
    /// repository's branches, so not part of the <c>alias = owner/repo</c> grammar.
    /// </summary>
    /// <remarks>Decision: local ADR 0021 §1</remarks>
    public string? DevbookBranch { get; init; }

    /// <summary>
    /// Whether to read this repository's knowledge out of
    /// <see cref="CloneDirectory"/> rather than out of a snapshot of
    /// <see cref="DevbookBranch"/>. Null is "nobody has chosen", not "no"; see
    /// <see cref="DevbookSource"/>. Machine-local, since only a machine with the clone can
    /// answer it; apart from the branch so switching back remembers which branch was chosen.
    /// </summary>
    public bool? UseLocalDevbookFolder { get; init; }

    /// <summary>
    /// The ref this repository's published evidence is read from. Null is "nobody has
    /// chosen" and reads as devbook's default, <c>evidence/main</c>; empty turns the
    /// evidence source off, so the viewers read the chapters' own runs only. Shared, in
    /// the registry; <see cref="EvidenceSourceSetting"/> says how it is spelled.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/repositories/requirements.md#evidence-source</remarks>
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
    /// is listed when it carries any of them. Empty is no filter. Shared in the registry
    /// (local ADR 0021); not part of the <c>alias = owner/repo</c> grammar.
    /// </summary>
    public IReadOnlyList<string> PullRequestLabels { get; init; } = [];

    /// <summary>
    /// The repository-relative folders outside the devbook that the Devbook area shows
    /// for reading and remarks (local ADR 0077), each spelled as
    /// <see cref="ReviewFolderPath"/> saves it. Empty is none. Shared in the registry,
    /// unlike <see cref="DevbookFolders"/>, whose sections may name an absolute path.
    /// </summary>
    /// <remarks>Decision: local ADR 0077 §1</remarks>
    public IReadOnlyList<string> ReviewFolders { get; init; } = [];

    /// <summary>
    /// Whether this repository is archived: shared in the registry, set only by somebody's
    /// choice, and not part of the <c>alias = owner/repo</c> grammar.
    /// </summary>
    /// <remarks>Term: .devbook/domain/repositories/domain.md#archived-repository (local ADR 0029)</remarks>
    public bool Archived { get; init; }

    /// <summary>
    /// Where this repository's knowledge actually comes from, once the
    /// configuration meets this machine: the branch when there is no clone here;
    /// otherwise the clone unless <see cref="UseLocalDevbookFolder"/> is false. An
    /// unanswered choice reads as the clone so a repository with one stays editable.
    /// </summary>
    /// <remarks>Decision: local ADR 0008</remarks>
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
    /// A line without an explicit alias takes the repository name as its alias.
    /// Returns null with a reason for anything that isn't a repository, so a
    /// half-typed line can be reported rather than silently dropped.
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
