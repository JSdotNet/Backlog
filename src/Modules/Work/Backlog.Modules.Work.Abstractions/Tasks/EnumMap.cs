using Backlog.SharedKernel;

namespace Backlog.Modules.Work.Abstractions.Tasks;

/// <summary>
/// Maps domain enums to and from their ubiquitous-language wire strings
/// (e.g. <c>in_progress</c>), shared by the local store and the sync client so the two cannot drift.
/// <para>
/// Tokens rather than ordinals, so a database reads as the domain does and inserting a member
/// changes no meaning. An unknown token throws rather than being coerced to a plausible member;
/// normalizing and lookup are <see cref="WireTokenMap{TEnum}"/>'s.
/// </para>
/// </summary>
public static class EnumMap
{
    private static readonly WireTokenMap<EntryType> Types = new("task type", new Dictionary<EntryType, string>
    {
        [EntryType.Prompt] = "prompt",
        [EntryType.Task] = "task",
        [EntryType.Idea] = "idea",
        [EntryType.Test] = "test"
    });

    private static readonly WireTokenMap<EntryStatus> Statuses = new("task status", new Dictionary<EntryStatus, string>
    {
        [EntryStatus.Draft] = "draft",
        [EntryStatus.Ready] = "ready",
        [EntryStatus.InProgress] = "in_progress",
        [EntryStatus.Done] = "done",
        [EntryStatus.Archived] = "archived"
    });

    private static readonly WireTokenMap<Priority> Priorities = new("priority", new Dictionary<Priority, string>
    {
        [Priority.Low] = "low",
        [Priority.Medium] = "medium",
        [Priority.High] = "high",
        [Priority.Critical] = "critical"
    });

    private static readonly WireTokenMap<SubItemStatus> SubItemStatuses = new("sub-item status", new Dictionary<SubItemStatus, string>
    {
        [SubItemStatus.Pending] = "pending",
        [SubItemStatus.Done] = "done"
    });

    public static string ToWire(EntryType value) => Types.ToWire(value);

    public static string ToWire(EntryStatus value) => Statuses.ToWire(value);

    public static string ToWire(Priority value) => Priorities.ToWire(value);

    public static string ToWire(SubItemStatus value) => SubItemStatuses.ToWire(value);

    public static EntryType ParseType(string value) => Types.Parse(value);

    public static EntryStatus ParseStatus(string value) => Statuses.Parse(value);

    public static Priority ParsePriority(string value) => Priorities.Parse(value);

    public static SubItemStatus ParseSubItemStatus(string value) => SubItemStatuses.Parse(value);
}
