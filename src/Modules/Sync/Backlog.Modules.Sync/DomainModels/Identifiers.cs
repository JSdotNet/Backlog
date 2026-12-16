namespace Backlog.Modules.Sync.DomainModels;

/// <summary>
/// Which person's data this is. Every stored row and every query in this module
/// is scoped to one of these.
/// </summary>
/// <remarks>Term: .devbook/domain/sync/domain.md#ownerid</remarks>
public readonly record struct OwnerId(Guid Value)
{
    public static OwnerId New() => new(Guid.CreateVersion7());

    public override string ToString() => Value.ToString("D");
}

/// <summary>One machine belonging to an owner. Identifies the caller; it grants
/// nothing on its own.</summary>
public readonly record struct DeviceId(Guid Value)
{
    public static DeviceId New() => new(Guid.CreateVersion7());

    public override string ToString() => Value.ToString("D");
}
