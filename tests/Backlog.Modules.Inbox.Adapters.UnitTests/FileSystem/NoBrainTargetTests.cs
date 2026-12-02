using Backlog.Modules.Inbox.Abstractions;
using Backlog.Modules.Inbox.Abstractions.Services;
using Backlog.Modules.Inbox.Adapters.FileSystem;

namespace Backlog.Modules.Inbox.Adapters.UnitTests.FileSystem;

/// <summary>
/// The To Brain route in a host composed without a Brain: refused in words, nothing
/// unfiled, nowhere to file to. The Brain's own target is held to the same answers over
/// a missing folder in <c>InboxBrainTargetTests</c>.
/// </summary>
public sealed class NoBrainTargetTests
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public void A_host_without_a_brain_says_there_is_none_up_front() =>
        Assert.Equal(InboxErrors.NoBrainHere, new NoBrainTarget().UnavailableReason);

    [Fact]
    public async Task A_host_without_a_brain_has_no_unfiled_notes() =>
        Assert.Null(await ((IInboxBrainTarget)new NoBrainTarget()).UnfiledNotesAsync(Cancellation));

    [Fact]
    public async Task A_host_without_a_brain_lists_no_destinations() =>
        Assert.Empty(await ((IInboxBrainTarget)new NoBrainTarget()).ListDestinationsAsync(Cancellation));
}
