using Backlog.Desktop.UI.Shell;
using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Notifications.Abstractions;
using Backlog.Modules.Notifications.Adapters.Mcp;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Changes;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Backlog.Desktop.UI.Changes;

/// <summary>
/// Answers an agent's restore proposal, the <c>propose_restore</c> question the <c>mcp</c>
/// source asks with a key naming the change set (<see cref="RestoreProposals"/>):
/// <b>Restore</b> shows the main window's Changes view on that change set's confirmation
/// panel and restores nothing; <b>Keep</b> and every other answer do nothing.
/// </summary>
/// <remarks>Decision: local ADR 0086 §10. With no main window yet, the answer is taken and the jump only logged, so a later start opens nothing unasked.</remarks>
/// <param name="surfaces">The main window's shell, which shows the view.</param>
public sealed partial class RestoreProposalAnswers(
    MainWindowSurfaces surfaces,
    ILogger<RestoreProposalAnswers>? logger = null) : INotificationAnswerHandler
{
    private readonly ILogger _logger = logger ?? NullLogger<RestoreProposalAnswers>.Instance;

    public string Source => RestoreProposals.Source;

    public async Task HandleAnswerAsync(NotificationAnswer answer, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(answer);

        if (RestoreProposals.ChangeSetOf(answer.Source.Key) is not { } changeSetId) return;
        if (!answer.ChoiceIds.Contains(RestoreProposals.RestoreAnswer, StringComparer.Ordinal)) return;

        var shown = await surfaces.ShowAsync(new SurfaceRequest(
            ChangesSurfaceQuery.SurfaceId,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [ChangesSurfaceQuery.RestoreKey] = changeSetId.ToString("D"),
            })).ConfigureAwait(false);

        if (!shown)
        {
            ChangesViewNotShown(_logger, answer.NotificationId, changeSetId);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Restore proposal {NotificationId} was answered Restore, but no main window showed the Changes view for change set {ChangeSetId}.")]
    private static partial void ChangesViewNotShown(ILogger logger, Guid notificationId, Guid changeSetId);
}
