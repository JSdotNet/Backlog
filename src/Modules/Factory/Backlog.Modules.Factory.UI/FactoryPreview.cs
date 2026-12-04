using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

using Backlog.Modules.Factory.Abstractions;

namespace Backlog.Modules.Factory.UI;

/// <summary>
/// One thing on the Factory map's Needs you strip (local ADR 0079 §2): an open notification
/// about the repository, which a person moves on by answering it in the notification centre.
/// The strip holds no answer of its own — no inbox, no phone screen: the notification carries
/// the question.
/// </summary>
/// <param name="NotificationId">The notification the item opens.</param>
/// <param name="What">What it asks, as the notification's title says it.</param>
/// <param name="Item">What it is about, or null: the notification's summary.</param>
/// <param name="IsQuestion">Whether it waits for an answer rather than an acknowledgement.</param>
public sealed record FactoryNeed(Guid NotificationId, string What, string? Item, bool IsQuestion);

/// <summary>
/// The four figures under the Factory map, each read against its limit in the repository's
/// autonomy record (local ADR 0079 §1). A figure the host could not read is null and draws as
/// unknown, never as zero.
/// </summary>
/// <param name="SpentToday">Tokens the repository's delivery runs moved today.</param>
/// <param name="AgentsWorking">Delivery runs under way.</param>
/// <param name="OpenPullRequests">Open and draft pull requests.</param>
/// <param name="FailuresInARow">Finished runs that ended blocked, newest first, until one did
/// not.</param>
public sealed record FactoryFigures(long? SpentToday, int? AgentsWorking, int? OpenPullRequests, int? FailuresInARow)
{
    /// <summary>Nothing read.</summary>
    public static FactoryFigures Unknown { get; } = new(null, null, null, null);
}

/// <summary>What a level hands over, as the Autonomy panel and the map's preview say it.</summary>
/// <param name="Starts">Who starts the work.</param>
/// <param name="Answers">Who answers Personal Validation.</param>
/// <param name="Merges">Who merges.</param>
public sealed record AutonomyHandover(string Starts, string Answers, string Merges);

/// <summary>
/// The words the Factory map uses for autonomy (local ADR 0079 §3): each level's name and what
/// it hands over, each precondition, what a level change did, and the token figures a budget is
/// written in.
/// </summary>
public static partial class FactoryAutonomyText
{
    /// <summary>Every level, lowest first.</summary>
    public static IReadOnlyList<AutonomyLevel> Levels { get; } = [AutonomyLevel.Manual, AutonomyLevel.Assisted, AutonomyLevel.Factory, AutonomyLevel.Dark];

    /// <summary>The level's name as a person reads it.</summary>
    public static string Name(AutonomyLevel level) => level switch
    {
        AutonomyLevel.Manual => "Manual",
        AutonomyLevel.Assisted => "Assisted",
        AutonomyLevel.Factory => "Factory",
        AutonomyLevel.Dark => "Dark",
        _ => level.ToString(),
    };

    /// <summary>Who starts work, answers Personal Validation and merges at the level.</summary>
    public static AutonomyHandover Handover(AutonomyLevel level) => level switch
    {
        AutonomyLevel.Manual => new("You, every session", "You", "You"),
        AutonomyLevel.Assisted => new("The dispatcher, from what you queued", "You, on every draft", "You"),
        AutonomyLevel.Factory => new("The dispatcher, from what you queued", "A reviewer on another provider and every merge check", "You, or the merge queue once switched on"),
        _ => new("As Factory, plus the CodeDen scout", "As Factory", "The ship flow, through the merge queue. You spot-check"),
    };

    /// <summary>A precondition as a line of the checklist.</summary>
    public static string Precondition(AutonomyPrecondition precondition, AutonomyLevel target) => precondition switch
    {
        AutonomyPrecondition.Ceiling => $"Committed ceiling allows {Name(target)}",
        AutonomyPrecondition.DailyBudget => "Daily budget set",
        AutonomyPrecondition.RequiredPullRequestChecks => "Pull request checks required",
        AutonomyPrecondition.BranchProtection => "Branch protection on the default branch",
        AutonomyPrecondition.ProtectedPaths => "Protected paths set",
        _ => precondition.ToString(),
    };

    /// <summary>What a level change did, in a sentence; null for a change that needs no
    /// word beyond the level now shown.</summary>
    public static string? Outcome(AutonomyChangeResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        return result.Outcome switch
        {
            AutonomyChangeOutcome.Raised => $"Raised to {Name(result.Record.Level)}. It applies from the next run.",
            AutonomyChangeOutcome.Lowered => $"Lowered to {Name(result.Record.Level)}. Runs take it at their next gate.",
            AutonomyChangeOutcome.AtTop => "Dark is the highest level.",
            AutonomyChangeOutcome.NotLower => "Pick a level below the current one to lower it.",
            AutonomyChangeOutcome.PreconditionMissing => "Not raised: fix what is marked missing first.",
            AutonomyChangeOutcome.ConsentDeclined => "Not raised: Windows Hello was cancelled.",
            AutonomyChangeOutcome.ConsentUnavailable => "Not raised: Windows Hello is not available on this device.",
            AutonomyChangeOutcome.ChangedMeanwhile => "Not raised: the record changed while Windows Hello was asking. Raise again from where it stands.",
            _ => null,
        };
    }

    /// <summary>
    /// The tokens a budget written as text allows — <c>2M tokens</c>, <c>300k</c>,
    /// <c>1.5M</c>, <c>2000000</c> — or null for a budget that is unset or reads as no figure.
    /// </summary>
    public static long? Tokens(string? budget)
    {
        if (string.IsNullOrWhiteSpace(budget)) return null;

        var match = BudgetPattern().Match(budget.Trim());
        if (!match.Success
            || !decimal.TryParse(match.Groups["n"].Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number))
        {
            return null;
        }

        var scale = match.Groups["u"].Value.ToUpperInvariant() switch
        {
            "K" => 1_000m,
            "M" => 1_000_000m,
            "B" or "G" => 1_000_000_000m,
            _ => 1m,
        };

        return (long)Math.Round(number * scale, MidpointRounding.AwayFromZero);
    }

    /// <summary>A token figure as a budget writes it: <c>310k</c>, <c>2M</c>.</summary>
    public static string FormatTokens(decimal tokens) => tokens switch
    {
        >= 1_000_000m => Trim(tokens / 1_000_000m) + "M",
        >= 1_000m => Trim(tokens / 1_000m) + "k",
        _ => tokens.ToString("0", CultureInfo.InvariantCulture),
    };

    private static string Trim(decimal value) =>
        Math.Round(value, value >= 10m ? 0 : 1, MidpointRounding.AwayFromZero).ToString("0.#", CultureInfo.InvariantCulture);

    [GeneratedRegex(@"^(?<n>\d+(?:\.\d+)?)\s*(?<u>[kKmMbBgG]?)\b", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 200)]
    private static partial Regex BudgetPattern();
}

/// <summary>
/// The Factory map's Show for target preview (local ADR 0079 §2, devbook's engine contract,
/// <b>Conditional gates</b>): whether a gate's condition skips it for a run whose target is the
/// branch the person picked. Only the target is previewed: a paths condition applies, as it does
/// to a run whose change set is not read yet.
/// </summary>
public static class FactoryTargetPreview
{
    /// <summary>The branch the preview takes as the default one. The map knows no
    /// repository's default branch, so a target written as <c>main</c> or left empty is it.</summary>
    public const string DefaultBranchName = "main";

    /// <summary>The branch a typed target names: the typed text, or <see cref="DefaultBranchName"/>
    /// when nothing is typed.</summary>
    public static string BranchOf(string? target) =>
        string.IsNullOrWhiteSpace(target) ? DefaultBranchName : target.Trim();

    /// <summary>Whether the typed target is the default branch.</summary>
    public static bool IsDefault(string? target) =>
        string.Equals(BranchOf(target), DefaultBranchName, StringComparison.Ordinal);

    /// <summary>Whether <paramref name="step"/> is skipped for a run into <paramref name="target"/>.</summary>
    public static bool Skips(FactoryStep step, string? target)
    {
        ArgumentNullException.ThrowIfNull(step);

        if (!step.TakesCondition || string.IsNullOrWhiteSpace(step.AppliesTarget)) return false;

        var branch = BranchOf(target);
        if (string.Equals(step.AppliesTarget.Trim(), FactoryMap.DefaultBranch, StringComparison.Ordinal)) return !IsDefault(target);

        var patterns = step.AppliesTarget.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return patterns.Length > 0 && !patterns.Any(pattern => Matches(pattern, branch));
    }

    /// <summary>
    /// Whether a branch name matches a pattern as the sequencer matches it: <c>**</c> spans
    /// folders, <c>*</c> and <c>?</c> stay inside one, everything else is literal, and case
    /// matters, as it does to git.
    /// </summary>
    public static bool Matches(string pattern, string branch)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        ArgumentNullException.ThrowIfNull(branch);

        var glob = pattern.Trim().TrimStart('/');
        var regex = new StringBuilder("^");
        for (var i = 0; i < glob.Length; i++)
        {
            var c = glob[i];
            if (c == '*' && i + 1 < glob.Length && glob[i + 1] == '*')
            {
                if (i + 2 < glob.Length && glob[i + 2] == '/')
                {
                    regex.Append("(?:.*/)?");
                    i += 2;
                }
                else
                {
                    regex.Append(".*");
                    i++;
                }
            }
            else if (c == '*')
            {
                regex.Append("[^/]*");
            }
            else if (c == '?')
            {
                regex.Append("[^/]");
            }
            else
            {
                regex.Append(Regex.Escape(c.ToString()));
            }
        }

        regex.Append('$');

        try
        {
            return Regex.IsMatch(branch.Trim().Replace('\\', '/').TrimStart('/'), regex.ToString(), RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200));
        }
        catch (RegexMatchTimeoutException)
        {
            // As the sequencer: a pathological name counts as a match, so the gate applies.
            return true;
        }
    }
}

/// <summary>One step of the ship flow as the map draws it.</summary>
/// <param name="Id">The step's id: a reaction's key in the configuration's <c>ship</c>, or one of
/// Backlog's own steps.</param>
/// <param name="Name">What the card says.</param>
/// <param name="Who">Who stands there: a delivery skill, or Backlog.</param>
/// <param name="What">What the step does.</param>
/// <param name="Limit">The limit as the card says it, or empty.</param>
/// <param name="Watching">Whether the step is one of the watch's three reactions, which run as
/// they happen, in any order.</param>
/// <param name="TakesBudget">Whether the panel can change the rounds it may take.</param>
public sealed record FactoryShipStep(string Id, string Name, string Who, string What, string Limit, bool Watching, bool TakesBudget);

/// <summary>
/// The ship flow (local ADR 0079 §1, devbook's factory contract <c>ship</c>), which runs at Dark
/// only and carries a ready pull request to merged: three reactions while it watches the pull
/// request, Merge ready, then Backlog's merge queue, the watch on the base and the revert.
/// </summary>
public static class FactoryShipFlow
{
    /// <summary>The checks reaction's key.</summary>
    public const string Checks = "checks";

    /// <summary>The branch reaction's key.</summary>
    public const string Branch = "branch";

    /// <summary>The comments reaction's key.</summary>
    public const string Comments = "comments";

    /// <summary>The rounds a reaction takes when the configuration sets none.</summary>
    public const int DefaultBudget = 3;

    /// <summary>The days a pull request is watched when the configuration sets none.</summary>
    public const int DefaultWatchDays = 7;

    /// <summary>The ship flow's steps, with the limits <paramref name="map"/> and
    /// <paramref name="limits"/> set.</summary>
    public static IReadOnlyList<FactoryShipStep> Steps(FactoryMap map, AutonomyLimits limits)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(limits);

        string Rounds(string reaction)
        {
            var budget = map.ShipBudget(reaction) ?? DefaultBudget;
            return budget == 1 ? "1 round" : $"{budget} rounds";
        }

        return
        [
            new(Checks, "Checks fail", "delivery:fix-pr-checks", "Reads the failing logs, fixes the cause and pushes.", Rounds(Checks), Watching: true, TakesBudget: true),
            new(Branch, "Behind or conflict", "delivery:update-pr-branch", "Brings the branch up to date and resolves conflicts.", Rounds(Branch), Watching: true, TakesBudget: true),
            new(Comments, "Review comment", "Agent", "Answers a comment from someone the repository trusts, or fixes what it names. Any other comment is shown to you.", Rounds(Comments), Watching: true, TakesBudget: true),
            new("merge-ready", "Merge ready", "delivery:pr-merge-ready", "Scores the pull request against the checklist. It never merges.", string.Empty, Watching: false, TakesBudget: false),
            new("merge-queue", "Merge queue", "Backlog", "Backlog merges, inside the limits. No agent does.", limits.MergesPerDay == 1 ? "1 a day" : $"{limits.MergesPerDay} a day", Watching: false, TakesBudget: false),
            new("watch-base", "Watch base", "Backlog", "Reads the checks on the target branch after the merge.", string.Empty, Watching: false, TakesBudget: false),
            new("revert", "Revert if red", "Backlog", "Opens a revert pull request and pauses the repository.", string.Empty, Watching: false, TakesBudget: false),
        ];
    }
}
