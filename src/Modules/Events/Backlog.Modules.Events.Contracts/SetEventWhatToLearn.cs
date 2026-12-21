namespace Backlog.Modules.Events.Contracts;

/// <summary>The <c>SetEventWhatToLearn</c> use case's request, published so the Events pane's state sends it to
/// the handler it injects; its handler is the module's <c>SetEventWhatToLearnHandler</c> (local ADR 0085 §6, §7).</summary>
public static class SetEventWhatToLearn
{
    /// <summary>Sets what the person wants to learn there, trimmed; a blank one clears it.</summary>
    public sealed record Command(Guid Id, string? WhatToLearn);
}
