namespace Backlog.UI.Components.Selects;

/// <summary>One stretch of an option list that renders together: a named section,
/// or the unsectioned options between two of them. <c>Ordinal</c> numbers the named
/// runs and leaves the rest at <c>-1</c>, because it exists to name the label element
/// a section points at and an unsectioned run has no label to name.
/// <para>
/// <c>Start</c> and <c>End</c> index back into the list the runs were taken from
/// rather than carrying the options themselves, so a control whose option identity is
/// its index — <c>TagMultiSelect</c>'s reading cursor — keeps that index across a
/// section boundary.
/// </para></summary>
internal readonly record struct OptionRun(string? Name, int Ordinal, int Start, int End);

/// <summary>
/// Splits an option list into the sections <c>SelectField</c>, <c>BadgeSelect</c> and
/// <c>TagMultiSelect</c> draw it in. Sections are <em>runs</em> in the host's order, not a
/// <c>GroupBy</c>, which would merge non-adjacent runs of one name. An option with no group
/// opens a nameless run where it stands, so an ungrouped list is one nameless run.
/// </summary>
internal static class SelectorOptionRuns
{
    public static List<OptionRun> Of(IReadOnlyList<SelectorOption> options)
    {
        var runs = new List<OptionRun>();
        var ordinal = 0;

        for (var index = 0; index < options.Count;)
        {
            var name = options[index].Group;
            var start = index;

            while (index < options.Count && string.Equals(options[index].Group, name, StringComparison.Ordinal))
            {
                index++;
            }

            runs.Add(new OptionRun(name, name is null ? -1 : ordinal++, start, index));
        }

        return runs;
    }
}
