namespace Backlog.Modules.DevPc.Contracts;

/// <summary>What Dev PC Management's use cases share.</summary>
public static class DevPcUseCases
{
    /// <summary>
    /// Why a Dev PC command begins no unit of work (local ADR 0086 §5): what it changes is this PC -
    /// a tool installed, updated or switched on, the catalog JSON a person also edits by hand, the
    /// cache folder, the last-run record - through the CLIs and files the tools port reaches. None of
    /// it is <c>backlog.db</c>, so no transaction holds it: each step lands at once.
    /// </summary>
    public const string AFileOfItsOwn =
        "A Dev PC write changes this PC - a tool installed, updated or switched on through its CLI, the catalog JSON, the cache folder, the last-run record - never backlog.db, so no transaction holds it: each step lands at once.";
}
