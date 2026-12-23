using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Notifications.Extensions;
using Backlog.SharedKernel;

namespace Backlog.Modules.Notifications.Services;

/// <summary>
/// The part this instance plays (<c>.devbook/domain/notifications/domain.md#owner-instance</c>) and who it
/// is: a viewer — the phone — shows notifications and never publishes or changes one, so every write and
/// every status read refuses there with <c>notifications.viewer_only</c>.
/// </summary>
public sealed class NotificationsInstance(NotificationsRole role, IDeviceIdentitySource? device = null)
{
    public NotificationsRole Role { get; } = role;

    public bool IsViewer => Role == NotificationsRole.Viewer;

    /// <summary>This owner's installation id, which owns what it publishes.</summary>
    public Guid Me => ThisDevice.Id;

    /// <summary>The device a reply given on this instance's own screens comes from.</summary>
    public DeviceIdentity ThisDevice => (device ?? throw new InvalidOperationException("An owner instance needs IDeviceIdentitySource.")).Current;

    /// <summary>The refusal every write and status read answers on a viewer.</summary>
    public static Error ViewerOnly => NotificationsErrors.ViewerOnly();
}
