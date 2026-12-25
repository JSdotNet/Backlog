using Backlog.Modules.Work.UI.Tasks;
using Backlog.Infrastructure.FileSystem;

namespace Backlog.Desktop.Composition.Shell;

/// <summary>
/// The Board's columns and the plan rail's arrangement, kept per device in the shell's own navigation file beside the
/// view it reopens on — the Tasks views' <see cref="ITasksViewPreferences"/>. The List
/// layout keeps no grouping choice (local ADR 0097 §13).
/// <para>
/// Kept by enum member name; a name this build does not define reads as the default and
/// is kept in the file by the store.
/// </para>
/// </summary>
public sealed class ShellTasksViewPreferences(ShellNavigationStore store) : ITasksViewPreferences
{
    public TaskBoardGrouping BoardGrouping => Remembered(store.BoardColumns, TaskBoardGrouping.Status);

    public void SetBoardGrouping(TaskBoardGrouping grouping) => store.SetBoardColumns(grouping.ToString());

    public PlanArrangement PlanArrangement => new(store.PlanOrder, store.PlansForLater);

    public void SetPlanArrangement(PlanArrangement arrangement)
    {
        ArgumentNullException.ThrowIfNull(arrangement);

        store.SetPlanArrangement(arrangement.Order, arrangement.Later);
    }

    /// <summary>
    /// A choice stored by its enum name, read back as that member, or
    /// <paramref name="fallback"/> when the name is not one this build defines.
    /// <see cref="Enum.TryParse{TEnum}(string?, out TEnum)"/> also takes a number, so a
    /// stored name must start with a letter and name a defined member.
    /// </summary>
    internal static TEnum Remembered<TEnum>(string? stored, TEnum fallback) where TEnum : struct, Enum =>
        !string.IsNullOrEmpty(stored)
        && char.IsLetter(stored[0])
        && Enum.TryParse<TEnum>(stored, out var value)
        && Enum.IsDefined(value)
            ? value
            : fallback;
}
