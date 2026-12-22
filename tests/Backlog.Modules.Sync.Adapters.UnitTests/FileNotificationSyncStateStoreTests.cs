using Backlog.Modules.Sync.Adapters.Notifications;
using Backlog.Tests;

namespace Backlog.Modules.Sync.Adapters.UnitTests;

/// <summary>The notification-exchange progress file as an earlier build left it.</summary>
public sealed class FileNotificationSyncStateStoreTests
{
    [Fact]
    public void A_state_written_before_the_settled_sweep_reads_as_not_swept()
    {
        using var temp = new TemporaryDirectory("backlog-notification-sync-state-tests");
        var path = temp.Combine("notification-sync-state.json");
        var owner = Guid.Parse("11111111-1111-1111-1111-111111111111");
        File.WriteAllText(path, $$"""{"tracked":{},"ownerId":"{{owner}}","deviceId":"22222222-2222-2222-2222-222222222222"}""");

        var state = new FileNotificationSyncStateStore(path).Current;

        Assert.Equal(owner, state.OwnerId);
        Assert.False(state.SettledSwept);
    }
}
