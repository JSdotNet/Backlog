using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Work.Contracts.Goals.Rules;

/// <summary>
/// The goal rules that judge one field and need no goal (local ADR 0079): the aggregate enforces
/// them, and the commands that carry the field ask them before a goal is loaded (local ADR 0085 §12).
/// Published here because a command's rule adapter sees this assembly and never the aggregate.
/// </summary>
/// <remarks>Rule: .devbook/domain/work/domain.goal.invariants.md#goal</remarks>
public static class GoalFieldRules
{
    /// <summary>A goal's title is not blank.</summary>
    public static readonly Guard<string?> HasATitle = Rule.Guard<string?>(
        "work.goal.has-a-title",
        title => !string.IsNullOrWhiteSpace(title),
        "A goal needs a title.");

    /// <summary>A goal's outcome holds no line break.</summary>
    public static readonly Guard<string> OutcomeIsOneLine = Rule.Guard<string>(
        "work.goal.outcome-is-one-line",
        outcome => outcome.AsSpan().IndexOfAny('\r', '\n') < 0,
        "A goal's outcome is one line.");

    /// <summary>A pull request attachment carries a repository and a positive number: a bare
    /// number names a different pull request in every repository.</summary>
    public static readonly Guard<(string Repository, int? Number)> PullRequestNamesItsRepository =
        Rule.Guard<(string Repository, int? Number)>(
            "work.goal.pull-request-names-its-repository",
            pull => pull.Repository.Length > 0 && pull.Number is > 0,
            "A pull request is named by its repository and a number above zero.");
}
