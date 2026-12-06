using Backlog.Modules.Sessions.Abstractions;

using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Sessions.UI;

// The Session View rules the pane itself keeps (.devbook/domain/sessions/domain.invariants.md
// #session-view, local ADR 0079). Declared here rather than in the .razor file so the rule
// catalog generator sees them: it reads C# sources, not the code Razor generates.
public partial class SessionsPane
{
    /// <summary>
    /// Every narrowing of the list is applied before the list is grouped: the grouping is
    /// handed only the rows the environment, plan, plan state, purpose and view narrowings
    /// kept. The effect is that handing, in the pane's derived view.
    /// </summary>
    internal static readonly Effect RowsAreNarrowedBeforeTheyAreGrouped =
        Rule.Effect("sessions.session-view.rows-are-narrowed-before-they-are-grouped");

    /// <summary>
    /// The Idle badge is drawn only in the Open view, only on a Finished row the Claude
    /// desktop app holds open; its title still says Finished (<see cref="IdleTitle"/>).
    /// Asked of each row the list draws.
    /// </summary>
    internal static readonly Guard<(AgentSessionView View, SessionRow Row)> AnIdleRowStillReadsFinished =
        Rule.Guard<(AgentSessionView View, SessionRow Row)>(
            "sessions.session-view.an-idle-row-still-reads-finished",
            drawn => drawn.View is AgentSessionView.Open
                     && drawn.Row.State is AgentSessionState.Finished
                     && drawn.Row.Session is { } session
                     && AgentSessionViews.IsOpen(session),
            drawn => $"Row '{drawn.Row.Id}' is not an open Finished row in the Open view.");
}
