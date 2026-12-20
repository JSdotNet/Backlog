using Backlog.Modules.Events.Adapters.Sync;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Tests;

using Wire = Backlog.Modules.Sync.Abstractions.DataTransferObjects.KnowledgeEvents;

namespace Backlog.Modules.Events.Adapters.UnitTests.Sync;

/// <summary>
/// Events' replica shapes against the wire copies they map to (local ADR 0085 §11): the event and
/// the series recorded before the move — every field and every enum token the phone reads — read
/// into Events' own shapes and written back through the mapping, byte for byte as recorded.
/// </summary>
public sealed class KnowledgeEventWireMapTests
{
    [Fact]
    public void A_recorded_event_maps_into_events_and_back_unchanged()
    {
        var recorded = WireFixture.Read<KnowledgeEventChange>(WireFixture.Recorded("knowledge-event"));

        var own = KnowledgeEventWireMap.ToEvents(Wire.KnowledgeEventDocuments.ReadEvent(recorded)!);
        var again = Wire.KnowledgeEventDocuments.ToChange(KnowledgeEventWireMap.ToWire(own));

        Assert.Equal(WireFixture.Recorded("knowledge-event"), WireFixture.Write(again));
    }

    [Fact]
    public void A_recorded_series_maps_into_events_and_back_unchanged()
    {
        var recorded = WireFixture.Read<KnowledgeEventChange>(WireFixture.Recorded("knowledge-event-series"));

        var own = KnowledgeEventWireMap.ToEvents(Wire.KnowledgeEventDocuments.ReadSeries(recorded)!);
        var again = Wire.KnowledgeEventDocuments.ToChange(KnowledgeEventWireMap.ToWire(own));

        Assert.Equal(WireFixture.Recorded("knowledge-event-series"), WireFixture.Write(again));
    }

    /// <summary>Every member of every enum the document carries goes out as the same token from
    /// either side, so a member added to one side alone is caught here as well as by the build.</summary>
    [Fact]
    public void Every_enum_member_has_its_twin_by_name()
    {
        AssertTwins<Abstractions.KnowledgeEventState, Wire.KnowledgeEventState>();
        AssertTwins<Abstractions.TicketState, Wire.TicketState>();
        AssertTwins<Abstractions.DateSource, Wire.DateSource>();
        AssertTwins<Abstractions.AddressLookup, Wire.AddressLookup>();
        AssertTwins<Abstractions.TaskPurpose, Wire.TaskPurpose>();
        AssertTwins<Abstractions.NoteLinkKind, Wire.NoteLinkKind>();
    }

    private static void AssertTwins<TOwn, TWire>()
        where TOwn : struct, Enum
        where TWire : struct, Enum =>
        Assert.Equal(Enum.GetNames<TOwn>(), Enum.GetNames<TWire>());
}
