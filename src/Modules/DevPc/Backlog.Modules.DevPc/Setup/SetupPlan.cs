using Backlog.Modules.DevPc.Abstractions;

namespace Backlog.Modules.DevPc.Setup;

/// <summary>
/// The check of this PC before a setup run: which of the list's application rows the app runs,
/// in which order, which the person does by hand, and which are done already.
/// </summary>
/// <remarks>Feature: .devbook/domain/dev-pc-management/features.md#setup-run</remarks>
public static class SetupPlan
{
    /// <summary>Groups the enabled application rows of <paramref name="tools"/> by who does them and orders
    /// the app's steps by their needs, keeping the list's order where the needs allow any.</summary>
    /// <param name="tools">The listing of this PC against the list.</param>
    /// <param name="wingetAvailable">Whether winget answered.</param>
    /// <param name="message">What the listing said.</param>
    /// <param name="checkedDone">The keys of the rows whose check command found them done already.</param>
    public static SetupReview Review(
        IReadOnlyList<DevToolInfo> tools,
        bool wingetAvailable,
        string message = "",
        IReadOnlySet<string>? checkedDone = null)
    {
        ArgumentNullException.ThrowIfNull(tools);

        var rows = tools.Where(tool => tool.Kind is DevToolKind.Application && tool.ConfiguredEnabled).ToList();

        var steps = new List<DevToolInfo>();
        var byHand = new List<SetupHandStep>();
        var done = new List<string>();

        foreach (var row in rows)
        {
            var state = DevToolStates.Of(row);
            if (state is not DevToolState.Off && checkedDone?.Contains(row.Key) == true)
            {
                done.Add(row.Name);
                continue;
            }

            switch (state)
            {
                case DevToolState.Current or DevToolState.Confirmed:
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
                case DevToolState.Missing or DevToolState.Update:
                    byHand.Add(new SetupHandStep(row.Key, row.Name, Done: false, row.Setup?.GuideHeading));
                    break;
                case DevToolState.Off or DevToolState.Unknown:
                    break;
            }
        }

        var keys = rows.ToDictionary(row => row.Key, StringComparer.OrdinalIgnoreCase);
        var waitable = steps.Select(step => step.Key)
            .Concat(byHand.Select(hand => hand.Key))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var records = steps
            .Select(row => new SetupStepRecord(
                row.Key,
                row.Name,
                row.Setup?.NeedsAdmin == true ? SetupStepGroup.Administrator : SetupStepGroup.Installs,
                NeedsOf(row, keys, waitable),
                row.Setup?.Script,
                row.Source ?? string.Empty)
            {
                NeedsRestart = row.Setup?.NeedsRestart == true,
                Check = row.Setup?.Check,
                GuideHeading = row.Setup?.GuideHeading
            })
            .ToList();

        return new SetupReview(wingetAvailable, Order(records), byHand, done, message);
    }

    /// <summary>The keys of the rows <paramref name="row"/> needs that still have to happen: a step of
    /// the run or an outstanding step by hand. A need on a row found done, switched off or not in the
    /// list is met already.</summary>
    private static IReadOnlyList<string> NeedsOf(DevToolInfo row, Dictionary<string, DevToolInfo> keys, HashSet<string> waitable)
    {
        if (row.Setup?.Needs is not { Count: > 0 } needs)
        {
            return [];
        }

        return needs
            .Select(need => keys.ContainsKey(need) ? need : DevToolConfiguration.KeyFor(DevToolKind.Application, need))
            .Where(waitable.Contains)
            .Select(key => keys[key].Key)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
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
