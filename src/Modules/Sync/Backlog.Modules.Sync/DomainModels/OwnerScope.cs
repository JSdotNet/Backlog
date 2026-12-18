namespace Backlog.Modules.Sync.DomainModels;

/// <summary>
/// Who the current request is, as read out of its device token and nowhere
/// else. Every slice that touches an owner's data takes one of these, so the
/// scope is a parameter a handler cannot forget rather than a check it might.
/// </summary>
/// <remarks>Term: .devbook/domain/sync/domain.md#ownerscope</remarks>
public readonly record struct OwnerScope(OwnerId OwnerId, DeviceId DeviceId);
