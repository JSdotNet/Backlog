using Backlog.Modules.DevPc.Contracts;

namespace Backlog.Modules.DevPc.Setup;

/// <summary>
/// The check of this PC before a setup run: which steps the list's rows make for the app, in which
/// order, which the person does by hand, and which are done already.
/// </summary>
/// <remarks>Feature: .devbook/domain/dev-pc-management/features.md#setup-run</remarks>
public static class SetupPlan
{
    /// <summary>Groups the enabled application rows of <paramref name="tools"/> by who does them, adds the few
    /// steps of <see cref="SetupToolSteps"/>, and orders the app's steps by their needs, keeping the list's
    /// order where the needs allow any.</summary>
    /// <param name="tools">The listing of this PC against the list.</param>
    /// <param name="wingetAvailable">Whether winget answered.</param>
    /// <param name="message">What the listing said.</param>
    /// <param name="checks">What each row's check answered, by row key; a row without an entry was not checked.</param>
    public static SetupReview Review(
        IReadOnlyList<DevToolInfo> tools,
        bool wingetAvailable,
        string message = "",
        IReadOnlyDictionary<string, SetupCheckResult>? checks = null)
    {
        ArgumentNullException.ThrowIfNull(tools);

        var rows = tools.Where(tool => tool.Kind is DevToolKind.Application && tool.ConfiguredEnabled).ToList();

        // A program that only has an update answers already, so the listing of what needs it holds.
        var toCome = rows
            .Where(row => CheckOf(row) is not SetupCheckResult.Done && DevToolStates.Of(row) is DevToolState.Missing or DevToolState.NotConfirmed)
            .Select(row => row.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var steps = new List<DevToolInfo>();
        var byHand = new List<SetupHandStep>();
        var done = new List<string>();
        var notChecked = new List<string>();

        foreach (var row in rows)
        {
            var state = DevToolStates.Of(row);
            if (state is not DevToolState.Off && CheckOf(row) is SetupCheckResult.Done)
            {
                done.Add(row.Name);
                continue;
            }

            switch (state)
            {
                case DevToolState.Current when row.Setup?.Script is not null && CheckOf(row) is SetupCheckResult.NotDone or SetupCheckResult.Unread:
                    // The check looks at more than the listing. One not read yet makes a step too: that
                    // shows its script, and the step's own check decides before anything runs.
                    steps.Add(row);
                    break;
                case DevToolState.Current:
                    done.Add(row.Name);
                    if (CheckOf(row) is SetupCheckResult.NotRun)
                    {
                        notChecked.Add(row.Name);
                    }

                    break;
                case DevToolState.Confirmed:
                    done.Add(row.Name);
                    break;
                case DevToolState.NotConfirmed when row.Setup?.Script is not null:
                    // A checklist row with a script: the app runs the script, so it is a step.
                    steps.Add(row);
                    break;
                case DevToolState.NotConfirmed:
                    byHand.Add(new SetupHandStep(row.Key, row.Name, Done: false, row.Setup?.GuideHeading));
                    break;
                case DevToolState.Missing or DevToolState.Update when row.Installable || row.Setup?.Script is not null:
                    steps.Add(row);
                    break;
                case DevToolState.Missing when row.InstalledByApp && row.Setup?.Needs.Any(need => ToCome(need) is not null) == true:
                    // Not installable only because its program is not there yet.
                    steps.Add(row);
                    break;
                case DevToolState.Missing or DevToolState.Update:
                    byHand.Add(new SetupHandStep(row.Key, row.Name, Done: false, row.Setup?.GuideHeading));
                    break;
                case DevToolState.Unknown when row.Setup is { Script: not null, Check: not null }:
                    // It answers, but no check found it done: the check failed, could not run, or runs a script
                    // the person has not read. The step's own check decides again before the script runs.
                    steps.Add(row);
                    break;
                case DevToolState.Off or DevToolState.Unknown:
                    break;
            }
        }

        var waitable = steps.Select(step => step.Key)
            .Concat(byHand.Select(hand => hand.Key))
            .ToDictionary(key => key, StringComparer.OrdinalIgnoreCase);

        var toolSteps = SetupToolSteps.Of(tools, ToCome);
        done.AddRange(toolSteps.Where(step => step.InPlace).Select(step => step.Name));

        var records = steps
            .Select(row => new SetupStepRecord(
                row.Key,
                row.Name,
                row.Setup?.NeedsAdmin == true ? SetupStepGroup.Administrator : SetupStepGroup.Installs,
                NeedsOf(row.Key, [row]),
                row.Setup?.Script,
                row.Source ?? string.Empty)
            {
                NeedsRestart = row.Setup?.NeedsRestart == true,
                Check = row.Setup?.Check,
                InPlace = DevToolStates.Of(row) is DevToolState.Current or DevToolState.Unknown && CheckOf(row) is not SetupCheckResult.NotDone,
                GuideHeading = row.Setup?.GuideHeading
            })
            .ToList();

        // Before the first step that names a plugin, else last: after the steps that close programs and follow
        // renamed marketplaces, without being held back when one of those fails.
        var namesPlugin = steps.FindIndex(row => row.Setup?.Needs.Any(need => Application(need) is null && tools.Any(tool => SetupToolSteps.IsPlugin(tool, need))) == true);
        records.InsertRange(
            namesPlugin < 0 ? records.Count : namesPlugin,
            toolSteps
                .Where(step => step.Taken.Count > 0)
                .Select(step => new SetupStepRecord(step.Key, step.Name, SetupStepGroup.Installs, NeedsOf(step.Key, step.Taken), Script: null, Provider: string.Empty)
                {
                    GuideHeading = step.GuideHeading,
                    Rows = [.. step.Taken.Select(SetupToolSteps.RowOf)]
                }));

        return new SetupReview(wingetAvailable, Order(records), byHand, done, message) { NotChecked = notChecked };

        SetupCheckResult? CheckOf(DevToolInfo row) => checks is not null && checks.TryGetValue(row.Key, out var result) ? result : null;

        // The key of the application a need names, by its id or key; null when it names none.
        string? Application(string need) => tools
            .FirstOrDefault(tool => tool.Kind is DevToolKind.Application
                && (string.Equals(tool.Key, need, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(tool.Key, DevToolConfiguration.KeyFor(DevToolKind.Application, need), StringComparison.OrdinalIgnoreCase)))
            ?.Key;

        // The key of the program a need names while the run or the person still has to install it; else null.
        string? ToCome(string need) => Application(need) is { } key && toCome.Contains(key) ? key : null;

        // The keys of what the rows of one step need that still has to happen: a step of the run or an
        // outstanding step by hand. A need on a row found done, switched off or not in the list is met already.
        IReadOnlyList<string> NeedsOf(string stepKey, IReadOnlyList<DevToolInfo> stepRows) =>
        [
            .. stepRows
                .SelectMany(row => row.Setup?.Needs ?? [])
                .Select(need => Application(need) is { } application
                    ? waitable.GetValueOrDefault(application)
                    : toolSteps.FirstOrDefault(step => step.Key != stepKey && step.Brings(need, [.. stepRows.SelectMany(row => row.Setup?.Needs ?? []).Select(Application).OfType<string>()]))?.Key)
                .OfType<string>()
                .Distinct(StringComparer.OrdinalIgnoreCase)
        ];
    }

    /// <summary>
    /// The steps with every step before the ones that need it, in the list's order otherwise. Steps whose
    /// needs go round in a circle can never run: they come last, held back.
    /// </summary>
    public static IReadOnlyList<SetupStepRecord> Order(IReadOnlyList<SetupStepRecord> steps)
    {
        ArgumentNullException.ThrowIfNull(steps);

        var inRun = steps.Select(step => step.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var placed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var ordered = new List<SetupStepRecord>(steps.Count);
        var left = steps.ToList();

        // Repeatedly take the first step, in list order, whose needs inside the run are placed.
        while (left.Count > 0)
        {
            var next = left.FirstOrDefault(step => step.Needs.Where(inRun.Contains).All(placed.Contains));
            if (next is null)
            {
                break;
            }

            ordered.Add(next);
            placed.Add(next.Key);
            left.Remove(next);
        }

        ordered.AddRange(left.Select(step => step with
        {
            Status = SetupStepStatus.HeldBack,
            HeldBy = step.Key,
            Message = "Its needs go round in a circle, so it cannot run. Correct them in the list."
        }));

        return ordered;
    }
}
