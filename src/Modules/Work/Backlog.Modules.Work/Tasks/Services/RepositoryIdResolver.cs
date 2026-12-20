using Backlog.Modules.Work.Abstractions.Tasks.Services;

namespace Backlog.Modules.Work.Tasks.Services;

/// <summary>
/// Turns the repository names an entry's text wrote into the <c>owner/name</c>
/// ids its <c>repo_ids</c> holds.
/// Shared by the text save and Import, which differ only in a name nothing recognises.
/// <para>
/// Construct one per use-case run: the memo answers within a run, so an unrecognised name
/// is offered for registration once, and held across runs it would cache an edited registry.
/// </para>
/// </summary>
/// <remarks>Rule: .devbook/design/content-editing.md#scheduling-and-dependency-tokens</remarks>
internal sealed class RepositoryIdResolver(IRepositoryDirectory repositories)
{
    /// <summary>Keyed on the name exactly as the text wrote it, because that is
    /// the question being asked. Ordinal: two spellings are two questions, and
    /// they may legitimately have the same answer.</summary>
    private readonly Dictionary<string, string> _resolved = new(StringComparer.Ordinal);

    /// <summary>
    /// The ids a set of names refers to. A name the registry does not know is
    /// kept verbatim.
    /// <para>
    /// Kept rather than dropped, deliberately: dropping it would delete a token
    /// somebody typed with no error to notice it by. <c>RepositoryFor(row)</c>
    /// answers null and the row reads "No repo", which is the token's general
    /// rule for a name nothing recognises.
    /// </para>
    /// </summary>
    public IReadOnlyList<string> Resolve(IEnumerable<string>? names) => Canonicalise(names, matches: null, register: false) switch
    {
        Ok<IReadOnlyList<string>>(var ids) => ids,
        Failure => throw new InvalidOperationException("A failed result has no value; resolving without registering cannot fail."),
    };

    /// <summary>
    /// The same rule, plus registering on the spot a name nothing recognises, for Import alone.
    /// A failure, carrying the registry's error, when a registration failed: an id the registry
    /// could not keep would point at nothing after a restart.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/work/features.task.md#repository-resolution-on-import (local ADR 0096)</remarks>
    /// <param name="matches">What the reader said in the Import dialog: the name
    /// as the plan wrote it, mapped to the repository they meant; consulted before the registry.</param>
    public Result<IReadOnlyList<string>> ResolveOrRegister(IEnumerable<string>? names, IReadOnlyDictionary<string, string>? matches) =>
        Canonicalise(names, matches, register: true);

    /// <summary>
    /// Canonicalises, then de-duplicates — in that order.
    /// <para>
    /// Two casings of one repository are one target only after resolution, which spells it
    /// the registry's way; so ordinal here, and two unresolved casings stay two targets.
    /// </para>
    /// </summary>
    private Result<IReadOnlyList<string>> Canonicalise(
        IEnumerable<string>? names,
        IReadOnlyDictionary<string, string>? matches,
        bool register)
    {
        if (names is null) return Result.Success<IReadOnlyList<string>>([]);

        var ids = new List<string>();
        foreach (var name in names)
        {
            var one = One(name, matches, register);
            Error? failure = one switch
            {
                Ok<string>(var id) => Kept(id),
                Failure { Error: var error } => error,
            };
            if (failure is { } failed) return failed;
        }

        return Result.Success<IReadOnlyList<string>>([.. ids.Distinct(StringComparer.Ordinal)]);

        // Null once the id is kept, so the next name is resolved.
        Error? Kept(string id)
        {
            ids.Add(id);
            return null;
        }
    }

    private Result<string> One(string name, IReadOnlyDictionary<string, string>? matches, bool register)
    {
        if (_resolved.TryGetValue(name, out var already)) return already;

        // A failure is not remembered: it is not an answer about the name, and
        // the run it belongs to stops here anyway.
        var id = Answer(name, matches, register);
        if (id is Ok<string>(var resolved)) _resolved[name] = resolved;
        return id;
    }

    private Result<string> Answer(string name, IReadOnlyDictionary<string, string>? matches, bool register)
    {
        // The reader's own answer, resolved through the directory like any other
        // name so that both branches end at an id rather than one ending at
        // whatever the dialog happened to put in the map. A matched name is never
        // registered: the person said which repository they meant, and if that one
        // has since gone the honest outcome is the name they gave, not a new
        // repository nobody asked for.
        if (matches is not null && matches.TryGetValue(name, out var matched) && !string.IsNullOrWhiteSpace(matched))
        {
            return repositories.Resolve(matched)?.Id ?? matched;
        }

        if (repositories.Resolve(name) is { } known) return known.Id;

        if (!register) return name;

        return repositories.Register(name) switch
        {
            Ok<TasksRepositoryRef>(var registered) => registered.Id,
            Failure failure => failure,
        };
    }
}
