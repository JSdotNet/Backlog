using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Brain.Contracts;

/// <summary>The <c>AddMeeting</c> use case's request, published so the pane and the other modules send it to the
/// handler they inject; its handler is the module's <c>AddMeetingHandler</c> (local ADR 0085 §6, §7). It answers
/// the <see cref="BrainNoteWrite"/> the Brain's writes share.</summary>
public static class AddMeeting
{
    /// <summary>Writes a new meeting note from the meeting template into the inbox area (New meeting).</summary>
    [OutsideUnitOfWork(BrainUseCases.AFileNoTransactionHolds)]
    public sealed record Command(BrainMeetingDraft Draft);
}
