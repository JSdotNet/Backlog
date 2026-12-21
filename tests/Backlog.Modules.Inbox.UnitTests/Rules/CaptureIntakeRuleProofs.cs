using Backlog.Modules.Inbox.Contracts;
using Backlog.Modules.Inbox.Contracts.DataTransferObjects;
using JSdotNet.Domain.Testing;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Inbox.UnitTests.Rules;

/// <summary>
/// The proving tests for the rules the capture intake declares on
/// <see cref="ReceiveCapture.Handler"/> (local ADR 0079 §4), from the Inbox Item chapter of
/// <c>.devbook/domain/inbox/domain.invariants.md</c>.
/// </summary>
public sealed class CaptureIntakeRuleProofs
{
    private static async Task<Backlog.Modules.Inbox.Domain.InboxItem> ReceiveAsync(
        IReadOnlyList<string>? tags = null,
        string? person = null)
    {
        var store = new InMemoryInboxStore();
        var capture = new InboxCaptureDto(
            Guid.CreateVersion7(),
            "Fix the sync bug",
            "mobile",
            Items.Noon,
            Items.Noon,
            WithdrawnAt: null,
            Tags: tags,
            Person: person);

        _ = await new ReceiveCapture.Handler(store, new FakeTimeProvider(Items.Noon.AddMinutes(5)))
            .Handle(new ReceiveCapture.Command(capture), TestContext.Current.CancellationToken);

        return store.Items[capture.Id];
    }

    [ProofFact("inbox.item.source-person-carries-its-sigil")]
    public async Task A_person_sent_without_its_sigil_is_stored_with_one()
    {
        var item = await ReceiveAsync(person: "alice");

        Assert.Equal("@alice", item.Source.Person);
    }

    [ProofFact("inbox.item.capture-tags-go-through-set-tags")]
    public async Task A_capture_s_tags_are_stored_bare_and_once()
    {
        var item = await ReceiveAsync(tags: ["#sync", "sync"]);

        Assert.Equal(["sync"], item.Tags.Select(tag => tag.Name));
    }

    [ProofFact("inbox.item.person-among-capture-tags-is-refused")]
    public async Task A_person_among_a_capture_s_tags_is_dropped_and_the_rest_kept()
    {
        var item = await ReceiveAsync(tags: ["sync", "@bob"]);

        Assert.Equal(["sync"], item.Tags.Select(tag => tag.Name));
    }
}
