namespace Backlog.Modules.DevPc.Contracts;

/// <summary>The record of the last "Update all" run, or null when none is kept (<see cref="IDevToolService.ReadLastRunAsync"/>).</summary>
public static class ReadDevToolLastRun
{
    /// <summary>The request the tools pane sends; it carries nothing.</summary>
    public sealed record Query;
}
