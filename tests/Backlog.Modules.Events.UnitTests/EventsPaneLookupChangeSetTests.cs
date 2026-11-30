using Backlog.Modules.Events.Abstractions;
using Backlog.SharedKernel.Changes;
using Backlog.SharedKernel.Results;

namespace Backlog.Modules.Events.UnitTests;

/// <summary>
/// The background address look-up after a save writes under the change set that queued it
/// (local ADR 0071 §2): the look-up's save moves the event's stamp, so filed anywhere else it
/// would make restoring that write a conflict. A look-up nobody's write queued — Look up
/// pending, or Look up now — is the system's own pass, never a fresh person set.
/// </summary>
public sealed class EventsPaneLookupChangeSetTests : EventsPaneFixture
{
    private static readonly AddressDto Antwerpen = new("Groenendaallaan 394", "2030", "Antwerpen", "Belgium");

    private static readonly AddressDto Gent = new("Kortrijksesteenweg 1", "9000", "Gent", "Belgium");

    private static readonly AddressDto Brussel = new("Wetstraat 16", "1000", "Brussel", "Belgium");

    public EventsPaneLookupChangeSetTests() => Geocoder.Places("Antwerpen", 51.2299, 4.4214);

    [Fact]
    public async Task An_agents_add_with_an_address_has_its_look_up_saved_under_the_agents_set()
    {
        var agent = ChangeSet.Start(ChangeActor.Agent, "add_knowledge_event on Techorama") with { SessionId = "s1" };

        using (ChangeContext.Enter(agent))
        {
            Assert.IsType<Ok<KnowledgeEventDto>>((await Pane.AddAsync(
                new NewKnowledgeEventDto("Techorama", Place: new PlaceDto("Kinepolis", false, Antwerpen)), Token)).Value);
        }

        await LookUpsSettledAsync();

        Assert.Equal([agent, agent], Store.SaveChangeSets);
    }

    [Fact]
    public async Task An_agents_place_change_has_its_look_up_saved_under_the_agents_set()
    {
        var id = await Add("Techorama");
        var agent = ChangeSet.Start(ChangeActor.Agent, "update_knowledge_event on Techorama");

        using (ChangeContext.Enter(agent))
        {
            Assert.IsType<Ok<KnowledgeEventDto>>((await Pane.SetPlaceAsync(id, new PlaceDto("Kinepolis", false, Antwerpen), Token)).Value);
        }

        await LookUpsSettledAsync();

        Assert.Equal([agent, agent], Store.SaveChangeSets.Skip(1));
    }

    /// <summary>A look-up waiting its turn serves every place change made before it starts,
    /// and records the address the last one set, so it files under that write's set: filed
    /// under the first, restoring the first would find no conflict and wipe the later
    /// address (local ADR 0071 §4).</summary>
    [Fact]
    public async Task A_waiting_look_up_that_serves_a_later_place_change_saves_under_the_later_set()
    {
        var id = await Add("Techorama");
        Geocoder.Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Geocoder.Places("Gent", 51.0543, 3.7174);
        Geocoder.Places("Brussel", 50.8467, 4.3525);

        // A running look-up, held at the gate, so the next one waits its turn.
        Assert.IsType<Ok<KnowledgeEventDto>>((await Pane.SetPlaceAsync(id, new PlaceDto(null, false, Gent), Token)).Value);
        await Geocoder.SentAsync(1).WaitAsync(Token);

        var first = ChangeSet.Start(ChangeActor.Agent, "update_knowledge_event on Techorama (Antwerpen)");
        using (ChangeContext.Enter(first))
        {
            Assert.IsType<Ok<KnowledgeEventDto>>((await Pane.SetPlaceAsync(id, new PlaceDto("Kinepolis", false, Antwerpen), Token)).Value);
        }

        var later = ChangeSet.Start(ChangeActor.Agent, "update_knowledge_event on Techorama (Brussel)");
        using (ChangeContext.Enter(later))
        {
            Assert.IsType<Ok<KnowledgeEventDto>>((await Pane.SetPlaceAsync(id, new PlaceDto(null, false, Brussel), Token)).Value);
        }

        var before = Store.SaveChangeSets.Count;
        Geocoder.Gate.SetResult();
        await LookUpsSettledAsync();

        Assert.Equal([later], Store.SaveChangeSets.Skip(before));
        Assert.Equal(2, Geocoder.Sent.Count);
    }

    [Fact]
    public async Task The_panes_own_add_and_its_look_up_are_one_person_set()
    {
        Assert.IsType<Ok<KnowledgeEventDto>>((await Pane.AddAsync(
            new NewKnowledgeEventDto("Techorama", Place: new PlaceDto("Kinepolis", false, Antwerpen)), Token)).Value);

        await LookUpsSettledAsync();

        var sets = Store.SaveChangeSets;
        Assert.Equal(2, sets.Count);
        Assert.Equal(ChangeActor.Person, Assert.Single(sets.Distinct())!.Actor);
    }

    [Fact]
    public async Task A_look_up_no_write_queued_saves_under_a_system_set()
    {
        // Gent gets no answer at first, so the address stays Not looked up yet.
        Assert.IsType<Ok<KnowledgeEventDto>>((await Pane.AddAsync(
            new NewKnowledgeEventDto("DevDays", Place: new PlaceDto(null, false, Gent)), Token)).Value);
        await LookUpsSettledAsync();
        var before = Store.SaveChangeSets.Count;
        Geocoder.Places("Gent", 51.0543, 3.7174);

        await Pane.LookUpPendingAsync(Token);
        await LookUpsSettledAsync();

        var set = Assert.Single(Store.SaveChangeSets.Skip(before));
        Assert.NotNull(set);
        Assert.Equal(ChangeActor.System, set.Actor);
        Assert.Equal("looking up an address", set.Label);
    }
}
