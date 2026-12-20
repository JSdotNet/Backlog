using Backlog.Desktop.UI.ShellGoals;
using Backlog.Modules.Work.UI.Tasks;
using Backlog.Modules.Sessions.Abstractions;
using Backlog.Modules.Work.Abstractions.Tasks.Services;
using Backlog.UI.Components.Integrations;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The In progress pane's session cards carry whether the Claude desktop app still
/// holds a linked session open or has archived it — from the session record where
/// it lists the session, and from what the task list last read where it no longer
/// does — so the card colours a finished session the way the Tasks badge does.
/// </summary>
public sealed class WorkLinksProjectionSessionPresenceTests
{
    private static readonly DateTimeOffset Noon = new(2026, 10, 26, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(true, IntegrationSessionPresence.Archived)]
    [InlineData(false, IntegrationSessionPresence.Open)]
    [InlineData(null, IntegrationSessionPresence.Unknown)]
    public void A_listed_session_carries_whether_the_desktop_app_holds_it_open(bool? archived, IntegrationSessionPresence expected)
    {
        var row = Row("listed");
        var projection = Projection(row, [Session("listed") with { Archived = archived }], _ => null);

        var card = Assert.Single(projection.SessionsOf(row));

        Assert.Equal(IntegrationSessionState.Finished, card.State);
        Assert.Equal(expected, card.Presence);
    }

    [Theory]
    [InlineData(true, IntegrationSessionPresence.Archived)]
    [InlineData(false, IntegrationSessionPresence.Open)]
    [InlineData(null, IntegrationSessionPresence.Unknown)]
    public void A_session_the_record_no_longer_lists_carries_what_the_task_list_last_read(bool? archived, IntegrationSessionPresence expected)
    {
        var row = Row("gone");
        var projection = Projection(row, [], id => new LinkedSession(LinkedSessionState.Finished, archived));

        var card = Assert.Single(projection.SessionsOf(row));

        Assert.Equal(IntegrationSessionState.Finished, card.State);
        Assert.Equal(expected, card.Presence);
    }

    /// <summary>
    /// A linked session the task list last read as waiting on an answer draws as
    /// Waiting on its card, not as Finished: the open question is the reason the card
    /// asks for the person (local ADR 0094 §8).
    /// </summary>
    [Fact]
    public void A_waiting_linked_session_draws_as_waiting()
    {
        var row = Row("asking");
        var projection = Projection(row, [], _ => new LinkedSession(LinkedSessionState.Waiting, Archived: false));

        var card = Assert.Single(projection.SessionsOf(row));

        Assert.Equal(IntegrationSessionState.Waiting, card.State);
    }

    /// <summary>A link stored under the Claude desktop app's id, before the transcript id
    /// was the key, still resolves to the session it names, and that session is not
    /// listed again as loose work.</summary>
    [Fact]
    public void A_link_stored_under_a_desktop_alias_resolves_to_its_session()
    {
        var row = Row("local_1");
        var session = Session("cli-1") with { DesktopSessionId = "local_1", Archived = false, State = AgentSessionState.Running };
        var projection = Projection(row, [session], _ => null);

        var card = Assert.Single(projection.SessionsOf(row));

        Assert.Equal("cli-1", card.Id);
        Assert.Equal(IntegrationSessionPresence.Open, card.Presence);
        Assert.DoesNotContain(projection.Loose([]), work => work.Session?.Id == "cli-1");
    }

    /// <summary>An entry linked to one session under both its ids, from before the
    /// transcript id was the key, draws that session once.</summary>
    [Fact]
    public void A_session_linked_under_both_its_ids_is_drawn_once()
    {
        var row = new EntryRow
        {
            Id = Guid.NewGuid(),
            SessionLinks = [new EntrySessionLink("JSdotNet/Backlog", "cli-1"), new EntrySessionLink("JSdotNet/Backlog", "local_1")]
        };
        var projection = Projection(row, [Session("cli-1") with { DesktopSessionId = "local_1" }], _ => null);

        Assert.Equal("cli-1", Assert.Single(projection.SessionsOf(row)).Id);
    }

    private static EntryRow Row(string sessionId) => new()
    {
        Id = Guid.NewGuid(),
        SessionLinks = [new EntrySessionLink("JSdotNet/Backlog", sessionId)]
    };

    private static WorkLinksProjection Projection(EntryRow row, IReadOnlyList<AgentSession> sessions, Func<string, LinkedSession?> linked) =>
        new([row], sessions, [], _ => null, _ => null, linked, Noon);

    private static AgentSession Session(string id) =>
        new(
            Id: id,
            Kind: AgentSessionKind.Claude,
            EnvironmentId: "tower",
            Environment: "DEV-TOWER",
            Title: id,
            WorkingFolder: @"D:\Repos\Backlog",
            Repository: null,
            Branch: null,
            StartedAt: Noon.AddHours(-2),
            LastActivityAt: Noon.AddHours(-1),
            State: AgentSessionState.Finished,
            TurnCount: null,
            Origin: AgentSessionOrigin.Local);
}
