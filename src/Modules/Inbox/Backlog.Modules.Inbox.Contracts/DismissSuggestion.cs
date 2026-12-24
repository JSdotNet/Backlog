namespace Backlog.Modules.Inbox.Contracts;

/// <summary>The <c>DismissSuggestion</c> use case's request, published so the screens and the other modules send it to the
/// handler they inject; its handler is the module's <c>DismissSuggestionHandler</c> (local ADR 0085 §6, §7).</summary>
public static class DismissSuggestion
{
    /// <summary>The reader turned a suggestion down. <paramref name="Key"/> is the
    /// suggestion's own key, as <c>Suggest.Query</c> answered it.</summary>
    public sealed record Command(Guid Id, string Key);
}
