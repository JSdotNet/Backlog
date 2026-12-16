using Backlog.SharedKernel.Devbook;

namespace Backlog.Desktop.UI.Devbook;

/// <summary>How a rung of the debt ladder reads as a label, wherever the panels draw
/// one: the record's model panel and a decision record's Consequence badge.</summary>
public static class DevbookDebtRungs
{
    public static string Label(DevbookDebtLifecycle rung) => rung switch
    {
        DevbookDebtLifecycle.InProgress => "In progress",
        _ => rung.ToString()
    };
}
