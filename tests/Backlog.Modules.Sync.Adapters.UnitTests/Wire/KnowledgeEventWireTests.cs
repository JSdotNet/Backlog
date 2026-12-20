using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects.KnowledgeEvents;

namespace Backlog.Modules.Sync.Adapters.UnitTests.Wire;

/// <summary>
/// The knowledge event feed's documents (local ADR 0101 §2), recorded before their wire shapes
/// moved to Sync's published language (local ADR 0085 §11) and written here over the wire copies the
/// phone reads, so the move changed no byte: an event with every field the phone reads
/// set, a series, and the <c>events</c> switch. Each goes out as recorded, and a recorded one reads
/// back and goes out unchanged — enum tokens, dates, times, offsets and the cost's decimals with it.
/// </summary>
public sealed class KnowledgeEventWireTests
{
    private static readonly DateTimeOffset Stamp = new(2026, 12, 6, 9, 30, 15, TimeSpan.FromHours(1));

    private static readonly Guid EventId = Guid.Parse("0e1e2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c01");

    private static readonly Guid SeriesId = Guid.Parse("0e1e2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c02");

    private static readonly Dictionary<string, (Func<KnowledgeEventChange> Write, Func<KnowledgeEventChange, KnowledgeEventChange> Again)> Documents = new()
    {
        ["knowledge-event"] = (
            () => KnowledgeEventDocuments.ToChange(new KnowledgeEventReplicaDto(
                EventId,
                "Techorama 2026",
                KnowledgeEventState.Going,
                new EventDateReplicaDto(new DateOnly(2026, 10, 26), new TimeOnly(8, 30), TimeSpan.FromHours(1)),
                new EventDateReplicaDto(new DateOnly(2026, 10, 28), null, null),
                DateSource.EventPage,
                "Kinepolis Utrecht",
                false,
                "https://techorama.nl/2026",
                [new EventKeyDateReplicaDto(new DateOnly(2026, 6, 30), "Early bird ends")],
                "Aspire in production",
                SeriesId,
                [
                    new EventNoteLinkReplicaDto(NoteLinkKind.Talk, "6f1c2d3e-0000-0000-0000-000000000042", "Keynote"),
                    new EventNoteLinkReplicaDto(NoteLinkKind.Brain, "notes/aspire.md", "Aspire notes"),
                ],
                null,
                TicketState.NotBought,
                new EventCostReplicaDto(1295.50m, "EUR"),
                [new EventTaskLinkReplicaDto("task-hotel", TaskPurpose.Prep), new EventTaskLinkReplicaDto("task-recap", TaskPurpose.Harvest)],
                "Worth it",
                Stamp,
                Removed: false,
                Address: new EventAddressReplicaDto("Jaarbeursplein 6", "3521 AL", "Utrecht", "Netherlands"),
                Lookup: AddressLookup.NotLookedUpYet,
                Point: new EventMapPointReplicaDto(52.08842, 5.11553))),
            change => KnowledgeEventDocuments.ToChange(KnowledgeEventDocuments.ReadEvent(change)!)),
        ["knowledge-event-series"] = (
            () => KnowledgeEventDocuments.ToChange(new EventSeriesReplicaDto(SeriesId, "Techorama", "Techorama BV", "https://techorama.nl", Stamp)),
            change => KnowledgeEventDocuments.ToChange(KnowledgeEventDocuments.ReadSeries(change)!)),
        ["knowledge-event-area"] = (
            () => KnowledgeEventDocuments.ToChange(new EventsAreaReplicaDto(EventsAreaReplicaDto.WellKnownId, true, Stamp)),
            change => KnowledgeEventDocuments.ToChange(KnowledgeEventDocuments.ReadArea(change)!)),
    };

    public static TheoryData<string> Recorded => [.. Documents.Keys];

    [Theory]
    [MemberData(nameof(Recorded))]
    public void A_document_goes_out_as_recorded(string fixture) =>
        WireFixture.AssertRecorded(fixture, WireFixture.Write(Documents[fixture].Write()));

    [Theory]
    [MemberData(nameof(Recorded))]
    public void A_recorded_document_reads_back_and_goes_out_unchanged(string fixture)
    {
        var recorded = WireFixture.Read<KnowledgeEventChange>(WireFixture.Recorded(fixture));

        Assert.Equal(WireFixture.Recorded(fixture), WireFixture.Write(Documents[fixture].Again(recorded)));
    }

    [Fact]
    public void The_events_switch_keeps_its_well_known_id() =>
        Assert.Equal(Guid.Parse("e7e47a5e-0000-4000-8000-0000000000a1"), EventsAreaReplicaDto.WellKnownId);
}
