namespace Backlog.Modules.DevPc.Contracts;

/// <summary>The tool catalog as this PC sees it: every row, its versions and status, and where the catalog is (<see cref="IDevToolService.ListAsync"/>).</summary>
public static class ListDevTools
{
    /// <summary>The request the tools pane and the Overview send; it carries nothing.</summary>
    public sealed record Query;
}
